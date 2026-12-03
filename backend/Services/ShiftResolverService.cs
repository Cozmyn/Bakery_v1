using Bakery.Api.Data;
using Bakery.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Api.Services;

public sealed record ResolvedShift(string ShiftCode, string ShiftName, DateTime ShiftStartUtc, DateTime ShiftEndUtc, bool FromConfiguredCalendar);

public sealed class ShiftResolverService
{
    private readonly AppDbContext _db;
    private readonly ILogger<ShiftResolverService> _logger;

    public ShiftResolverService(AppDbContext db, ILogger<ShiftResolverService> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task<ResolvedShift> ResolveCurrentShiftAsync(DateTime nowUtc, CancellationToken ct = default)
    {
        var shifts = await _db.ShiftCalendars.AsNoTracking()
            .Where(x => x.IsActive)
            .OrderBy(x => x.SortOrder)
            .ThenBy(x => x.StartHour)
            .ThenBy(x => x.StartMinute)
            .ToListAsync(ct);

        foreach (var shift in shifts)
        {
            foreach (var dayOffset in new[] { -1, 0, 1 })
            {
                var start = nowUtc.Date.AddDays(dayOffset).AddHours(shift.StartHour).AddMinutes(shift.StartMinute);
                var end = start.AddMinutes(shift.DurationMinutes);
                if (nowUtc >= start && nowUtc < end)
                {
                    return new ResolvedShift(shift.ShiftCode, shift.ShiftName, start, end, true);
                }
            }
        }

        _logger.LogWarning("No active ShiftCalendars row matched {NowUtc}; falling back to default 06/14/22 shift rotation.", nowUtc);
        var fallbackStart = nowUtc.Date.AddHours(nowUtc.Hour < 6 ? -2 : nowUtc.Hour < 14 ? 6 : nowUtc.Hour < 22 ? 14 : 22);
        if (nowUtc.Hour < 6) fallbackStart = nowUtc.Date.AddDays(-1).AddHours(22);
        return new ResolvedShift("FALLBACK", "Fallback shift", fallbackStart, fallbackStart.AddHours(8), false);
    }
}
