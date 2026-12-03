using Bakery.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Bakery.Api.Services;

public sealed class IndustrialAcquisitionQueryService
{
    private readonly AppDbContext _db;
    private readonly IndustrialAcquisitionOptions _options;

    public IndustrialAcquisitionQueryService(AppDbContext db, IOptions<IndustrialAcquisitionOptions> options)
    {
        _db = db;
        _options = options.Value;
    }

    public async Task<IReadOnlyList<IndustrialDeviceSnapshot>> GetDevicesAsync(CancellationToken ct = default)
    {
        var persisted = await _db.IndustrialDevices.AsNoTracking().ToListAsync(ct);
        var result = new List<IndustrialDeviceSnapshot>();
        var keys = _options.Devices.Select(x => x.DeviceKey)
            .Concat(persisted.Select(x => x.DeviceKey))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        foreach (var key in keys)
        {
            var configured = _options.Devices.FirstOrDefault(x => string.Equals(x.DeviceKey, key, StringComparison.OrdinalIgnoreCase));
            var entity = persisted.FirstOrDefault(x => string.Equals(x.DeviceKey, key, StringComparison.OrdinalIgnoreCase));
            var latestHealth = await _db.CameraHealthEvents.AsNoTracking()
                .Where(x => x.DeviceKey == key)
                .OrderByDescending(x => x.TsUtc)
                .FirstOrDefaultAsync(ct);
            var latestConfig = await _db.CameraConfigurationSnapshots.AsNoTracking()
                .Where(x => x.DeviceKey == key)
                .OrderByDescending(x => x.AppliedAtUtc)
                .FirstOrDefaultAsync(ct);
            var latestMetric = await _db.PieceAcquisitionMetrics.AsNoTracking()
                .Where(x => x.DeviceKey == key)
                .OrderByDescending(x => x.TsUtc)
                .FirstOrDefaultAsync(ct);

            var healthState = latestHealth?.State ?? entity?.HealthState ?? "UNKNOWN";
            result.Add(new IndustrialDeviceSnapshot(
                key,
                entity?.Role ?? configured?.Role ?? "UNKNOWN",
                entity?.Vendor ?? configured?.Vendor ?? "SICK",
                entity?.Model ?? configured?.Model ?? "UNKNOWN",
                entity?.SerialNumber,
                entity?.MacAddress,
                entity?.IpAddress ?? configured?.IpAddress ?? string.Empty,
                entity?.HostNic ?? configured?.HostNic,
                entity?.Protocol ?? configured?.Protocol ?? "UNKNOWN",
                healthState,
                entity?.IsEnabled ?? configured?.IsEnabled ?? true,
                latestHealth?.TsUtc ?? entity?.LastSeenUtc,
                entity?.FirmwareVersion,
                latestConfig?.ConfigHash,
                MapState(healthState),
                string.Equals(entity?.Source, "industrial-edge", StringComparison.OrdinalIgnoreCase),
                latestMetric?.ReadFrameBufferCount ?? 0,
                latestMetric?.ReadProfileCount ?? 0,
                latestMetric?.ValidProfileCount ?? 0,
                latestMetric is null ? latestHealth?.DroppedFrameCount ?? 0 : latestMetric.DroppedFrameCount,
                latestMetric is null ? latestHealth?.MissedTriggerCount ?? 0 : latestMetric.MissedTriggerCount,
                latestHealth?.ProfileRateHz,
                latestMetric?.ProfileFidelityPct,
                latestMetric?.DetailFidelityGrade));
        }

        return result;
    }

    public async Task<IndustrialDeviceSnapshot?> GetDeviceAsync(string deviceKey, CancellationToken ct = default)
    {
        return (await GetDevicesAsync(ct)).FirstOrDefault(x => string.Equals(x.DeviceKey, deviceKey, StringComparison.OrdinalIgnoreCase));
    }

