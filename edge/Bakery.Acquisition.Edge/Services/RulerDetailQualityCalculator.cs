namespace Bakery.Acquisition.Edge.Services;

public static class RulerDetailQualityCalculator
{
    public static decimal? ComputeDetailQualityMm(decimal minYmm, decimal maxYmm, int readProfileCount)
    {
        if (readProfileCount < 2) return null;
        var measuredLengthMm = Math.Max(0m, maxYmm - minYmm);
        return Math.Round(measuredLengthMm / Math.Max(readProfileCount - 1, 1), 3, MidpointRounding.AwayFromZero);
    }

    public static decimal ComputeDetailQualityScorePct(decimal? detailQualityMm, decimal requestedDetailMm)
    {
        if (!detailQualityMm.HasValue || detailQualityMm.Value <= 0 || requestedDetailMm <= 0) return 0m;
        if (detailQualityMm.Value <= requestedDetailMm) return 100m;
        return Math.Round(Math.Clamp(requestedDetailMm / detailQualityMm.Value * 100m, 0m, 100m), 2, MidpointRounding.AwayFromZero);
    }

    public static string GradeFromScore(decimal scorePct)
    {
        if (scorePct >= 98m) return "A";
        if (scorePct >= 95m) return "B";
        if (scorePct >= 90m) return "C";
        return "FAIL";
    }
}
