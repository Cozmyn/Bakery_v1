using System.Collections.Concurrent;
using System.Text.Json;
using Bakery.Acquisition.Edge.Configuration;
using Bakery.Acquisition.Edge.Contracts;
using Bakery.Acquisition.Edge.Infrastructure;
using Microsoft.Extensions.Options;

namespace Bakery.Acquisition.Edge.Services;

public interface IRulerBeltBaselineStore
{
    IReadOnlyList<Calibration3DBeltBaselineSnapshot> GetAll();
    Calibration3DBeltBaselineSnapshot Get(string deviceKey);
    Calibration3DBeltBaselineSnapshot StartCapture(string deviceKey, string requestedBy, string reason, int? requiredSampleCount);
    bool TryCompleteRequestedCapture(string deviceKey, IReadOnlyList<RulerProfilePointSample> fullLineSamples, out Calibration3DBeltBaselineSnapshot baseline);
    decimal ExpectedHeightMm(string deviceKey, RulerProfilePointSample point);
}

public sealed class RulerBeltBaselineStore : IRulerBeltBaselineStore
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly IOptionsMonitor<EdgeAcquisitionOptions> _options;
    private readonly ILogger<RulerBeltBaselineStore> _logger;
    private readonly IBackendPublisher _publisher;
    private readonly ConcurrentDictionary<string, Calibration3DBeltBaselineSnapshot> _baselines = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, PendingCapture> _pending = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _fileLock = new();

    public RulerBeltBaselineStore(IOptionsMonitor<EdgeAcquisitionOptions> options, ILogger<RulerBeltBaselineStore> logger, IBackendPublisher publisher)
    {
        _options = options;
        _logger = logger;
        _publisher = publisher;
        LoadFromDisk();
    }

    public IReadOnlyList<Calibration3DBeltBaselineSnapshot> GetAll()
    {
        return RulerDeviceKeys()
            .Select(Get)
            .OrderBy(x => x.DeviceKey, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public Calibration3DBeltBaselineSnapshot Get(string deviceKey)
    {
        if (_baselines.TryGetValue(deviceKey, out var baseline)) return baseline;
        if (_pending.TryGetValue(deviceKey, out var pending))
        {
            return new Calibration3DBeltBaselineSnapshot(
                DeviceKey: deviceKey,
                Status: "CAPTURE_REQUESTED",
                CalibrationVersion: null,
                CapturedAtUtc: pending.RequestedAtUtc,
                CapturedBy: pending.RequestedBy,
                SampleCount: 0,
                PlaneA: 0m,
                PlaneB: 0m,
                PlaneC: 0m,
                MinHeightMm: null,
                MaxHeightMm: null,
                StdDevMm: null,
                MaxAbsResidualMm: null,
                Quality: "WAITING_FOR_EMPTY_BELT_LINE",
                Message: $"Empty-belt baseline capture requested. Waiting for the next full line with at least {pending.RequiredSampleCount} valid belt samples.");
        }

        return new Calibration3DBeltBaselineSnapshot(
            DeviceKey: deviceKey,
            Status: "MISSING",
            CalibrationVersion: null,
            CapturedAtUtc: null,
            CapturedBy: null,
            SampleCount: 0,
            PlaneA: 0m,
            PlaneB: 0m,
            PlaneC: 0m,
            MinHeightMm: null,
            MaxHeightMm: null,
            StdDevMm: null,
            MaxAbsResidualMm: null,
            Quality: "NOT_CALIBRATED",
            Message: "No empty-belt baseline has been captured for this Ruler. Piece detection is blocked unless fallback absolute-Z mode is explicitly allowed.");
    }

    public Calibration3DBeltBaselineSnapshot StartCapture(string deviceKey, string requestedBy, string reason, int? requiredSampleCount)
    {
        if (!RulerDeviceKeys().Contains(deviceKey, StringComparer.OrdinalIgnoreCase))
        {
            return new Calibration3DBeltBaselineSnapshot(deviceKey, "NOT_SUPPORTED", null, DateTime.UtcNow, requestedBy, 0, 0m, 0m, 0m, null, null, null, null, "ERROR", "Belt baseline capture is supported only for P1_RULER, P2_RULER and P3_RULER.");
        }

        var minSamples = Math.Max(50, requiredSampleCount ?? _options.CurrentValue.Calibration3DPreview.BeltBaselineMinimumSamples);
        _pending[deviceKey] = new PendingCapture(DateTime.UtcNow, requestedBy, reason, minSamples);
        _logger.LogWarning("Empty-belt baseline capture requested for {DeviceKey}; requestedBy={RequestedBy}; reason={Reason}; requiredSamples={RequiredSamples}", deviceKey, requestedBy, reason, minSamples);
        return Get(deviceKey);
    }

    public bool TryCompleteRequestedCapture(string deviceKey, IReadOnlyList<RulerProfilePointSample> fullLineSamples, out Calibration3DBeltBaselineSnapshot baseline)
    {
        baseline = Get(deviceKey);
        if (!_pending.TryGetValue(deviceKey, out var pending)) return false;

        var valid = fullLineSamples.Where(x => x.IsValid).ToArray();
        if (valid.Length < pending.RequiredSampleCount)
        {
            baseline = new Calibration3DBeltBaselineSnapshot(deviceKey, "CAPTURE_WAITING_FOR_MORE_SAMPLES", null, pending.RequestedAtUtc, pending.RequestedBy, valid.Length, 0m, 0m, 0m, null, null, null, null, "INSUFFICIENT_SAMPLES", $"Only {valid.Length} valid belt samples were received; {pending.RequiredSampleCount} required.");
            return false;
        }

        baseline = ComputeBaseline(deviceKey, valid, pending.RequestedBy, pending.Reason);
        _baselines[deviceKey] = baseline;
        _pending.TryRemove(deviceKey, out _);
        SaveToDisk();
        if (!_publisher.TryEnqueueBeltBaseline(baseline))
        {
            _logger.LogWarning("Failed to enqueue belt baseline ingest for {DeviceKey}; version={Version}", deviceKey, baseline.CalibrationVersion);
        }
        _logger.LogInformation("Captured empty-belt baseline for {DeviceKey}; version={Version}; status={Status}; samples={Samples}; stdDevMm={StdDevMm}; maxResidualMm={MaxResidualMm}", deviceKey, baseline.CalibrationVersion, baseline.Status, baseline.SampleCount, baseline.StdDevMm, baseline.MaxAbsResidualMm);
        return true;
    }

    public decimal ExpectedHeightMm(string deviceKey, RulerProfilePointSample point)
    {
        var baseline = Get(deviceKey);
        if (!string.Equals(baseline.Status, "ACTIVE", StringComparison.OrdinalIgnoreCase)) return 0m;
        return baseline.PlaneA * point.XMm + baseline.PlaneB * point.YMm + baseline.PlaneC;
    }

    private Calibration3DBeltBaselineSnapshot ComputeBaseline(string deviceKey, IReadOnlyList<RulerProfilePointSample> samples, string requestedBy, string reason)
    {
        var coeff = FitPlane(samples);
        var residuals = samples.Select(x => x.HeightMm - (coeff.A * x.XMm + coeff.B * x.YMm + coeff.C)).ToArray();
        var mean = residuals.Average();
        var variance = residuals.Select(x => Math.Pow((double)(x - mean), 2)).Average();
        var stdDev = Math.Round((decimal)Math.Sqrt(variance), 3, MidpointRounding.AwayFromZero);
        var maxAbs = Math.Round(residuals.Select(x => Math.Abs(x)).Max(), 3, MidpointRounding.AwayFromZero);
        var maxAllowed = _options.CurrentValue.Calibration3DPreview.BeltBaselineMaxStdDevMm;
        var quality = stdDev <= maxAllowed ? "OK" : "NOISY_BASELINE";
        var version = $"belt-{deviceKey}-{DateTime.UtcNow:yyyyMMddHHmmss}";
        return new Calibration3DBeltBaselineSnapshot(
            DeviceKey: deviceKey,
            Status: quality == "OK" ? "ACTIVE" : "INVALID_NOISY_BASELINE",
            CalibrationVersion: version,
            CapturedAtUtc: DateTime.UtcNow,
            CapturedBy: string.IsNullOrWhiteSpace(requestedBy) ? "unknown" : requestedBy,
            SampleCount: samples.Count,
            PlaneA: Math.Round(coeff.A, 9, MidpointRounding.AwayFromZero),
            PlaneB: Math.Round(coeff.B, 9, MidpointRounding.AwayFromZero),
            PlaneC: Math.Round(coeff.C, 6, MidpointRounding.AwayFromZero),
            MinHeightMm: samples.Min(x => x.HeightMm),
            MaxHeightMm: samples.Max(x => x.HeightMm),
            StdDevMm: stdDev,
            MaxAbsResidualMm: maxAbs,
            Quality: quality,
            Message: quality == "OK"
                ? $"Active empty-belt baseline. Reason: {reason}"
                : $"Baseline capture rejected for production segmentation because noise is above target; recapture after cleaning/stabilizing belt. Reason: {reason}");
    }

    private static (decimal A, decimal B, decimal C) FitPlane(IReadOnlyList<RulerProfilePointSample> samples)
    {
        // Least squares for z = A*x + B*y + C. Uses decimal accumulation and double solve for numeric stability.
        decimal sx = 0m, sy = 0m, sz = 0m, sxx = 0m, syy = 0m, sxy = 0m, sxz = 0m, syz = 0m;
        foreach (var p in samples)
        {
            sx += p.XMm;
            sy += p.YMm;
            sz += p.HeightMm;
            sxx += p.XMm * p.XMm;
            syy += p.YMm * p.YMm;
            sxy += p.XMm * p.YMm;
            sxz += p.XMm * p.HeightMm;
            syz += p.YMm * p.HeightMm;
        }

        var n = (decimal)samples.Count;
        var matrix = new double[,]
        {
            { (double)sxx, (double)sxy, (double)sx, (double)sxz },
            { (double)sxy, (double)syy, (double)sy, (double)syz },
            { (double)sx,  (double)sy,  (double)n,  (double)sz  }
        };

        if (!Solve3x3(matrix, out var a, out var b, out var c))
        {
            return (0m, 0m, Math.Round(samples.Average(x => x.HeightMm), 6, MidpointRounding.AwayFromZero));
        }

        return ((decimal)a, (decimal)b, (decimal)c);
    }

    private static bool Solve3x3(double[,] m, out double a, out double b, out double c)
    {
        for (var pivot = 0; pivot < 3; pivot++)
        {
            var best = pivot;
            for (var row = pivot + 1; row < 3; row++)
            {
                if (Math.Abs(m[row, pivot]) > Math.Abs(m[best, pivot])) best = row;
            }
            if (Math.Abs(m[best, pivot]) < 1e-9)
            {
                a = b = c = 0;
                return false;
            }
            if (best != pivot)
            {
                for (var col = pivot; col < 4; col++) (m[pivot, col], m[best, col]) = (m[best, col], m[pivot, col]);
            }
            var div = m[pivot, pivot];
            for (var col = pivot; col < 4; col++) m[pivot, col] /= div;
            for (var row = 0; row < 3; row++)
            {
                if (row == pivot) continue;
                var factor = m[row, pivot];
                for (var col = pivot; col < 4; col++) m[row, col] -= factor * m[pivot, col];
            }
        }
        a = m[0, 3];
        b = m[1, 3];
        c = m[2, 3];
        return true;
    }

    private IReadOnlyList<string> RulerDeviceKeys() => _options.CurrentValue.EnabledDevices()
        .Where(x => x.Kind == EdgeDeviceKind.Ruler3D)
        .Select(x => x.DeviceKey)
        .ToArray();

    private string BaselineFilePath()
    {
        var root = _options.CurrentValue.RawRingBuffer.RootPath;
        return Path.Combine(root, "_calibration", "ruler-belt-baselines.json");
    }

    private void LoadFromDisk()
    {
        try
        {
            var path = BaselineFilePath();
            if (!File.Exists(path)) return;
            var snapshots = JsonSerializer.Deserialize<List<Calibration3DBeltBaselineSnapshot>>(File.ReadAllText(path), JsonOptions) ?? new();
            foreach (var snapshot in snapshots.Where(x => !string.IsNullOrWhiteSpace(x.DeviceKey)))
            {
                _baselines[snapshot.DeviceKey] = snapshot;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to load persisted Ruler belt baselines. Piece detection will require baseline recapture.");
        }
    }

    private void SaveToDisk()
    {
        lock (_fileLock)
        {
            try
            {
                var path = BaselineFilePath();
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, JsonSerializer.Serialize(_baselines.Values.OrderBy(x => x.DeviceKey), JsonOptions));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to persist Ruler belt baselines to disk.");
            }
        }
    }

    private sealed record PendingCapture(DateTime RequestedAtUtc, string RequestedBy, string Reason, int RequiredSampleCount);
}
