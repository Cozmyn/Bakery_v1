using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Channels;
using Bakery.Acquisition.Edge.Configuration;
using Bakery.Acquisition.Edge.Contracts;
using Microsoft.Extensions.Options;

namespace Bakery.Acquisition.Edge.Infrastructure;

public interface IBackendPublisher
{
    long BacklogCount { get; }

    int BacklogCapacity { get; }

    bool IsEnabled { get; }

    long DeadLetterCount { get; }

    DateTime? LastDeadLetterUtc { get; }

    string? LastDeadLetterReason { get; }

    string? DeadLetterPath { get; }

    bool TryEnqueueHealth(EdgeHealthSnapshot snapshot);

    bool TryEnqueueRawCaptureReference(RawCaptureReferenceEnvelope reference);

    bool TryEnqueueBeltBaseline(Calibration3DBeltBaselineSnapshot baseline);

    bool TryEnqueueIngest(EdgeIndustrialAcquisitionIngestRequest request);

    Task PublishLoopAsync(CancellationToken cancellationToken);
}

public sealed class BackendPublisher : IBackendPublisher
{
    private readonly HttpClient _httpClient;
    private readonly IOptionsMonitor<EdgeAcquisitionOptions> _options;
    private readonly ILogger<BackendPublisher> _logger;
    private readonly Channel<EdgeIndustrialAcquisitionIngestRequest> _ingestChannel;
    private long _backlogCount;
    private long _deadLetterCount;
    private DateTime? _lastDeadLetterUtc;
    private string? _lastDeadLetterReason;
    private string? _deadLetterPath;
    private int _consecutivePublishFailures;
    private DateTime? _circuitOpenUntilUtc;

    public BackendPublisher(HttpClient httpClient, IOptionsMonitor<EdgeAcquisitionOptions> options, ILogger<BackendPublisher> logger)
    {
        _httpClient = httpClient;
        _options = options;
        _logger = logger;

        BacklogCapacity = Math.Clamp(_options.CurrentValue.Backend.BoundedQueueCapacity, 100, 1_000_000);
        _ingestChannel = Channel.CreateBounded<EdgeIndustrialAcquisitionIngestRequest>(new BoundedChannelOptions(BacklogCapacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false
        });
    }

    public long BacklogCount => Interlocked.Read(ref _backlogCount);

    public int BacklogCapacity { get; }

    public bool IsEnabled => _options.CurrentValue.Backend.Enabled;

    public long DeadLetterCount => Interlocked.Read(ref _deadLetterCount);

    public DateTime? LastDeadLetterUtc => _lastDeadLetterUtc;

    public string? LastDeadLetterReason => _lastDeadLetterReason;

    public string? DeadLetterPath => _deadLetterPath;

    public bool TryEnqueueHealth(EdgeHealthSnapshot snapshot)
    {
        if (!IsEnabled) return true;
        return TryEnqueueIngest(EdgeIngestMapper.FromHealthSnapshot(snapshot));
    }

    public bool TryEnqueueRawCaptureReference(RawCaptureReferenceEnvelope reference)
    {
        if (!IsEnabled) return true;
        return TryEnqueueIngest(EdgeIngestMapper.FromRawCaptureReference(reference, BacklogCount));
    }

    public bool TryEnqueueBeltBaseline(Calibration3DBeltBaselineSnapshot baseline)
    {
        if (!IsEnabled) return true;
        return TryEnqueueIngest(EdgeIngestMapper.FromBeltBaselineSnapshot(baseline, BacklogCount));
    }

    public bool TryEnqueueIngest(EdgeIndustrialAcquisitionIngestRequest request)
    {
        if (!IsEnabled) return true;
        var ok = _ingestChannel.Writer.TryWrite(request);
        if (ok)
        {
            Interlocked.Increment(ref _backlogCount);
        }
        return ok;
    }

