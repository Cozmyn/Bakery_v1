using Bakery.Api.Data;
using Bakery.Api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Bakery.Api.Services;

/// <summary>
/// Market deployment gate service. Unlike pilot-readiness, this service verifies productization gates:
/// storage lifecycle, multi-device calibration, endurance/failure evidence, production security posture,
/// and real hardware evidence records. It never turns missing evidence into a pass.
/// </summary>
public sealed class IndustrialAcquisitionMarketReadinessService
{
    private const decimal TargetBeltSpeedMps = 3.000m;
    private const decimal MinimumFidelityPct = 98.00m;
    private const decimal MaxRawRingFillPct = 85.00m;
    private readonly AppDbContext _db;
    private readonly IndustrialAcquisitionOptions _options;

    public IndustrialAcquisitionMarketReadinessService(AppDbContext db, IOptions<IndustrialAcquisitionOptions> options)
    {
        _db = db;
        _options = options.Value;
    }

    public async Task<IndustrialAcquisitionMarketReadinessDto> GetReadinessAsync(Guid? runId, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var deviceKeys = _options.Devices.Where(x => x.IsEnabled).Select(x => x.DeviceKey).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var gates = new List<IndustrialMarketReadinessGateDto>();

        gates.Add(Gate("PRODUCTION_MODE_FAIL_CLOSED", _options.ProductionMode && !_options.AllowSimulatorInProduction, _options.ProductionMode && !_options.AllowSimulatorInProduction
            ? "Backend industrial production mode rejects simulator-as-real behavior."
            : "Enable IndustrialAcquisition__ProductionMode=true and keep AllowSimulatorInProduction=false."));

        gates.Add(Gate("EDGE_REAL_HARDWARE_REQUIRED", _options.RequireRealHardwareForReadiness, _options.RequireRealHardwareForReadiness
            ? "Backend readiness requires implemented real hardware source evidence."
            : "Set IndustrialAcquisition__RequireRealHardwareForReadiness=true for market deployments."));

        gates.Add(Gate("ALL_FOUR_DEVICES_CONFIGURED", deviceKeys.Length == 4 && IndustrialDeviceKeys.All.All(x => deviceKeys.Contains(x, StringComparer.OrdinalIgnoreCase)),
            $"Configured device keys: {string.Join(", ", deviceKeys)}."));

        var latestHealth = await LatestHealthAsync(deviceKeys, ct);
        var activeHealth = latestHealth.Count(x => IsRunningOrConnected(x.State) && x.TsUtc >= now.AddSeconds(-10));
        gates.Add(Gate("ALL_DEVICES_RECENT_RUNNING", activeHealth == deviceKeys.Length && deviceKeys.Length == 4,
            $"{activeHealth}/{deviceKeys.Length} devices have recent RUNNING/CONNECTED health evidence."));

        var activeBaselines = await _db.RulerBeltCalibrationSnapshots.AsNoTracking()
            .Where(x => x.IsActive && x.Quality == "OK")
            .GroupBy(x => x.DeviceKey)
            .Select(g => g.OrderByDescending(x => x.CapturedAtUtc).First())
            .ToListAsync(ct);
        var baselineCount = IndustrialDeviceKeys.Rulers.Count(key => activeBaselines.Any(x => string.Equals(x.DeviceKey, key, StringComparison.OrdinalIgnoreCase)));
        gates.Add(Gate("ACTIVE_RULER_BELT_BASELINES", baselineCount == 3,
            $"{baselineCount}/3 Ruler devices have active calibrated empty-belt baselines."));

        var metricsQuery = _db.PieceAcquisitionMetrics.AsNoTracking();
        if (runId.HasValue) metricsQuery = metricsQuery.Where(x => x.RunId == runId.Value);
        else metricsQuery = metricsQuery.Where(x => x.TsUtc >= now.AddHours(-24));
        var metricRows = await metricsQuery.ToListAsync(ct);
        var rulerMetrics = metricRows.Where(x => IndustrialDeviceKeys.Rulers.Contains(x.DeviceKey)).ToList();
        var minFidelity = rulerMetrics.Count == 0 ? (decimal?)null : rulerMetrics.Min(x => x.ProfileFidelityPct);
        gates.Add(Gate("RULER_FIDELITY_MARKET_THRESHOLD", minFidelity.HasValue && minFidelity.Value >= MinimumFidelityPct,
            minFidelity.HasValue ? $"Minimum Ruler fidelity is {minFidelity:0.00}%; market threshold is >= {MinimumFidelityPct:0.00}%." : "No Ruler metric evidence is available."));

        var dropped = metricRows.Sum(x => (long)x.DroppedFrameCount);
        var missed = metricRows.Sum(x => (long)x.MissedTriggerCount);
        gates.Add(Gate("ZERO_DROPPED_FRAMES_AND_MISSED_TRIGGERS", metricRows.Count > 0 && dropped == 0 && missed == 0,
            $"DroppedFrameCount={dropped}; MissedTriggerCount={missed}; metricRows={metricRows.Count}."));

        var evidenceQuery = _db.IndustrialAcquisitionSatEvidences.AsNoTracking();
        if (runId.HasValue) evidenceQuery = evidenceQuery.Where(x => x.RunId == runId.Value);
        var evidence = await evidenceQuery.OrderByDescending(x => x.StartedAtUtc).Take(500).ToListAsync(ct);

        var endurance = evidence.FirstOrDefault(x => string.Equals(x.EvidenceType, IndustrialMarketEvidenceTypes.Endurance24HourRun, StringComparison.OrdinalIgnoreCase));
        var endurancePass = endurance is not null && string.Equals(endurance.Status, "PASS", StringComparison.OrdinalIgnoreCase)
            && endurance.DurationHours.GetValueOrDefault() >= 24.000m
            && endurance.BeltSpeedMps.GetValueOrDefault() >= TargetBeltSpeedMps - 0.050m
            && endurance.AllDevicesActive == true
            && endurance.MinimumProfileFidelityPct.GetValueOrDefault() >= MinimumFidelityPct
            && (endurance.DroppedFrameCount ?? 1) == 0
            && (endurance.MissedTriggerCount ?? 1) == 0
            && (endurance.RawRingBufferMaxFillPct ?? 100m) <= MaxRawRingFillPct;
        gates.Add(Gate("ENDURANCE_24H_3MPS", endurancePass,
            endurance is null ? "No 24-hour market endurance evidence is recorded." : $"Latest 24h evidence status={endurance.Status}; duration={endurance.DurationHours:0.###}h; belt={endurance.BeltSpeedMps:0.###}m/s; minFidelity={endurance.MinimumProfileFidelityPct:0.##}%; dropped={endurance.DroppedFrameCount}; missed={endurance.MissedTriggerCount}; rawRingFill={endurance.RawRingBufferMaxFillPct:0.##}%."));

        var requiredEvidence = IndustrialMarketEvidenceTypes.RequiredMarketEvidenceTypes;
        var missingEvidence = requiredEvidence.Where(t => !evidence.Any(x => string.Equals(x.EvidenceType, t, StringComparison.OrdinalIgnoreCase) && string.Equals(x.Status, "PASS", StringComparison.OrdinalIgnoreCase))).ToArray();
        gates.Add(Gate("MARKET_FAILURE_AND_RELEASE_EVIDENCE", missingEvidence.Length == 0,
            missingEvidence.Length == 0 ? "All required market evidence records are PASS." : "Missing PASS evidence: " + string.Join(", ", missingEvidence)));

        var storage = await CheckStorageLifecycleAsync(ct);
        gates.Add(Gate("TIMESERIES_STORAGE_LIFECYCLE", storage.IsReady, storage.Message));

        var openBlockers = evidence.Where(x => string.Equals(x.Status, "BLOCKED", StringComparison.OrdinalIgnoreCase) || !string.IsNullOrWhiteSpace(x.BlockerKey)).ToArray();
        gates.Add(Gate("NO_OPEN_MARKET_BLOCKERS", openBlockers.Length == 0,
            openBlockers.Length == 0 ? "No open blocker evidence rows remain." : $"{openBlockers.Length} blocker evidence row(s) remain open."));

        var status = gates.Any(x => x.Status == "BLOCKED") ? "BLOCKED" : gates.Any(x => x.Status == "WARNING") ? "WARNING" : "MARKET_DEPLOYABLE";
        return new IndustrialAcquisitionMarketReadinessDto(now, runId, status, deviceKeys, latestHealth, activeBaselines.Select(x => x.DeviceKey).OrderBy(x => x).ToArray(), storage, new IndustrialMarketMetricSummaryDto(metricRows.Count, metricRows.Select(x => x.PieceUid).Distinct(StringComparer.OrdinalIgnoreCase).Count(), minFidelity, dropped, missed), evidence.Take(50).Select(MapEvidence).ToArray(), gates);
    }

