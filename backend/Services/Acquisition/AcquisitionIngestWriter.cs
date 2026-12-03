using System.Security.Cryptography;
using System.Text;
using System.Diagnostics;
using System.Text.Json;
using System.Threading.Channels;
using Bakery.Api.Data;
using Bakery.Api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Bakery.Api.Services;

public sealed record PendingIngestBatch(IndustrialAcquisitionIngestRequest Request, TaskCompletionSource<bool> Persisted);

public sealed class AcquisitionIngestWriter
{
    private readonly Channel<PendingIngestBatch> _channel;
    private readonly IndustrialAcquisitionOptions _options;
    private readonly ILogger<AcquisitionIngestWriter> _logger;
    private long _queueDepth;
    private long _acceptedBatches;
    private long _rejectedBatches;
    private long _writtenBatches;
    private long _deadLetteredBatches;
    private DateTime? _lastAcceptedUtc;
    private DateTime? _lastWrittenUtc;
    private DateTime? _lastDeadLetterUtc;
    private string? _lastError;

    public AcquisitionIngestWriter(IOptions<IndustrialAcquisitionOptions> options, ILogger<AcquisitionIngestWriter> logger)
    {
        _options = options.Value;
        _logger = logger;
        _channel = Channel.CreateBounded<PendingIngestBatch>(new BoundedChannelOptions(Math.Max(1, _options.IngestQueueCapacity))
        {
            SingleReader = true,
            SingleWriter = false,
            FullMode = BoundedChannelFullMode.Wait
        });
    }

    public ChannelReader<PendingIngestBatch> Reader => _channel.Reader;

    public async ValueTask<AcquisitionIngestAcceptedResult> EnqueueAsync(IndustrialAcquisitionIngestRequest request, CancellationToken cancellationToken)
    {
        var validation = ValidateRequest(request);
        if (!string.IsNullOrWhiteSpace(validation))
        {
            Interlocked.Increment(ref _rejectedBatches);
            _lastError = validation;
            return new AcquisitionIngestAcceptedResult(false, request.BatchId, validation, QueueDepth, _options.IngestQueueCapacity, CountItems(request));
        }

        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var pending = new PendingIngestBatch(request, completion);
        try
        {
            Interlocked.Increment(ref _queueDepth);
            try
            {
                await _channel.Writer.WriteAsync(pending, cancellationToken);
            }
            catch
            {
                MarkDequeued();
                throw;
            }

            // Do not acknowledge a volatile queue entry. A cancelled HTTP request may
            // still commit; the receipt makes a later retransmission idempotent.
            if (!await completion.Task.WaitAsync(cancellationToken))
            {
                Interlocked.Increment(ref _rejectedBatches);
                return new AcquisitionIngestAcceptedResult(false, request.BatchId, "Persistence failed; retry the same BatchId.", QueueDepth, _options.IngestQueueCapacity, CountItems(request), true);
            }

            Interlocked.Increment(ref _acceptedBatches);
            _lastAcceptedUtc = DateTime.UtcNow;
            return new AcquisitionIngestAcceptedResult(true, request.BatchId, "Ingest batch committed to PostgreSQL.", QueueDepth, _options.IngestQueueCapacity, CountItems(request));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Interlocked.Increment(ref _rejectedBatches);
            _lastError = "Ingest persistence unavailable.";
            _logger.LogError(ex, "Failed to persist industrial acquisition ingest batch {BatchId}", request.BatchId);
            return new AcquisitionIngestAcceptedResult(false, request.BatchId, "Persistence unavailable; retry the same BatchId.", QueueDepth, _options.IngestQueueCapacity, CountItems(request), true);
        }
    }

    public void MarkDequeued()
    {
        Interlocked.Decrement(ref _queueDepth);
    }

    public void MarkWritten()
    {
        Interlocked.Increment(ref _writtenBatches);
        _lastWrittenUtc = DateTime.UtcNow;
        _lastError = null;
    }

    public void MarkDeadLettered(string error)
    {
        Interlocked.Increment(ref _deadLetteredBatches);
        _lastDeadLetterUtc = DateTime.UtcNow;
        _lastError = error;
    }

    public int QueueDepth => (int)Math.Max(0, Interlocked.Read(ref _queueDepth));

    public AcquisitionIngestStatusDto Snapshot() => new(
        QueueDepth,
        _options.IngestQueueCapacity,
        Interlocked.Read(ref _acceptedBatches),
        Interlocked.Read(ref _rejectedBatches),
        Interlocked.Read(ref _writtenBatches),
        Interlocked.Read(ref _deadLetteredBatches),
        _lastAcceptedUtc,
        _lastWrittenUtc,
        _lastDeadLetterUtc,
        _lastError);