    public async Task PublishLoopAsync(CancellationToken cancellationToken)
    {
        await foreach (var request in _ingestChannel.Reader.ReadAllAsync(cancellationToken))
        {
            try
            {
                var backend = _options.CurrentValue.Backend;
                if (!backend.Enabled)
                {
                    continue;
                }

                var endpoint = BuildBatchEndpoint(backend.Endpoint);
                var maxAttempts = Math.Clamp(backend.MaxRetryAttempts, 1, 10);
                Exception? lastException = null;

                if (_circuitOpenUntilUtc is { } openUntil && openUntil > DateTime.UtcNow)
                {
                    await DeadLetterAsync(request, $"Backend publisher circuit is open until {openUntil:O}.", cancellationToken);
                    continue;
                }

                for (var attempt = 1; attempt <= maxAttempts; attempt++)
                {
                    try
                    {
                        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(backend.TimeoutSeconds, 1, 60)));

                        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, endpoint)
                        {
                            Content = JsonContent.Create(request)
                        };

                        if (!string.IsNullOrWhiteSpace(backend.ApiKeyHeaderName) && !string.IsNullOrWhiteSpace(backend.ApiKey))
                        {
                            httpRequest.Headers.TryAddWithoutValidation(backend.ApiKeyHeaderName, backend.ApiKey);
                        }

                        using var response = await _httpClient.SendAsync(httpRequest, timeout.Token);
                        if (response.IsSuccessStatusCode)
                        {
                            lastException = null;
                            _consecutivePublishFailures = 0;
                            _circuitOpenUntilUtc = null;
                            break;
                        }

                        lastException = new HttpRequestException($"Backend ingest returned HTTP {(int)response.StatusCode}");
                        _logger.LogWarning("Edge ingest publish attempt {Attempt}/{MaxAttempts} failed with HTTP {StatusCode}; endpoint={Endpoint}; batchId={BatchId}", attempt, maxAttempts, (int)response.StatusCode, endpoint, request.BatchId);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        lastException = ex;
                        _logger.LogWarning(ex, "Edge ingest publish attempt {Attempt}/{MaxAttempts} failed; endpoint={Endpoint}; batchId={BatchId}", attempt, maxAttempts, endpoint, request.BatchId);
                    }

                    await Task.Delay(ComputeBackoff(attempt), cancellationToken);
                }

                if (lastException is not null)
                {
                    RegisterPublishFailure(backend);
                    await DeadLetterAsync(request, lastException.Message, cancellationToken);
                }
            }
            finally
            {
                Interlocked.Decrement(ref _backlogCount);
            }
        }
    }

    private async Task DeadLetterAsync(EdgeIndustrialAcquisitionIngestRequest request, string reason, CancellationToken cancellationToken)
    {
        if (!_options.CurrentValue.Stability.DeadLetterFailedBackendPublishes)
        {
            _logger.LogError("Edge ingest batch {BatchId} failed after retries and dead-letter is disabled. Reason: {Reason}", request.BatchId, reason);
            return;
        }

        var root = _options.CurrentValue.RawRingBuffer.RootPath;
        var dir = Path.Combine(root, _options.CurrentValue.Stability.DeadLetterDirectoryName);
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, $"edge-deadletter-{DateTime.UtcNow:yyyyMMdd}.jsonl");
        var payload = new
        {
            deadLetteredAtUtc = DateTime.UtcNow,
            reason,
            request
        };
        var json = JsonSerializer.Serialize(payload);
        await File.AppendAllTextAsync(path, json + Environment.NewLine, cancellationToken);
        _deadLetterPath = path;
        _lastDeadLetterReason = reason;
        _lastDeadLetterUtc = DateTime.UtcNow;
        Interlocked.Increment(ref _deadLetterCount);
        _logger.LogError("Dead-lettered Edge ingest batch {BatchId} to {Path}. Reason: {Reason}", request.BatchId, path, reason);
    }

    private void RegisterPublishFailure(BackendPublisherOptions backend)
    {
        _consecutivePublishFailures++;
        var threshold = Math.Clamp(backend.CircuitBreakerFailureThreshold, 1, 100);
        if (_consecutivePublishFailures >= threshold)
        {
            var openSeconds = Math.Clamp(backend.CircuitBreakerOpenSeconds, 5, 600);
            _circuitOpenUntilUtc = DateTime.UtcNow.AddSeconds(openSeconds);
            _logger.LogError("Edge backend publisher circuit opened for {OpenSeconds}s after {Failures} consecutive publish failures.", openSeconds, _consecutivePublishFailures);
        }
    }

    private static string BuildBatchEndpoint(string endpoint)
    {
        var trimmed = endpoint.TrimEnd('/');
        if (trimmed.EndsWith("/batch", StringComparison.OrdinalIgnoreCase)) return trimmed;
        if (trimmed.EndsWith("/acquisition/ingest", StringComparison.OrdinalIgnoreCase)) return trimmed + "/batch";
        if (trimmed.EndsWith("/api/acquisition/ingest", StringComparison.OrdinalIgnoreCase)) return trimmed + "/batch";
        return trimmed + "/acquisition/ingest/batch";
    }

    private static TimeSpan ComputeBackoff(int attempt)
    {
        var milliseconds = Math.Min(30_000, 250 * (int)Math.Pow(2, attempt - 1));
        return TimeSpan.FromMilliseconds(milliseconds);
    }
}
