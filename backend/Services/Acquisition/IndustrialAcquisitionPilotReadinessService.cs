using Bakery.Api.Data;
using Bakery.Api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Bakery.Api.Services;

public sealed class IndustrialAcquisitionPilotReadinessService
{
    private const decimal SatTargetBeltSpeedMps = 3.000m;
    private const decimal SatMinimumFidelityPct = 98.00m;
    private const decimal BeltSpeedToleranceMps = 0.050m;

    private readonly AppDbContext _db;
    private readonly IndustrialAcquisitionOptions _options;

    public IndustrialAcquisitionPilotReadinessService(AppDbContext db, IOptions<IndustrialAcquisitionOptions> options)
    {
        _db = db;
        _options = options.Value;
    }

    public async Task<IndustrialAcquisitionPilotReadinessDto> GetReadinessAsync(Guid? runId, CancellationToken ct = default)
    {
        var evaluatedAtUtc = DateTime.UtcNow;
        var deviceKeys = _options.Devices.Where(x => x.IsEnabled).Select(x => x.DeviceKey).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var latestHealth = new List<IndustrialReadinessDeviceHealthDto>();

        foreach (var key in deviceKeys)
        {
            var health = await _db.CameraHealthEvents.AsNoTracking()
                .Where(x => x.DeviceKey == key)
                .OrderByDescending(x => x.TsUtc)
                .FirstOrDefaultAsync(ct);

            latestHealth.Add(new IndustrialReadinessDeviceHealthDto(
                key,
                health?.State ?? "UNKNOWN",
                health?.TsUtc,
                health?.ProfileRateHz,
                health?.DroppedFrameCount ?? 0,
                health?.MissedTriggerCount ?? 0,
                health?.EdgeBacklogCount,
                health?.QualityFlagsJson));
        }

        var metricsQuery = _db.PieceAcquisitionMetrics.AsNoTracking();
        if (runId.HasValue)
        {
            metricsQuery = metricsQuery.Where(x => x.RunId == runId.Value);
        }
        else
        {
            var since = evaluatedAtUtc.AddHours(-8);
            metricsQuery = metricsQuery.Where(x => x.TsUtc >= since);
        }

        var metrics = await metricsQuery.ToListAsync(ct);
        var evidenceQuery = _db.IndustrialAcquisitionSatEvidences.AsNoTracking();
        if (runId.HasValue)
        {
            evidenceQuery = evidenceQuery.Where(x => x.RunId == runId.Value);
        }

        var evidence = await evidenceQuery
            .OrderByDescending(x => x.StartedAtUtc)
            .Take(200)
            .ToListAsync(ct);

        var latestSatEvidence = evidence.FirstOrDefault(x => string.Equals(x.EvidenceType, IndustrialSatEvidenceTypes.Sat8HourRun, StringComparison.OrdinalIgnoreCase));
        var gates = new List<IndustrialPilotReadinessGateDto>();

        gates.Add(BuildGate(
            "PRODUCTION_SIMULATOR_GUARD",
            _options.AllowSimulatorInProduction ? "BLOCKED" : "PASS",
            _options.AllowSimulatorInProduction
                ? "Simulator-as-real is allowed by configuration. Pilot must fail closed instead."
                : "Simulator-as-real is rejected by configuration; simulator remains available only for explicit test/demo mode."));

        gates.Add(BuildGate(
            "PRODUCTION_MODE_ENABLED",
            _options.ProductionMode ? "PASS" : "WARNING",
            _options.ProductionMode
                ? "Industrial production mode is enabled."
                : "Industrial production mode is currently disabled in this configuration. Enable before SAT/pilot execution."));

        var healthyDeviceCount = latestHealth.Count(x => IsRunningOrConnected(x.State) && x.LastSeenUtc.HasValue && evaluatedAtUtc - x.LastSeenUtc.Value <= TimeSpan.FromSeconds(5));
        gates.Add(BuildGate(
            "ALL_FOUR_DEVICES_ACTIVE",
            healthyDeviceCount == deviceKeys.Length && deviceKeys.Length == 4 ? "PASS" : "BLOCKED",
            $"{healthyDeviceCount}/{deviceKeys.Length} enabled devices have recent RUNNING/CONNECTED health evidence."));

        var rulerMetrics = metrics.Where(x => x.DeviceKey == IndustrialDeviceKeys.P1Ruler || x.DeviceKey == IndustrialDeviceKeys.P2Ruler || x.DeviceKey == IndustrialDeviceKeys.P3Ruler).ToList();
        var minimumFidelity = rulerMetrics.Count == 0 ? (decimal?)null : rulerMetrics.Min(x => x.ProfileFidelityPct);
        gates.Add(BuildGate(
            "PROFILE_FIDELITY_98_PCT",
            minimumFidelity.HasValue && minimumFidelity.Value >= SatMinimumFidelityPct ? "PASS" : "BLOCKED",
            minimumFidelity.HasValue
                ? $"Minimum Ruler profile fidelity evidence is {minimumFidelity.Value:0.00}% for the selected run/window. SAT target is >= {SatMinimumFidelityPct:0.00}%."
                : "No Ruler piece acquisition metrics were found for the selected run/window."));

        var dropped = metrics.Sum(x => (long)x.DroppedFrameCount);
        var missed = metrics.Sum(x => (long)x.MissedTriggerCount);
        gates.Add(BuildGate(
            "NO_DROPPED_FRAMES_OR_MISSED_TRIGGERS",
            dropped == 0 && missed == 0 && metrics.Count > 0 ? "PASS" : "BLOCKED",
            $"DroppedFrameCount={dropped}; MissedTriggerCount={missed}; metric rows={metrics.Count}."));

        var satPass = latestSatEvidence is not null &&
                      string.Equals(latestSatEvidence.Status, "PASS", StringComparison.OrdinalIgnoreCase) &&
                      latestSatEvidence.DurationHours >= 8.000m &&
                      latestSatEvidence.BeltSpeedMps >= SatTargetBeltSpeedMps - BeltSpeedToleranceMps &&
                      latestSatEvidence.AllDevicesActive == true &&
                      latestSatEvidence.MinimumProfileFidelityPct >= SatMinimumFidelityPct;
        gates.Add(BuildGate(
            "SAT_8_HOUR_3_MPS",
            satPass ? "PASS" : "BLOCKED",
            latestSatEvidence is null
                ? "No SAT_8H_RUN evidence record is present. Do not declare pilot-ready."
                : $"Latest SAT evidence status={latestSatEvidence.Status}, duration={latestSatEvidence.DurationHours:0.###}h, belt={latestSatEvidence.BeltSpeedMps:0.###}m/s, allDevicesActive={latestSatEvidence.AllDevicesActive}, minFidelity={latestSatEvidence.MinimumProfileFidelityPct:0.##}%."));

        var hardwareEvidencePass = deviceKeys.All(deviceKey => evidence.Any(x => string.Equals(x.EvidenceType, IndustrialSatEvidenceTypes.HardwareValidation, StringComparison.OrdinalIgnoreCase) && string.Equals(x.DeviceKey, deviceKey, StringComparison.OrdinalIgnoreCase) && string.Equals(x.Status, "PASS", StringComparison.OrdinalIgnoreCase)));
        gates.Add(BuildGate(
            "PER_DEVICE_HARDWARE_VALIDATION",
            hardwareEvidencePass ? "PASS" : "BLOCKED",
            hardwareEvidencePass
                ? "Hardware validation evidence exists for every enabled acquisition point."
                : "Missing PASS evidence for one or more enabled devices. Required: vendor discovery, real streaming/results, encoder validation and NIC validation."));

        var requiredHil = new[]
        {
            IndustrialSatEvidenceTypes.HilPowerCycle,
            IndustrialSatEvidenceTypes.HilRulerUnplug,
            IndustrialSatEvidenceTypes.HilEncoderNoise,
            IndustrialSatEvidenceTypes.HilDbBackpressure,
            IndustrialSatEvidenceTypes.HilReflectanceBenchmark,
            IndustrialSatEvidenceTypes.HilSimulatorProductionGuard,
            IndustrialSatEvidenceTypes.HilEdgeRestart,
            IndustrialSatEvidenceTypes.HilBackendRestart,
            IndustrialSatEvidenceTypes.HilVisTimeout
        };
        var hilPass = requiredHil.All(t => evidence.Any(x => string.Equals(x.EvidenceType, t, StringComparison.OrdinalIgnoreCase) && string.Equals(x.Status, "PASS", StringComparison.OrdinalIgnoreCase)));
        gates.Add(BuildGate(
            "FAILURE_SCENARIO_HIL_TESTS",
            hilPass ? "PASS" : "BLOCKED",
            hilPass
                ? "Required HIL/failure scenario evidence is present."
                : "Missing PASS evidence for one or more required HIL tests: camera power cycle, Ruler unplug, encoder noise, DB slowdown/backpressure, reflectance benchmark, simulator production guard, Edge restart, backend restart and VIS timeout."));

        var blockerRows = evidence.Where(x => string.Equals(x.Status, "BLOCKED", StringComparison.OrdinalIgnoreCase) || !string.IsNullOrWhiteSpace(x.BlockerKey)).ToList();
        gates.Add(BuildGate(
            "OPEN_BLOCKERS_CLOSED_OR_ACCEPTED",
            blockerRows.Count == 0 ? "PASS" : "BLOCKED",
            blockerRows.Count == 0
                ? "No open blocker evidence rows are recorded for the selected scope."
                : $"{blockerRows.Count} blocker evidence row(s) remain open or require approval."));

        var status = gates.Any(x => x.Status == "BLOCKED") ? "BLOCKED" : gates.Any(x => x.Status == "WARNING") ? "WARNING" : "READY_FOR_INDUSTRIAL_PILOT";

        return new IndustrialAcquisitionPilotReadinessDto(
            evaluatedAtUtc,
            runId,
            status,
            _options.ProductionMode,
            _options.AllowSimulatorInProduction,
            deviceKeys,
            latestHealth,
            new IndustrialReadinessMetricSummaryDto(metrics.Count, metrics.Select(x => x.PieceUid).Distinct(StringComparer.OrdinalIgnoreCase).Count(), minimumFidelity, dropped, missed),
            latestSatEvidence is null ? null : MapEvidence(latestSatEvidence),
            evidence.Take(25).Select(MapEvidence).ToList(),
            gates);
    }

