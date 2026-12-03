using System.Security.Cryptography;
using Bakery.Acquisition.Edge.Configuration;
using Bakery.Acquisition.Edge.Contracts;
using Microsoft.Extensions.Options;

namespace Bakery.Acquisition.Edge.Infrastructure;

public interface IRawRingBufferStore
{
    Task<RawCaptureReferenceEnvelope> WriteAsync(
        Guid runId,
        string pieceUid,
        string deviceKey,
        string triggerReason,
        Stream payload,
        CancellationToken cancellationToken);

    Task SweepExpiredAsync(CancellationToken cancellationToken);

    RawRingBufferSnapshot Snapshot();
}

public sealed class RawRingBufferStore : IRawRingBufferStore
{
    private readonly IOptionsMonitor<EdgeAcquisitionOptions> _options;
    private readonly ILogger<RawRingBufferStore> _logger;

    public RawRingBufferStore(IOptionsMonitor<EdgeAcquisitionOptions> options, ILogger<RawRingBufferStore> logger)
    {
        _options = options;
        _logger = logger;
    }

    public async Task<RawCaptureReferenceEnvelope> WriteAsync(
        Guid runId,
        string pieceUid,
        string deviceKey,
        string triggerReason,
        Stream payload,
        CancellationToken cancellationToken)
    {
        var ring = _options.CurrentValue.RawRingBuffer;
        Directory.CreateDirectory(ring.RootPath);
        await EnforceQuotaAsync(payload.CanSeek ? payload.Length : 0, cancellationToken);

        var now = DateTime.UtcNow;
        var objectKey = $"{ring.ObjectKeyPrefix}/{deviceKey}/{now:yyyyMMddHH}/{runId:N}-{Sanitize(pieceUid)}-{RandomNumberGenerator.GetHexString(8)}.bin";
        var path = Path.Combine(ring.RootPath, objectKey.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        await using (var output = File.Create(path))
        {
            await payload.CopyToAsync(output, cancellationToken);
        }

        var info = new FileInfo(path);
        var expires = now.AddHours(Math.Max(1, ring.TtlHours));

        await EnforceQuotaAsync(0, cancellationToken);

        _logger.LogInformation("Stored raw capture reference {ObjectKey} for {DeviceKey}; size={SizeBytes}; expires={ExpiresAtUtc:O}", objectKey, deviceKey, info.Length, expires);

        return new RawCaptureReferenceEnvelope(
            runId,
            pieceUid,
            deviceKey,
            objectKey,
            "EDGE_NVME_RING",
            expires,
            triggerReason,
            info.Length);
    }

    public async Task SweepExpiredAsync(CancellationToken cancellationToken)
    {
        var ring = _options.CurrentValue.RawRingBuffer;
        if (!Directory.Exists(ring.RootPath)) return;

        var cutoff = DateTime.UtcNow.AddHours(-Math.Max(1, ring.TtlHours));
        foreach (var file in Directory.EnumerateFiles(ring.RootPath, "*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var info = new FileInfo(file);
                if (info.LastWriteTimeUtc < cutoff && !IsDeadLetterPath(info.FullName))
                {
                    info.Delete();
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to sweep raw ring buffer file {Path}", file);
            }
        }

        await EnforceQuotaAsync(0, cancellationToken);
    }

    public RawRingBufferSnapshot Snapshot()
    {
        var ring = _options.CurrentValue.RawRingBuffer;
        if (!Directory.Exists(ring.RootPath))
        {
            return new RawRingBufferSnapshot(ring.RootPath, false, 0, 0, ring.MaxBytes, 0, ring.TtlHours, "MISSING", new[] { "Raw ring buffer root does not exist yet." });
        }

        long bytes = 0;
        long count = 0;
        var warnings = new List<string>();
        foreach (var path in Directory.EnumerateFiles(ring.RootPath, "*", SearchOption.AllDirectories))
        {
            try
            {
                var info = new FileInfo(path);
                if (IsDeadLetterPath(info.FullName)) continue;
                bytes += info.Length;
                count++;
            }
            catch (Exception ex)
            {
                warnings.Add($"Failed to inspect raw ring file: {ex.GetType().Name}");
            }
        }

        var fillPct = ring.MaxBytes <= 0 ? 100m : Math.Round(100m * bytes / ring.MaxBytes, 2);
        var stability = _options.CurrentValue.Stability;
        var status = fillPct >= stability.RawRingBufferCriticalFillPct * 100m ? "CRITICAL" : fillPct >= stability.RawRingBufferHighFillPct * 100m ? "HIGH" : "OK";
        if (status != "OK") warnings.Add($"Raw ring buffer fill is {fillPct}% of configured capacity.");

        return new RawRingBufferSnapshot(ring.RootPath, true, count, bytes, ring.MaxBytes, fillPct, ring.TtlHours, status, warnings);
    }

    private async Task EnforceQuotaAsync(long incomingBytes, CancellationToken cancellationToken)
    {
        var ring = _options.CurrentValue.RawRingBuffer;
        if (ring.MaxBytes <= 0 || !Directory.Exists(ring.RootPath)) return;

        while (CurrentBytes(ring.RootPath) + incomingBytes > ring.MaxBytes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var oldest = Directory.EnumerateFiles(ring.RootPath, "*", SearchOption.AllDirectories)
                .Select(path => new FileInfo(path))
                .Where(info => !IsDeadLetterPath(info.FullName))
                .OrderBy(info => info.LastWriteTimeUtc)
                .FirstOrDefault();

            if (oldest is null) break;
            _logger.LogWarning("Raw ring buffer quota exceeded. Evicting oldest capture {Path}; size={SizeBytes}", oldest.FullName, oldest.Length);
            try
            {
                oldest.Delete();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to evict raw ring file {Path}", oldest.FullName);
                break;
            }

            await Task.Yield();
        }
    }

    private static long CurrentBytes(string rootPath)
    {
        long total = 0;
        foreach (var path in Directory.EnumerateFiles(rootPath, "*", SearchOption.AllDirectories))
        {
            try
            {
                if (!IsDeadLetterPath(path)) total += new FileInfo(path).Length;
            }
            catch
            {
                // Snapshot warnings will expose inspection issues; quota enforcement should continue best effort.
            }
        }
        return total;
    }

    private static string Sanitize(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var safe = new string(value.Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray());
        return string.IsNullOrWhiteSpace(safe) ? "piece" : safe;
    }

    private static bool IsDeadLetterPath(string path) => path.Contains($"{Path.DirectorySeparatorChar}_deadletter{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase);
}