    private async Task<List<IndustrialMarketDeviceHealthDto>> LatestHealthAsync(IReadOnlyList<string> deviceKeys, CancellationToken ct)
    {
        var result = new List<IndustrialMarketDeviceHealthDto>();
        foreach (var key in deviceKeys)
        {
            var health = await _db.CameraHealthEvents.AsNoTracking().Where(x => x.DeviceKey == key).OrderByDescending(x => x.TsUtc).FirstOrDefaultAsync(ct);
            result.Add(new IndustrialMarketDeviceHealthDto(key, health?.State ?? "UNKNOWN", health?.TsUtc, health?.ProfileRateHz, health?.DroppedFrameCount ?? 0, health?.MissedTriggerCount ?? 0, health?.EdgeBacklogCount));
        }
        return result;
    }

    private async Task<IndustrialMarketStorageLifecycleDto> CheckStorageLifecycleAsync(CancellationToken ct)
    {
        try
        {
            var connection = _db.Database.GetDbConnection();
            if (connection.State != System.Data.ConnectionState.Open) await connection.OpenAsync(ct);
            var required = new[] { "IndustrialCameraHealthFacts", "IndustrialPieceAcquisitionMetricFacts" };
            var found = new List<string>();
            await using var command = connection.CreateCommand();
            command.CommandText = @"
SELECT hypertable_name
FROM timescaledb_information.hypertables
WHERE hypertable_schema = 'public'
  AND hypertable_name IN ('IndustrialCameraHealthFacts', 'IndustrialPieceAcquisitionMetricFacts');";
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct)) found.Add(reader.GetString(0));
            var missing = required.Where(x => !found.Contains(x, StringComparer.OrdinalIgnoreCase)).ToArray();
            return new IndustrialMarketStorageLifecycleDto(missing.Length == 0, found.ToArray(), missing, missing.Length == 0 ? "Industrial acquisition fact hypertables are available for market-scale retention/compression." : "Missing fact hypertables: " + string.Join(", ", missing));
        }
        catch (Exception ex)
        {
            return new IndustrialMarketStorageLifecycleDto(false, Array.Empty<string>(), new[] { "UNKNOWN" }, "TimescaleDB storage lifecycle check failed: " + ex.Message);
        }
    }

    private static bool IsRunningOrConnected(string? state) => state?.ToUpperInvariant() is "RUNNING" or "CONNECTED";
    private static IndustrialMarketReadinessGateDto Gate(string key, bool pass, string message) => new(key, pass ? "PASS" : "BLOCKED", message);
    private static IndustrialSatEvidenceDto MapEvidence(IndustrialAcquisitionSatEvidence x) => new(x.Id, x.RunId, x.EvidenceType, x.DeviceKey, x.Status, x.StartedAtUtc, x.CompletedAtUtc, x.DurationHours, x.BeltSpeedMps, x.AllDevicesActive, x.MinimumProfileFidelityPct, x.AcceptedPieceCount, x.RejectedPieceCount, x.DroppedFrameCount, x.MissedTriggerCount, x.EdgeBacklogMaxCount, x.RawRingBufferMaxFillPct, x.BlockerKey, x.EvidenceUri, x.EvidenceHash, x.Notes, x.CreatedBy, x.CreatedAtUtc);
}

