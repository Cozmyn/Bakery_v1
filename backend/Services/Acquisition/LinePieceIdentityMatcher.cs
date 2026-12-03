using Bakery.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Api.Services;

public sealed class LinePieceIdentityMatcher
{
    private readonly AppDbContext _db;

    public LinePieceIdentityMatcher(AppDbContext db)
    {
        _db = db;
    }

    public async Task<LinePieceMatchResponse> MatchAsync(LinePieceMatchRequest request, CancellationToken ct)
    {
        var detections = request.Detections
            .Where(x => !string.IsNullOrWhiteSpace(x.DeviceKey) && !string.IsNullOrWhiteSpace(x.LocalPieceId))
            .ToArray();
        var offsets = await _db.LineCameraOffsets.AsNoTracking()
            .Where(x => x.IsEnabled)
            .ToListAsync(ct);

        var matches = new List<LinePieceMatchDto>();
        foreach (var source in detections.Where(x => x.EncoderPositionMm.HasValue))
        {
            foreach (var offset in offsets.Where(x => string.Equals(x.FromDeviceKey, source.DeviceKey, StringComparison.OrdinalIgnoreCase)))
            {
                var predicted = source.EncoderPositionMm!.Value + offset.DistanceMm;
                var candidates = detections
                    .Where(x => string.Equals(x.DeviceKey, offset.ToDeviceKey, StringComparison.OrdinalIgnoreCase) && x.EncoderPositionMm.HasValue)
                    .Select(x => new { Detection = x, Error = Math.Abs(x.EncoderPositionMm!.Value - predicted) })
                    .Where(x => x.Error <= offset.ToleranceMm)
                    .OrderBy(x => x.Error)
                    .ToArray();

                var best = candidates.FirstOrDefault();
                matches.Add(new LinePieceMatchDto(
                    SourceDeviceKey: source.DeviceKey,
                    SourceLocalPieceId: source.LocalPieceId,
                    TargetDeviceKey: offset.ToDeviceKey,
                    TargetLocalPieceId: best?.Detection.LocalPieceId,
                    PredictedTargetEncoderPositionMm: predicted,
                    ActualTargetEncoderPositionMm: best?.Detection.EncoderPositionMm,
                    ErrorMm: best?.Error,
                    ToleranceMm: offset.ToleranceMm,
                    Status: best is null ? "UNMATCHED_TARGET_NOT_FOUND" : "MATCHED",
                    Evidence: best is null
                        ? $"No {offset.ToDeviceKey} detection within +/-{offset.ToleranceMm:0.###} mm of predicted encoder position {predicted:0.###} mm."
                        : $"Matched by calibrated line offset {offset.DistanceMm:0.###} mm in encoder domain {offset.EncoderDomain}; error {best.Error:0.###} mm."));
            }
        }

        var matchedIds = matches.Where(x => x.TargetLocalPieceId is not null)
            .Select(x => (x.TargetDeviceKey, x.TargetLocalPieceId!))
            .Concat(matches.Select(x => (x.SourceDeviceKey, x.SourceLocalPieceId)))
            .ToHashSet();

        var unmatched = detections
            .Where(x => !matchedIds.Contains((x.DeviceKey, x.LocalPieceId)))
            .Select(x => new LinePieceUnmatchedDto(x.DeviceKey, x.LocalPieceId, x.EncoderPositionMm, "No calibrated offset match was produced for this detection."))
            .ToArray();

        return new LinePieceMatchResponse(
            EvaluatedAtUtc: DateTime.UtcNow,
            DetectionCount: detections.Length,
            OffsetCount: offsets.Count,
            MatchCount: matches.Count(x => x.Status == "MATCHED"),
            Matches: matches,
            UnmatchedDetections: unmatched);
    }
}

public sealed record LinePieceMatchRequest(IReadOnlyList<LinePieceDetectionDto> Detections);

public sealed record LinePieceDetectionDto(
    string DeviceKey,
    string LocalPieceId,
    decimal? EncoderPositionMm,
    long? ProfileStartIndex,
    long? ProfileEndIndex,
    decimal? SegmentationConfidencePct);

public sealed record LinePieceMatchResponse(
    DateTime EvaluatedAtUtc,
    int DetectionCount,
    int OffsetCount,
    int MatchCount,
    IReadOnlyList<LinePieceMatchDto> Matches,
    IReadOnlyList<LinePieceUnmatchedDto> UnmatchedDetections);

public sealed record LinePieceMatchDto(
    string SourceDeviceKey,
    string SourceLocalPieceId,
    string TargetDeviceKey,
    string? TargetLocalPieceId,
    decimal PredictedTargetEncoderPositionMm,
    decimal? ActualTargetEncoderPositionMm,
    decimal? ErrorMm,
    decimal ToleranceMm,
    string Status,
    string Evidence);

public sealed record LinePieceUnmatchedDto(string DeviceKey, string LocalPieceId, decimal? EncoderPositionMm, string Reason);