    public async Task<IReadOnlyList<CameraHealthEventDto>> GetDeviceHealthAsync(string deviceKey, int take = 50, CancellationToken ct = default)
    {
        take = Math.Clamp(take, 1, 500);
        return await _db.CameraHealthEvents.AsNoTracking()
            .Where(x => x.DeviceKey == deviceKey)
            .OrderByDescending(x => x.TsUtc)
            .Take(take)
            .Select(x => new CameraHealthEventDto(
                x.DeviceKey,
                x.TsUtc,
                x.State,
                x.LinkSpeedMbps,
                x.ProfileRateHz,
                x.FrameRateHz,
                x.DroppedFrameCount,
                x.MissedTriggerCount,
                x.ResendCount,
                x.BufferFillPct,
                x.TemperatureC,
                x.EdgeBacklogCount,
                x.LastFrameId,
                x.LastProfileIndex,
                x.QualityFlagsJson))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<CameraConfigurationSnapshotDto>> GetDeviceConfigAsync(string deviceKey, int take = 10, CancellationToken ct = default)
    {
        take = Math.Clamp(take, 1, 100);
        return await _db.CameraConfigurationSnapshots.AsNoTracking()
            .Where(x => x.DeviceKey == deviceKey)
            .OrderByDescending(x => x.AppliedAtUtc)
            .Take(take)
            .Select(x => new CameraConfigurationSnapshotDto(
                x.Id,
                x.DeviceKey,
                x.ConfigHash,
                x.AppliedAtUtc,
                x.AppliedBy,
                x.ProfilesPerImage,
                x.XStepMm,
                x.YStepMm,
                x.PixelFormat,
                x.RectifiedWidthPx,
                x.CalibrationVersion,
                x.RoiJson,
                x.RawGenicamJson))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<IndustrialEncoderSnapshot>> GetEncodersAsync(CancellationToken ct = default)
    {
        var persisted = await _db.EncoderDevices.AsNoTracking().ToListAsync(ct);
        var keys = _options.Encoders.Select(x => x.EncoderKey)
            .Concat(persisted.Select(x => x.EncoderKey))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var result = new List<IndustrialEncoderSnapshot>();

        foreach (var key in keys)
        {
            var configured = _options.Encoders.FirstOrDefault(x => string.Equals(x.EncoderKey, key, StringComparison.OrdinalIgnoreCase));
            var entity = persisted.FirstOrDefault(x => string.Equals(x.EncoderKey, key, StringComparison.OrdinalIgnoreCase));
            var latestEvent = await _db.EncoderEvents.AsNoTracking()
                .Where(x => x.EncoderId == key)
                .OrderByDescending(x => x.TsUtc)
                .FirstOrDefaultAsync(ct);

            result.Add(new IndustrialEncoderSnapshot(
                key,
                entity?.DeviceKey ?? configured?.DeviceKey ?? string.Empty,
                entity?.SignalType ?? configured?.SignalType ?? "UNKNOWN",
                entity?.PulsesPerMm ?? configured?.PulsesPerMm,
                entity?.MaxFrequencyHz ?? configured?.MaxFrequencyHz,
                latestEvent?.RawTicks ?? entity?.LastTicks,
                latestEvent?.PositionMm ?? entity?.LastPositionMm,
                latestEvent?.FrequencyHz ?? entity?.LastFrequencyHz,
                latestEvent?.Direction ?? entity?.Direction ?? "UNKNOWN",
                latestEvent?.Quality ?? entity?.Quality ?? "UNKNOWN",
                latestEvent?.TsUtc ?? entity?.LastSeenUtc));
        }

        return result;
    }

    public async Task<IndustrialEncoderSnapshot?> GetEncoderAsync(string encoderKey, CancellationToken ct = default)
    {
        return (await GetEncodersAsync(ct)).FirstOrDefault(x => string.Equals(x.EncoderKey, encoderKey, StringComparison.OrdinalIgnoreCase));
    }

    public async Task<IReadOnlyList<EncoderHealthEventDto>> GetEncoderHealthAsync(string encoderKey, int take = 50, CancellationToken ct = default)
    {
        take = Math.Clamp(take, 1, 500);
        return await _db.EncoderEvents.AsNoTracking()
            .Where(x => x.EncoderId == encoderKey)
            .OrderByDescending(x => x.TsUtc)
            .Take(take)
            .Select(x => new EncoderHealthEventDto(
                x.EncoderId ?? string.Empty,
                x.DeviceKey,
                x.TsUtc,
                x.RawTicks,
                x.DeltaTicks,
                x.PositionMm,
                x.Direction,
                x.FrequencyHz,
                x.Quality,
                x.Sequence,
                x.SpeedMps,
                x.IsStopped))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<PieceAcquisitionMetricDto>> GetPieceMetricsAsync(string pieceUid, Guid? runId, CancellationToken ct = default)
    {
        var query = _db.PieceAcquisitionMetrics.AsNoTracking().Where(x => x.PieceUid == pieceUid);
        if (runId.HasValue) query = query.Where(x => x.RunId == runId.Value);
        return await query
            .OrderBy(x => x.RunId)
            .ThenBy(x => x.PieceSeqIndex)
            .ThenBy(x => x.DeviceKey)
            .Select(x => new PieceAcquisitionMetricDto(
                x.RunId,
                x.PieceUid,
                x.PieceSeqIndex,
                x.DeviceKey,
                x.CameraId,
                x.EncoderId,
                x.MeasuredLengthMm,
                x.TargetYStepMm,
                x.ReadFrameBufferCount,
                x.ReadProfileCount,
                x.ExpectedProfileCount,
                x.ValidProfileCount,
                x.InvalidProfileCount,
                x.MissingProfileCount,
                x.ProfileFidelityPct,
                x.ActualOverExpectedPct,
                x.EffectiveYStepMm,
                x.DetailFidelityGrade,
                x.DroppedFrameCount,
                x.MissedTriggerCount,
                x.QualityFlagsJson,
                x.TsUtc))
            .ToListAsync(ct);
    }

    public async Task<AcquisitionFidelitySummaryDto> GetRunFidelitySummaryAsync(Guid runId, CancellationToken ct = default)
    {
        var query = _db.PieceAcquisitionMetrics.AsNoTracking().Where(x => x.RunId == runId);
        var rows = await query.ToListAsync(ct);
        if (rows.Count == 0)
        {
            return new AcquisitionFidelitySummaryDto(runId, 0, null, null, 0, 0, 0, null, null);
        }

        var pieceCount = rows.Select(x => x.PieceUid).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        return new AcquisitionFidelitySummaryDto(
            runId,
            pieceCount,
            Math.Round(rows.Average(x => x.ProfileFidelityPct), 2),
            rows.Min(x => x.ProfileFidelityPct),
            rows.Count(x => x.ProfileFidelityPct < _options.WarningFidelityPct),
            rows.Count(x => x.DroppedFrameCount > 0),
            rows.Count(x => x.MissedTriggerCount > 0),
            rows.Min(x => x.TsUtc),
            rows.Max(x => x.TsUtc));
    }

    private static AcquisitionSourceState MapState(string? state)
    {
        return state?.ToUpperInvariant() switch
        {
            "RUNNING" or "CONNECTED" => AcquisitionSourceState.Running,
            "DEGRADED" => AcquisitionSourceState.Degraded,
            "FAULTED" or "DISCONNECTED" or "ERROR" => AcquisitionSourceState.Faulted,
            "STOPPED" => AcquisitionSourceState.Stopped,
            "STARTING" => AcquisitionSourceState.Starting,
            "STOPPING" => AcquisitionSourceState.Stopping,
            _ => AcquisitionSourceState.Unknown
        };
    }
}

public sealed record CameraHealthEventDto(
    string DeviceKey,
    DateTime TsUtc,
    string State,
    int? LinkSpeedMbps,
    decimal? ProfileRateHz,
    decimal? FrameRateHz,
    long DroppedFrameCount,
    long MissedTriggerCount,
    long ResendCount,
    decimal? BufferFillPct,
    decimal? TemperatureC,
    int? EdgeBacklogCount,
    long? LastFrameId,
    long? LastProfileIndex,
    string QualityFlagsJson);

public sealed record CameraConfigurationSnapshotDto(
    Guid Id,
    string DeviceKey,
    string ConfigHash,
    DateTime AppliedAtUtc,
    string? AppliedBy,
    int? ProfilesPerImage,
    decimal? XStepMm,
    decimal? YStepMm,
    string? PixelFormat,
    int? RectifiedWidthPx,
    string? CalibrationVersion,
    string RoiJson,
    string RawGenicamJson);

public sealed record EncoderHealthEventDto(
    string EncoderId,
    string? DeviceKey,
    DateTime TsUtc,
    long? RawTicks,
    long? DeltaTicks,
    decimal? PositionMm,
    string Direction,
    decimal? FrequencyHz,
    string Quality,
    long? Sequence,
    decimal SpeedMps,
    bool IsStopped);