public static class IndustrialMarketEvidenceTypes
{
    public const string Endurance24HourRun = "MARKET_24H_ENDURANCE_RUN";
    public const string InstallUpgradeRollback = "MARKET_INSTALL_UPGRADE_ROLLBACK";
    public const string BackupRestoreRehearsal = "MARKET_BACKUP_RESTORE_REHEARSAL";
    public const string LoadTest = "MARKET_LOAD_TEST";
    public const string GrafanaAlertsValidated = "MARKET_GRAFANA_ALERTS_VALIDATED";
    public const string EdgeHostValidation = "MARKET_EDGE_HOST_VALIDATION";
    public const string SecurityReview = "MARKET_SECURITY_REVIEW";
    public const string LocalizationReview = "MARKET_LOCALIZATION_REVIEW";

    public static readonly IReadOnlyList<string> RequiredMarketEvidenceTypes = new[]
    {
        Endurance24HourRun,
        InstallUpgradeRollback,
        BackupRestoreRehearsal,
        LoadTest,
        GrafanaAlertsValidated,
        EdgeHostValidation,
        SecurityReview,
        LocalizationReview,
        IndustrialSatEvidenceTypes.HardwareValidation,
        IndustrialSatEvidenceTypes.HilPowerCycle,
        IndustrialSatEvidenceTypes.HilRulerUnplug,
        IndustrialSatEvidenceTypes.HilEncoderNoise,
        IndustrialSatEvidenceTypes.HilDbBackpressure,
        IndustrialSatEvidenceTypes.HilEdgeRestart,
        IndustrialSatEvidenceTypes.HilBackendRestart,
        IndustrialSatEvidenceTypes.HilVisTimeout
    };
}

public sealed record IndustrialAcquisitionMarketReadinessDto(
    DateTime EvaluatedAtUtc,
    Guid? RunId,
    string Status,
    IReadOnlyList<string> EnabledDeviceKeys,
    IReadOnlyList<IndustrialMarketDeviceHealthDto> DeviceHealth,
    IReadOnlyList<string> ActiveRulerBaselineDeviceKeys,
    IndustrialMarketStorageLifecycleDto StorageLifecycle,
    IndustrialMarketMetricSummaryDto MetricSummary,
    IReadOnlyList<IndustrialSatEvidenceDto> RecentEvidence,
    IReadOnlyList<IndustrialMarketReadinessGateDto> Gates);

public sealed record IndustrialMarketDeviceHealthDto(string DeviceKey, string State, DateTime? TsUtc, decimal? ProfileRateHz, long DroppedFrameCount, long MissedTriggerCount, int? EdgeBacklogCount);
public sealed record IndustrialMarketStorageLifecycleDto(bool IsReady, IReadOnlyList<string> FoundHypertables, IReadOnlyList<string> MissingHypertables, string Message);
public sealed record IndustrialMarketMetricSummaryDto(int MetricRowCount, int PieceCount, decimal? MinimumProfileFidelityPct, long DroppedFrameCount, long MissedTriggerCount);
public sealed record IndustrialMarketReadinessGateDto(string Key, string Status, string Message);
