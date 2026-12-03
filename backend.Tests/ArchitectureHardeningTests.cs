using Bakery.Api.Models;
using Bakery.Api.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Bakery.Api.Tests;

public class ArchitectureHardeningTests
{
    [Theory]
    [InlineData("ApiAndWorkers", true, true)]
    [InlineData("ApiOnly", true, false)]
    [InlineData("WorkerOnly", false, true)]
    public void WorkerRuntimeOptions_ExposeExpectedModes(string mode, bool apiEnabled, bool workersEnabled)
    {
        var options = new WorkerRuntimeOptions { Mode = mode };

        Assert.Equal(apiEnabled, options.ApiEnabled);
        Assert.Equal(workersEnabled, options.WorkersEnabled);
    }

    [Fact]
    public async Task ShiftResolver_UsesConfiguredShiftCalendar_InsteadOfHardcodedControllerHours()
    {
        await using var db = TestDbFactory.NewDb("shift-resolver");
        db.ShiftCalendars.Add(new ShiftCalendar
        {
            ShiftCode = "DAY",
            ShiftName = "Day shift",
            StartHour = 7,
            StartMinute = 30,
            DurationMinutes = 480,
            IsActive = true,
            SortOrder = 1
        });
        await db.SaveChangesAsync();

        var resolver = new ShiftResolverService(db, NullLogger<ShiftResolverService>.Instance);
        var result = await resolver.ResolveCurrentShiftAsync(new DateTime(2026, 05, 14, 10, 00, 00, DateTimeKind.Utc));

        Assert.True(result.FromConfiguredCalendar);
        Assert.Equal("DAY", result.ShiftCode);
        Assert.Equal(new DateTime(2026, 05, 14, 7, 30, 0, DateTimeKind.Utc), result.ShiftStartUtc);
    }

    [Fact]
    public async Task LineIdentityService_UsesRunLineIdBeforeConfiguredFallback()
    {
        await using var db = TestDbFactory.NewDb("line-identity");
        var run = new Run
        {
            ProductId = Guid.NewGuid(),
            LineId = "LINE-2",
            Status = RunStatus.Running
        };
        db.Runs.Add(run);
        await db.SaveChangesAsync();

        var service = new LineIdentityService(TestDbFactory.Config(("Advisor:DefaultLineId", "LINE-1")), db);
        var lineId = await service.ResolveForRunAsync(run.Id);

        Assert.Equal("LINE-2", lineId);
    }
}