    public async Task<IndustrialSatEvidenceDto> RecordEvidenceAsync(IndustrialSatEvidenceRequest request, string createdBy, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.EvidenceType))
        {
            throw new InvalidOperationException("EvidenceType is required.");
        }

        if (!string.IsNullOrWhiteSpace(request.DeviceKey) && !IndustrialDeviceKeys.All.Contains(request.DeviceKey))
        {
            throw new InvalidOperationException($"Unknown DeviceKey '{request.DeviceKey}'.");
        }

        var status = string.IsNullOrWhiteSpace(request.Status) ? "OPEN" : request.Status.Trim().ToUpperInvariant();
        if (status is not ("OPEN" or "PASS" or "FAIL" or "BLOCKED" or "WAIVED"))
        {
            throw new InvalidOperationException("Status must be OPEN, PASS, FAIL, BLOCKED or WAIVED.");
        }

        var entity = new IndustrialAcquisitionSatEvidence
        {
            RunId = request.RunId,
            EvidenceType = request.EvidenceType.Trim().ToUpperInvariant(),
            DeviceKey = string.IsNullOrWhiteSpace(request.DeviceKey) ? null : request.DeviceKey.Trim().ToUpperInvariant(),
            Status = status,
            StartedAtUtc = request.StartedAtUtc ?? DateTime.UtcNow,
            CompletedAtUtc = request.CompletedAtUtc,
            DurationHours = request.DurationHours,
            BeltSpeedMps = request.BeltSpeedMps,
            AllDevicesActive = request.AllDevicesActive,
            MinimumProfileFidelityPct = request.MinimumProfileFidelityPct,
            AcceptedPieceCount = request.AcceptedPieceCount,
            RejectedPieceCount = request.RejectedPieceCount,
            DroppedFrameCount = request.DroppedFrameCount,
            MissedTriggerCount = request.MissedTriggerCount,
            EdgeBacklogMaxCount = request.EdgeBacklogMaxCount,
            RawRingBufferMaxFillPct = request.RawRingBufferMaxFillPct,
            BlockerKey = string.IsNullOrWhiteSpace(request.BlockerKey) ? null : request.BlockerKey.Trim(),
            EvidenceUri = string.IsNullOrWhiteSpace(request.EvidenceUri) ? null : request.EvidenceUri.Trim(),
            EvidenceHash = string.IsNullOrWhiteSpace(request.EvidenceHash) ? null : request.EvidenceHash.Trim(),
            Notes = request.Notes,
            CreatedBy = createdBy,
            Source = "industrial-acquisition-sat"
        };

        _db.IndustrialAcquisitionSatEvidences.Add(entity);
        await _db.SaveChangesAsync(ct);
        return MapEvidence(entity);
    }

    private static IndustrialPilotReadinessGateDto BuildGate(string key, string status, string message) => new(key, status, message);

    private static bool IsRunningOrConnected(string? state) => state?.ToUpperInvariant() is "RUNNING" or "CONNECTED";

    private static IndustrialSatEvidenceDto MapEvidence(IndustrialAcquisitionSatEvidence x) => new(
        x.Id,
        x.RunId,
        x.EvidenceType,
        x.DeviceKey,
        x.Status,
        x.StartedAtUtc,
        x.CompletedAtUtc,
        x.DurationHours,
        x.BeltSpeedMps,
        x.AllDevicesActive,
        x.MinimumProfileFidelityPct,
        x.AcceptedPieceCount,
        x.RejectedPieceCount,
        x.DroppedFrameCount,
        x.MissedTriggerCount,
        x.EdgeBacklogMaxCount,
        x.RawRingBufferMaxFillPct,
        x.BlockerKey,
        x.EvidenceUri,
        x.EvidenceHash,
        x.Notes,
        x.CreatedBy,
        x.CreatedAtUtc);
}

