namespace Bakery.Api.Services;

public static class TimeHelpers
{
    public static DateTime FloorToBucket(DateTime utc, int minutes)
    {
        if (minutes <= 0) throw new ArgumentOutOfRangeException(nameof(minutes), "Bucket size must be positive.");
        var normalized = utc.Kind == DateTimeKind.Utc ? utc : DateTime.SpecifyKind(utc, DateTimeKind.Utc);
        var m = (normalized.Minute / minutes) * minutes;
        return new DateTime(normalized.Year, normalized.Month, normalized.Day, normalized.Hour, m, 0, DateTimeKind.Utc);
    }

    public static DateTime FloorToRunBucket(DateTime runStartUtc, DateTime tsUtc, int minutes)
    {
        if (minutes <= 0) throw new ArgumentOutOfRangeException(nameof(minutes), "Bucket size must be positive.");

        // Buckets aligned to run start (StartRun+0..N*minutes).
        var deltaMin = (tsUtc - runStartUtc).TotalMinutes;
        if (deltaMin < 0) deltaMin = 0;
        var idx = (int)Math.Floor(deltaMin / minutes);
        return runStartUtc.AddMinutes(idx * minutes);
    }
}