    private string? ValidateRequest(IndustrialAcquisitionIngestRequest request)
    {
        if (request.BatchId == Guid.Empty)
        {
            return "BatchId is required and must not be Guid.Empty.";
        }

        if (string.IsNullOrWhiteSpace(request.EdgeNodeId))
        {
            return "EdgeNodeId is required.";
        }

        if (request.PublishedAtUtc == default)
        {
            return "PublishedAtUtc is required.";
        }

        var skew = Math.Abs((DateTime.UtcNow - request.PublishedAtUtc).TotalMinutes);
        if (skew > 15)
        {
            return $"Ingest batch PublishedAtUtc is outside the allowed replay window: {request.PublishedAtUtc:O}.";
        }

        if (_options.ProductionMode && request.IsSimulator && !_options.AllowSimulatorInProduction)
        {
            return "Industrial ProductionMode rejects simulator ingest as real acquisition evidence.";
        }

        foreach (var key in request.Devices.Select(x => x.DeviceKey)
                     .Concat(request.Encoders.Select(x => x.DeviceKey))
                     .Concat(request.BeltCalibrationSnapshots.Select(x => x.DeviceKey))
                     .Concat(request.HealthEvents.Select(x => x.DeviceKey))
                     .Concat(request.PieceMetrics.Select(x => x.DeviceKey))
                     .Concat(request.RawCaptureReferences.Select(x => x.DeviceKey))
                     .Concat(request.Measurements.Select(x => x.DeviceKey ?? string.Empty))
                     .Concat(request.VisualDefects.Select(x => x.DeviceKey ?? string.Empty))
                     .Concat(request.EncoderEvents.Select(x => x.DeviceKey ?? string.Empty)))
        {
            if (!string.IsNullOrWhiteSpace(key) && !IndustrialDeviceKeys.All.Contains(key))
            {
                return $"Unknown industrial DeviceKey '{key}'.";
            }
        }

        foreach (var baseline in request.BeltCalibrationSnapshots)
        {
            if (!IndustrialDeviceKeys.Rulers.Contains(baseline.DeviceKey) || string.IsNullOrWhiteSpace(baseline.CalibrationVersion))
            {
                return "Each Ruler belt calibration snapshot requires a Ruler DeviceKey and CalibrationVersion.";
            }

            if (baseline.SampleCount <= 0)
            {
                return $"Invalid belt calibration sample count for '{baseline.DeviceKey}'.";
            }
        }

        foreach (var metric in request.PieceMetrics)
        {
            if (metric.RunId == Guid.Empty || string.IsNullOrWhiteSpace(metric.PieceUid) || string.IsNullOrWhiteSpace(metric.DeviceKey))
            {
                return "Each piece acquisition metric requires RunId, PieceUid and DeviceKey.";
            }

            if (metric.TargetYStepMm <= 0 || metric.ProfileFidelityPct < 0 || metric.ProfileFidelityPct > 100)
            {
                return $"Invalid acquisition fidelity values for piece '{metric.PieceUid}' on '{metric.DeviceKey}'.";
            }
        }

        return null;
    }

    private static int CountItems(IndustrialAcquisitionIngestRequest request)
    {
        return request.Devices.Count +
               request.Encoders.Count +
               request.ConfigurationSnapshots.Count +
               request.BeltCalibrationSnapshots.Count +
               request.HealthEvents.Count +
               request.PieceMetrics.Count +
               request.Measurements.Count +
               request.VisualDefects.Count +
               request.EncoderEvents.Count +
               request.RawCaptureReferences.Count;
    }
}

public sealed class AcquisitionIngestBackgroundService : BackgroundService
{
    private readonly AcquisitionIngestWriter _writer;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<AcquisitionIngestBackgroundService> _logger;