public static class IndustrialSatEvidenceTypes
{
    public const string Sat8HourRun = "SAT_8H_RUN";
    public const string HardwareValidation = "HARDWARE_VALIDATION";
    public const string HilPowerCycle = "HIL_POWER_CYCLE";
    public const string HilRulerUnplug = "HIL_RULER_UNPLUG";
    public const string HilEncoderNoise = "HIL_ENCODER_NOISE";
    public const string HilDbBackpressure = "HIL_DB_BACKPRESSURE";
    public const string HilReflectanceBenchmark = "HIL_REFLECTANCE_BENCHMARK";
    public const string HilSimulatorProductionGuard = "HIL_SIMULATOR_PRODUCTION_GUARD";
    public const string HilEdgeRestart = "HIL_EDGE_RESTART";
    public const string HilBackendRestart = "HIL_BACKEND_RESTART";
    public const string HilVisTimeout = "HIL_VIS_TIMEOUT";
}

public sealed record IndustrialAcquisitionPilotReadinessDto(
    DateTime EvaluatedAtUtc,
    Guid? RunId,
    string Status,
    bool ProductionMode,
    bool AllowSimulatorInProduction,
    IReadOnlyList<string> EnabledDeviceKeys,
    IReadOnlyList<IndustrialReadinessDeviceHealthDto> DeviceHealth,
    IndustrialReadinessMetricSummaryDto MetricSummary,
    IndustrialSatEvidenceDto? LatestSatEvidence,
    IReadOnlyList<IndustrialSatEvidenceDto> RecentEvidence,
    IReadOnlyList<IndustrialPilotReadinessGateDto> Gates);