    public AcquisitionIngestBackgroundService(
        AcquisitionIngestWriter writer,
        IServiceScopeFactory scopeFactory,
        ILogger<AcquisitionIngestBackgroundService> logger)
    {
        _writer = writer;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var pending in _writer.Reader.ReadAllAsync(stoppingToken))
        {
            var request = pending.Request;
            _writer.MarkDequeued();
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var repository = scope.ServiceProvider.GetRequiredService<AcquisitionIngestRepository>();
                var result = await repository.WriteAsync(request, stoppingToken);
                _writer.MarkWritten();
                pending.Persisted.TrySetResult(true);
                _logger.LogInformation(
                    "Persisted industrial acquisition ingest batch {BatchId}: devices={Devices} encoders={Encoders} configs={Configs} beltCalibrations={BeltCalibrations} health={Health} metrics={Metrics} measurements={Measurements} visual={Visual} encoderEvents={EncoderEvents} rawRefs={RawRefs}",
                    result.BatchId,
                    result.DevicesUpserted,
                    result.EncodersUpserted,
                    result.ConfigurationsUpserted,
                    result.BeltCalibrationsUpserted,
                    result.HealthEventsWritten,
                    result.PieceMetricsUpserted,
                    result.MeasurementsWritten,
                    result.VisualDefectsWritten,
                    result.EncoderEventsWritten,
                    result.RawReferencesUpserted);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                pending.Persisted.TrySetCanceled(stoppingToken);
                throw;
            }
            catch (Exception ex)
            {
                pending.Persisted.TrySetResult(false);
                _writer.MarkDeadLettered(ex.Message);
                _logger.LogError(ex, "Industrial acquisition ingest batch {BatchId} failed and will be dead-lettered if the database is available.", request.BatchId);

                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var repository = scope.ServiceProvider.GetRequiredService<AcquisitionIngestRepository>();
                    await repository.WriteDeadLetterAsync(request, "DB_WRITE_FAILED", ex, stoppingToken);
                }
                catch (Exception deadLetterEx)
                {
                    _logger.LogError(deadLetterEx, "Failed to persist dead-letter for industrial acquisition ingest batch {BatchId}.", request.BatchId);
                }
            }
        }
    }
}

public sealed class AcquisitionIngestRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly AppDbContext _db;
    private readonly ILogger<AcquisitionIngestRepository> _logger;

    public AcquisitionIngestRepository(AppDbContext db, ILogger<AcquisitionIngestRepository> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task<AcquisitionIngestWriteResult> WriteAsync(IndustrialAcquisitionIngestRequest request, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        var devices = 0;
        var encoders = 0;
        var configs = 0;
        var beltCalibrations = 0;
        var health = 0;
        var metrics = 0;
        var measurements = 0;
        var visual = 0;
        var encoderEvents = 0;
        var rawRefs = 0;

        await using var tx = await _db.Database.BeginTransactionAsync(ct);

        // A regular PostgreSQL table can enforce uniqueness without a time dimension.
        // The receipt and events commit atomically; retries never acknowledge missing data.
        var payloadHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(request, JsonOptions))));
        var claimed = await _db.Database.ExecuteSqlInterpolatedAsync(
            $@"INSERT INTO ""AcquisitionIngestReceipts"" (""BatchId"", ""EdgeNodeId"", ""PayloadHash"")
               VALUES ({request.BatchId}, {request.EdgeNodeId}, {payloadHash}) ON CONFLICT (""BatchId"") DO NOTHING", ct);
        if (claimed == 0)
        {
            var storedHash = await _db.Database.SqlQuery<string>(
                $@"SELECT ""PayloadHash"" AS ""Value"" FROM ""AcquisitionIngestReceipts"" WHERE ""BatchId"" = {request.BatchId}")
                .SingleAsync(ct);
            if (!string.Equals(storedHash, payloadHash, StringComparison.Ordinal))
                throw new InvalidOperationException("BatchId was reused for a different payload.");
            await tx.CommitAsync(ct);
            return new AcquisitionIngestWriteResult(request.BatchId, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        }

        // Serialize industrial upserts across API replicas. Unique event-key claims
        // additionally handle duplicate sequences within the same request.
        await _db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(hashtext('bakery-industrial-ingest'))", ct);

        foreach (var dto in request.Devices)
        {
            await UpsertDeviceAsync(dto, request, ct);
            devices++;
        }

        foreach (var dto in request.Encoders)
        {
            await UpsertEncoderAsync(dto, request, ct);
            encoders++;
        }

        foreach (var dto in request.ConfigurationSnapshots)
        {
            if (await UpsertConfigurationAsync(dto, request, ct)) configs++;
        }

        foreach (var dto in request.BeltCalibrationSnapshots)
        {
            if (await UpsertBeltCalibrationAsync(dto, request, ct)) beltCalibrations++;
        }

        foreach (var dto in request.HealthEvents)
        {
            if (await AddHealthEventAsync(dto, request, ct)) health++;
        }

        foreach (var dto in request.PieceMetrics)
        {
            await UpsertPieceMetricAsync(dto, request, ct);
            metrics++;
        }

        foreach (var dto in request.Measurements)
        {
            if (await AddMeasurementAsync(dto, request, ct)) measurements++;
        }

        foreach (var dto in request.VisualDefects)
        {
            if (await AddVisualDefectAsync(dto, request, ct)) visual++;
        }

        foreach (var dto in request.EncoderEvents)
        {
            if (await AddEncoderEventAsync(dto, request, ct)) encoderEvents++;
        }

        foreach (var dto in request.RawCaptureReferences)
        {
            await UpsertRawCaptureReferenceAsync(dto, request, ct);
            rawRefs++;
        }

        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        sw.Stop();

        _logger.LogInformation("Industrial acquisition ingest DB batch {BatchId} committed in {ElapsedMs} ms", request.BatchId, sw.ElapsedMilliseconds);
        return new AcquisitionIngestWriteResult(request.BatchId, devices, encoders, configs, beltCalibrations, health, metrics, measurements, visual, encoderEvents, rawRefs);
    }

    public async Task WriteDeadLetterAsync(IndustrialAcquisitionIngestRequest request, string reasonCode, Exception ex, CancellationToken ct)
    {
        var preview = JsonSerializer.Serialize(request, JsonOptions);
        if (preview.Length > 20_000)
        {
            preview = preview[..20_000] + "...";
        }

        _db.AcquisitionIngestDeadLetters.Add(new AcquisitionIngestDeadLetter
        {
            TsUtc = DateTime.UtcNow,
            EdgeNodeId = request.EdgeNodeId,
            BatchId = request.BatchId,
            ReasonCode = reasonCode,
            ErrorMessage = ex.Message.Length > 2000 ? ex.Message[..2000] : ex.Message,
            PayloadPreviewJson = preview,
            Source = "industrial-edge-ingest"
        });

        await _db.SaveChangesAsync(ct);
    }

    private async Task UpsertDeviceAsync(IndustrialDeviceIngestDto dto, IndustrialAcquisitionIngestRequest request, CancellationToken ct)
    {
        var entity = await _db.IndustrialDevices.FirstOrDefaultAsync(x => x.DeviceKey == dto.DeviceKey, ct);
        if (entity is null)
        {
            entity = new IndustrialDevice { DeviceKey = dto.DeviceKey, CreatedAtUtc = DateTime.UtcNow, Source = "industrial-edge" };
            _db.IndustrialDevices.Add(entity);
        }

        entity.Role = dto.Role;
        entity.Vendor = dto.Vendor;
        entity.Model = dto.Model;
        entity.SerialNumber = dto.SerialNumber;
        entity.MacAddress = dto.MacAddress;
        entity.IpAddress = dto.IpAddress;
        entity.HostNic = dto.HostNic;
        entity.Protocol = dto.Protocol;
        entity.FirmwareVersion = dto.FirmwareVersion;
        entity.HealthState = dto.HealthState;
        entity.IsEnabled = dto.IsEnabled;
        entity.LastSeenUtc = dto.LastSeenUtc ?? request.PublishedAtUtc;
        entity.UpdatedAtUtc = DateTime.UtcNow;
        entity.UpdatedBy = request.EdgeNodeId;
        entity.Source = "industrial-edge";
    }

    private async Task UpsertEncoderAsync(IndustrialEncoderIngestDto dto, IndustrialAcquisitionIngestRequest request, CancellationToken ct)
    {
        var entity = await _db.EncoderDevices.FirstOrDefaultAsync(x => x.EncoderKey == dto.EncoderKey, ct);
        if (entity is null)
        {
            entity = new EncoderDevice { EncoderKey = dto.EncoderKey, CreatedAtUtc = DateTime.UtcNow, Source = "industrial-edge" };
            _db.EncoderDevices.Add(entity);
        }

        entity.DeviceKey = dto.DeviceKey;
        entity.SignalType = dto.SignalType;
        entity.PulsesPerMm = dto.PulsesPerMm;
        entity.PulsesPerRevolution = dto.PulsesPerRevolution;
        entity.Direction = dto.Direction;
        entity.ZeroOffsetTicks = dto.ZeroOffsetTicks;
        entity.MaxFrequencyHz = dto.MaxFrequencyHz;
        entity.LastTicks = dto.LastTicks;
        entity.LastPositionMm = dto.LastPositionMm;
        entity.LastFrequencyHz = dto.LastFrequencyHz;
        entity.Quality = dto.Quality;
        entity.LastSeenUtc = dto.LastSeenUtc ?? request.PublishedAtUtc;
        entity.UpdatedAtUtc = DateTime.UtcNow;
        entity.UpdatedBy = request.EdgeNodeId;
        entity.Source = "industrial-edge";
    }

    private async Task<bool> UpsertConfigurationAsync(CameraConfigurationSnapshotIngestDto dto, IndustrialAcquisitionIngestRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(dto.DeviceKey) || string.IsNullOrWhiteSpace(dto.ConfigHash)) return false;
        var exists = await _db.CameraConfigurationSnapshots.AnyAsync(x => x.DeviceKey == dto.DeviceKey && x.ConfigHash == dto.ConfigHash, ct);
        if (exists) return false;

        _db.CameraConfigurationSnapshots.Add(new CameraConfigurationSnapshot
        {
            Id = dto.Id ?? Guid.NewGuid(),
            DeviceKey = dto.DeviceKey,
            ConfigHash = dto.ConfigHash,
            AppliedAtUtc = dto.AppliedAtUtc,
            AppliedBy = dto.AppliedBy,
            ProfilesPerImage = dto.ProfilesPerImage,
            XStepMm = dto.XStepMm,
            YStepMm = dto.YStepMm,
            PixelFormat = dto.PixelFormat,
            RectifiedWidthPx = dto.RectifiedWidthPx,
            CalibrationVersion = dto.CalibrationVersion,
            RoiJson = EnsureJsonObject(dto.RoiJson),
            RawGenicamJson = EnsureJsonObject(dto.RawGenicamJson),
            CreatedAtUtc = DateTime.UtcNow,
            CreatedBy = request.EdgeNodeId,
            Source = "industrial-edge"
        });
        return true;
    }

    private async Task<bool> UpsertBeltCalibrationAsync(RulerBeltCalibrationSnapshotIngestDto dto, IndustrialAcquisitionIngestRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(dto.DeviceKey) || string.IsNullOrWhiteSpace(dto.CalibrationVersion)) return false;
        var entity = await _db.RulerBeltCalibrationSnapshots.FirstOrDefaultAsync(x => x.DeviceKey == dto.DeviceKey && x.CalibrationVersion == dto.CalibrationVersion, ct);
        if (entity is null)
        {
            entity = new RulerBeltCalibrationSnapshot
            {
                Id = dto.Id ?? Guid.NewGuid(),
                DeviceKey = dto.DeviceKey,
                CalibrationVersion = dto.CalibrationVersion,
                CreatedAtUtc = DateTime.UtcNow,
                CreatedBy = request.EdgeNodeId,
                Source = "industrial-edge"
            };
            _db.RulerBeltCalibrationSnapshots.Add(entity);
        }

        if (dto.IsActive)
        {
            var previous = await _db.RulerBeltCalibrationSnapshots
                .Where(x => x.DeviceKey == dto.DeviceKey && x.IsActive && x.CalibrationVersion != dto.CalibrationVersion)
                .ToListAsync(ct);
            foreach (var old in previous)
            {
                old.IsActive = false;
                old.UpdatedAtUtc = DateTime.UtcNow;
                old.UpdatedBy = request.EdgeNodeId;
            }
        }

        entity.CapturedAtUtc = dto.CapturedAtUtc;
        entity.CapturedBy = dto.CapturedBy;
        entity.SampleCount = dto.SampleCount;
        entity.PlaneA = dto.PlaneA;
        entity.PlaneB = dto.PlaneB;
        entity.PlaneC = dto.PlaneC;
        entity.MinHeightMm = dto.MinHeightMm;
        entity.MaxHeightMm = dto.MaxHeightMm;
        entity.StdDevMm = dto.StdDevMm;
        entity.MaxAbsResidualMm = dto.MaxAbsResidualMm;
        entity.Quality = dto.Quality;
        entity.ThresholdsJson = EnsureJsonObject(dto.ThresholdsJson);
        entity.QualityFlagsJson = EnsureJsonArray(dto.QualityFlagsJson);
        entity.IsActive = dto.IsActive;
        entity.UpdatedAtUtc = DateTime.UtcNow;
        entity.UpdatedBy = request.EdgeNodeId;
        entity.Source = "industrial-edge";
        return true;
    }

    private async Task<bool> AddHealthEventAsync(CameraHealthIngestDto dto, IndustrialAcquisitionIngestRequest request, CancellationToken ct)
    {
        var bucketTs = TruncateToSecond(dto.TsUtc);
        var exists = await _db.CameraHealthEvents.AnyAsync(x => x.DeviceKey == dto.DeviceKey && x.TsUtc == bucketTs, ct);
        if (exists) return false;

        _db.CameraHealthEvents.Add(new CameraHealthEvent
        {
            DeviceKey = dto.DeviceKey,
            TsUtc = bucketTs,
            State = dto.State,
            LinkSpeedMbps = dto.LinkSpeedMbps,
            ProfileRateHz = dto.ProfileRateHz,
            FrameRateHz = dto.FrameRateHz,
            DroppedFrameCount = dto.DroppedFrameCount,
            MissedTriggerCount = dto.MissedTriggerCount,
            ResendCount = dto.ResendCount,
            BufferFillPct = dto.BufferFillPct,
            TemperatureC = dto.TemperatureC,
            EdgeBacklogCount = dto.EdgeBacklogCount ?? request.EdgeBacklogCount,
            LastFrameId = dto.LastFrameId,
            LastProfileIndex = dto.LastProfileIndex,
            QualityFlagsJson = EnsureJsonArray(dto.QualityFlagsJson),
            CreatedAtUtc = DateTime.UtcNow,
            CreatedBy = request.EdgeNodeId,
            Source = "industrial-edge"
        });

        var device = await _db.IndustrialDevices.FirstOrDefaultAsync(x => x.DeviceKey == dto.DeviceKey, ct);
        if (device is not null)
        {
            device.HealthState = dto.State;
            device.LastSeenUtc = bucketTs;
            device.UpdatedAtUtc = DateTime.UtcNow;
            device.UpdatedBy = request.EdgeNodeId;
            device.Source = "industrial-edge";
        }

        return true;
    }

    private async Task UpsertPieceMetricAsync(PieceAcquisitionMetricIngestDto dto, IndustrialAcquisitionIngestRequest request, CancellationToken ct)
    {
        var entity = await _db.PieceAcquisitionMetrics.FirstOrDefaultAsync(x => x.RunId == dto.RunId && x.PieceUid == dto.PieceUid && x.DeviceKey == dto.DeviceKey, ct);
        if (entity is null)
        {
            entity = new PieceAcquisitionMetric
            {
                RunId = dto.RunId,
                PieceUid = dto.PieceUid,
                DeviceKey = dto.DeviceKey,
                CreatedAtUtc = DateTime.UtcNow,
                CreatedBy = request.EdgeNodeId,
                Source = "industrial-edge"
            };
            _db.PieceAcquisitionMetrics.Add(entity);
        }

        entity.PieceSeqIndex = dto.PieceSeqIndex;
        entity.CameraId = dto.CameraId;
        entity.EncoderId = dto.EncoderId;
        entity.MeasuredLengthMm = dto.MeasuredLengthMm;
        entity.TargetYStepMm = dto.TargetYStepMm;
        entity.ReadFrameBufferCount = dto.ReadFrameBufferCount;
        entity.ReadProfileCount = dto.ReadProfileCount;
        entity.ExpectedProfileCount = dto.ExpectedProfileCount;
        entity.ValidProfileCount = dto.ValidProfileCount;
        entity.InvalidProfileCount = dto.InvalidProfileCount;
        entity.MissingProfileCount = dto.MissingProfileCount;
        entity.ProfileFidelityPct = dto.ProfileFidelityPct;
        entity.ActualOverExpectedPct = dto.ActualOverExpectedPct;
        entity.EffectiveYStepMm = dto.EffectiveYStepMm;
        entity.DetailFidelityGrade = dto.DetailFidelityGrade;
        entity.DroppedFrameCount = dto.DroppedFrameCount;
        entity.MissedTriggerCount = dto.MissedTriggerCount;
        entity.ProfileStartIndex = dto.ProfileStartIndex;
        entity.ProfileEndIndex = dto.ProfileEndIndex;
        entity.ConfigSnapshotId = dto.ConfigSnapshotId;
        entity.CalibrationSnapshotId = dto.CalibrationSnapshotId;
        entity.QualityFlagsJson = EnsureJsonArray(dto.QualityFlagsJson);
        entity.TsUtc = dto.TsUtc;
        entity.UpdatedAtUtc = DateTime.UtcNow;
        entity.UpdatedBy = request.EdgeNodeId;
    }

    private async Task<bool> ClaimEventAsync(string kind, Guid runId, string device, long sequence, CancellationToken ct)
    {
        return await _db.Database.ExecuteSqlInterpolatedAsync(
            $@"INSERT INTO ""AcquisitionEventKeys"" (""Kind"", ""RunId"", ""DeviceKey"", ""Sequence"")
               VALUES ({kind}, {runId}, {device}, {sequence})
               ON CONFLICT (""Kind"", ""RunId"", ""DeviceKey"", ""Sequence"") DO NOTHING", ct) == 1;
    }

    private async Task<bool> AddMeasurementAsync(MeasurementEventIngestDto dto, IndustrialAcquisitionIngestRequest request, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(dto.DeviceKey) && dto.AcquisitionSequence.HasValue)
        {
            if (!await ClaimEventAsync("measurement", dto.RunId, dto.DeviceKey!, dto.AcquisitionSequence.Value, ct)) return false;
            var exists = await _db.MeasurementEvents.AnyAsync(x => x.RunId == dto.RunId && x.DeviceKey == dto.DeviceKey && x.AcquisitionSequence == dto.AcquisitionSequence, ct);
            if (exists) return false;
        }

        _db.MeasurementEvents.Add(new MeasurementEvent
        {
            RunId = dto.RunId,
            Point = Enum.IsDefined(typeof(PointCode), dto.Point) ? (PointCode)dto.Point : PointCode.P1,
            TsUtc = dto.TsUtc,
            CohortId = dto.CohortId,
            RowIndex = dto.RowIndex,
            PosInRow = dto.PosInRow,
            PieceSeqIndex = dto.PieceSeqIndex,
            WidthMm = dto.WidthMm,
            LengthMm = dto.LengthMm,
            HeightMm = dto.HeightMm,
            VolumeMm3 = dto.VolumeMm3,
            EstimatedWeightG = dto.EstimatedWeightG,
            DoughTemperatureC = dto.DoughTemperatureC,
            SourceDeviceId = dto.SourceDeviceId,
            PieceUid = dto.PieceUid ?? string.Empty,
            CameraId = dto.CameraId,
            DeviceKey = dto.DeviceKey,
            EncoderId = dto.EncoderId,
            EncoderTicks = dto.EncoderTicks,
            EncoderPositionMm = dto.EncoderPositionMm,
            AcquisitionSequence = dto.AcquisitionSequence,
            FrameId = dto.FrameId,
            ProfileStartIndex = dto.ProfileStartIndex,
            ProfileEndIndex = dto.ProfileEndIndex,
            ReadFrameBufferCount = dto.ReadFrameBufferCount,
            ReadProfileCount = dto.ReadProfileCount,
            ExpectedProfileCount = dto.ExpectedProfileCount,
            ValidProfileCount = dto.ValidProfileCount,
            InvalidProfileCount = dto.InvalidProfileCount,
            MissingProfileCount = dto.MissingProfileCount,
            TargetYStepMm = dto.TargetYStepMm,
            EffectiveYStepMm = dto.EffectiveYStepMm,
            ProfileFidelityPct = dto.ProfileFidelityPct,
            ActualOverExpectedPct = dto.ActualOverExpectedPct,
            DetailFidelityGrade = dto.DetailFidelityGrade,
            DroppedFrameCount = dto.DroppedFrameCount,
            MissedTriggerCount = dto.MissedTriggerCount,
            QualityFlagsJson = EnsureJsonArray(dto.QualityFlagsJson),
            ConfigSnapshotId = dto.ConfigSnapshotId,
            CalibrationSnapshotId = dto.CalibrationSnapshotId,
            CreatedAtUtc = DateTime.UtcNow,
            CreatedBy = request.EdgeNodeId,
            Source = "industrial-edge"
        });
        return true;
    }

    private async Task<bool> AddVisualDefectAsync(VisualDefectEventIngestDto dto, IndustrialAcquisitionIngestRequest request, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(dto.DeviceKey) && dto.InspectionSequence.HasValue)
        {
            if (!await ClaimEventAsync("visual", dto.RunId, dto.DeviceKey!, dto.InspectionSequence.Value, ct)) return false;
            var exists = await _db.VisualDefectEvents.AnyAsync(x => x.RunId == dto.RunId && x.DeviceKey == dto.DeviceKey && x.InspectionSequence == dto.InspectionSequence, ct);
            if (exists) return false;
        }

        _db.VisualDefectEvents.Add(new VisualDefectEvent
        {
            RunId = dto.RunId,
            TsUtc = dto.TsUtc,
            IsDefect = dto.IsDefect,
            DefectType = dto.DefectType,
            Confidence = dto.Confidence,
            ImageTokenId = dto.ImageTokenId,
            CohortHintId = dto.CohortHintId,
            CameraId = dto.CameraId,
            ModelVersion = dto.ModelVersion,
            LightingProfile = dto.LightingProfile,
            PieceSeqIndex = dto.PieceSeqIndex,
            DeviceKey = dto.DeviceKey,
            EncoderId = dto.EncoderId,
            EncoderTicks = dto.EncoderTicks,
            EncoderPositionMm = dto.EncoderPositionMm,
            InspectionSequence = dto.InspectionSequence,
            ReadFrameBufferCount = dto.ReadFrameBufferCount,
            ExpectedFrameCount = dto.ExpectedFrameCount,
            FrameFidelityPct = dto.FrameFidelityPct,
            RuleSetVersion = dto.RuleSetVersion,
            RawResultCode = dto.RawResultCode,
            QualityFlagsJson = EnsureJsonArray(dto.QualityFlagsJson),
            CreatedAtUtc = DateTime.UtcNow,
            CreatedBy = request.EdgeNodeId,
            Source = "industrial-edge"
        });
        return true;
    }

    private async Task<bool> AddEncoderEventAsync(EncoderEventIngestDto dto, IndustrialAcquisitionIngestRequest request, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(dto.EncoderId) && dto.Sequence.HasValue)
        {
            if (!await ClaimEventAsync("encoder", dto.RunId, dto.EncoderId!, dto.Sequence.Value, ct)) return false;
            var exists = await _db.EncoderEvents.AnyAsync(x => x.RunId == dto.RunId && x.EncoderId == dto.EncoderId && x.Sequence == dto.Sequence, ct);
            if (exists) return false;
        }

        _db.EncoderEvents.Add(new EncoderEvent
        {
            RunId = dto.RunId,
            SegmentId = Math.Clamp(dto.SegmentId, 1, 4),
            TsUtc = dto.TsUtc,
            EncoderId = dto.EncoderId,
            DeviceKey = dto.DeviceKey,
            RawTicks = dto.RawTicks,
            DeltaTicks = dto.DeltaTicks,
            PositionMm = dto.PositionMm,
            Direction = dto.Direction,
            FrequencyHz = dto.FrequencyHz,
            Quality = dto.Quality,
            Sequence = dto.Sequence,
            SpeedMps = dto.SpeedMps,
            IsStopped = dto.IsStopped,
            CreatedAtUtc = DateTime.UtcNow,
            CreatedBy = request.EdgeNodeId,
            Source = "industrial-edge"
        });

        if (!string.IsNullOrWhiteSpace(dto.EncoderId))
        {
            var encoder = await _db.EncoderDevices.FirstOrDefaultAsync(x => x.EncoderKey == dto.EncoderId, ct);
            if (encoder is not null)
            {
                encoder.LastTicks = dto.RawTicks;
                encoder.LastPositionMm = dto.PositionMm;
                encoder.LastFrequencyHz = dto.FrequencyHz;
                encoder.Direction = dto.Direction;
                encoder.Quality = dto.Quality;
                encoder.LastSeenUtc = dto.TsUtc;
                encoder.UpdatedAtUtc = DateTime.UtcNow;
                encoder.UpdatedBy = request.EdgeNodeId;
            }
        }

        return true;
    }

    private async Task UpsertRawCaptureReferenceAsync(RawCaptureReferenceIngestDto dto, IndustrialAcquisitionIngestRequest request, CancellationToken ct)
    {
        var entity = await _db.RawCaptureReferences.FirstOrDefaultAsync(x => x.RunId == dto.RunId && x.PieceUid == dto.PieceUid && x.DeviceKey == dto.DeviceKey && x.ObjectKey == dto.ObjectKey, ct);
        if (entity is null)
        {
            entity = new RawCaptureReference
            {
                RunId = dto.RunId,
                PieceUid = dto.PieceUid,
                DeviceKey = dto.DeviceKey,
                ObjectKey = dto.ObjectKey,
                CreatedAtUtc = DateTime.UtcNow,
                CreatedBy = request.EdgeNodeId,
                Source = "industrial-edge"
            };
            _db.RawCaptureReferences.Add(entity);
        }

        entity.PieceSeqIndex = dto.PieceSeqIndex;
        entity.StorageKind = dto.StorageKind;
        entity.ExpiresAtUtc = dto.ExpiresAtUtc;
        entity.TriggerReason = dto.TriggerReason;
        entity.SizeBytes = dto.SizeBytes;
        entity.MetadataJson = EnsureJsonObject(dto.MetadataJson);
        entity.UpdatedAtUtc = DateTime.UtcNow;
        entity.UpdatedBy = request.EdgeNodeId;
    }

    private static DateTime TruncateToSecond(DateTime value)
    {
        var utc = value.Kind == DateTimeKind.Utc ? value : value.ToUniversalTime();
        return new DateTime(utc.Year, utc.Month, utc.Day, utc.Hour, utc.Minute, utc.Second, DateTimeKind.Utc);
    }

    private static string EnsureJsonArray(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "[]";
        try
        {
            using var doc = JsonDocument.Parse(value);
            return doc.RootElement.ValueKind == JsonValueKind.Array ? value : "[]";
        }
        catch
        {
            return "[]";
        }
    }

    private static string EnsureJsonObject(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "{}";
        try
        {
            using var doc = JsonDocument.Parse(value);
            return doc.RootElement.ValueKind == JsonValueKind.Object ? value : "{}";
        }
        catch
        {
            return "{}";
        }
    }
}