public sealed record IndustrialReadinessDeviceHealthDto(
    string DeviceKey,
    string State,
    DateTime? LastSeenUtc,
    decimal? ProfileRateHz,
    long DroppedFrameCount,
    long MissedTriggerCount,
    int? EdgeBacklogCount,
    string? QualityFlagsJson);

public sealed record IndustrialReadinessMetricSummaryDto(
    int MetricRowCount,
    int PieceCount,
    decimal? MinimumProfileFidelityPct,
    long DroppedFrameCount,
    long MissedTriggerCount);

public sealed record IndustrialPilotReadinessGateDto(
    string Key,
    string Status,
    string Message);

public sealed record IndustrialSatEvidenceDto(
    Guid Id,
    Guid? RunId,
    string EvidenceType,
    string? DeviceKey,
    string Status,
    DateTime StartedAtUtc,
    DateTime? CompletedAtUtc,
    decimal? DurationHours,
    decimal? BeltSpeedMps,
    bool? AllDevicesActive,
    decimal? MinimumProfileFidelityPct,
    int? AcceptedPieceCount,
    int? RejectedPieceCount,
    long? DroppedFrameCount,
    long? MissedTriggerCount,
    int? EdgeBacklogMaxCount,
    decimal? RawRingBufferMaxFillPct,
    string? BlockerKey,
    string? EvidenceUri,
    string? EvidenceHash,
    string? Notes,
    string? CreatedBy,
    DateTime CreatedAtUtc);

public sealed record IndustrialSatEvidenceRequest(
    Guid? RunId,
    string EvidenceType,
    string? DeviceKey,
    string? Status,
    DateTime? StartedAtUtc,
    DateTime? CompletedAtUtc,
    decimal? DurationHours,
    decimal? BeltSpeedMps,
    bool? AllDevicesActive,
    decimal? MinimumProfileFidelityPct,
    int? AcceptedPieceCount,
    int? RejectedPieceCount,
    long? DroppedFrameCount,
    long? MissedTriggerCount,
    int? EdgeBacklogMaxCount,
    decimal? RawRingBufferMaxFillPct,
    string? BlockerKey,
    string? EvidenceUri,
    string? EvidenceHash,
    string? Notes);
