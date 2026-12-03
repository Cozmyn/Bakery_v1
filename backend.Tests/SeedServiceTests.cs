using Bakery.Api.Data;
using Bakery.Api.Models;
using Bakery.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Bakery.Api.Tests;

public class SeedServiceTests
{
    private static AppDbContext NewDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"seed-{Guid.NewGuid():N}")
            .Options;
        return new AppDbContext(options);
    }

    private static IConfiguration Config(params (string Key, string Value)[] values)
    {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(x => new KeyValuePair<string, string?>(x.Key, x.Value)))
            .Build();
    }

    [Fact]
    public async Task DevelopmentSeed_DoesNotResetPasswordsOrDeleteCustomUsers()
    {
        await using var db = NewDb();

        db.Users.AddRange(
            new User
            {
                Email = SeedService.SeedAdminEmail,
                PasswordHash = "custom-existing-admin-hash",
                Role = UserRole.Operator,
                IsActive = false,
                CreatedBy = "test",
                Source = "test"
            },
            new User
            {
                Email = "named.admin@example.com",
                PasswordHash = "custom-user-hash",
                Role = UserRole.Admin,
                IsActive = true,
                CreatedBy = "test",
                Source = "test"
            });
        await db.SaveChangesAsync();

        await SeedService.EnsureSeedAsync(db, Config(), new TestHostEnvironment("Development"), NullLogger.Instance);

        var admin = await db.Users.SingleAsync(x => x.Email == SeedService.SeedAdminEmail);
        Assert.Equal("custom-existing-admin-hash", admin.PasswordHash);
        Assert.Equal(UserRole.Operator, admin.Role);
        Assert.False(admin.IsActive);
        Assert.True(await db.Users.AnyAsync(x => x.Email == "named.admin@example.com"));
    }

    [Fact]
    public async Task ProductionSeed_BlocksDemoAccounts()
    {
        await using var db = NewDb();
        db.Users.Add(new User
        {
            Email = SeedService.SeedAdminEmail,
            PasswordHash = "hash",
            Role = UserRole.Admin,
            IsActive = true,
            CreatedBy = "seed",
            Source = "seed"
        });
        await db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            SeedService.EnsureSeedAsync(db, Config(), new TestHostEnvironment("Production"), NullLogger.Instance));

        Assert.Contains("demo seed account", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ProductionSeed_CreatesOneTimeBootstrapAdminWhenUsersAreEmpty()
    {
        await using var db = NewDb();

        await SeedService.EnsureSeedAsync(
            db,
            Config(
                ("Seed:BootstrapAdminEmail", "real.admin@example.com"),
                ("Seed:BootstrapAdminPassword", "A-Strong-Temporary-Password-2026")),
            new TestHostEnvironment("Production"),
            NullLogger.Instance);

        var user = await db.Users.SingleAsync();
        Assert.Equal("real.admin@example.com", user.Email);
        Assert.Equal(UserRole.Admin, user.Role);
        Assert.Equal("production-bootstrap", user.Source);
        Assert.NotEqual("A-Strong-Temporary-Password-2026", user.PasswordHash);
    }

    [Fact]
    public async Task ProductionSeed_BlocksEnabledDemoSeedFlag()
    {
        await using var db = NewDb();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            SeedService.EnsureSeedAsync(
                db,
                Config(("Seed:EnableDemoSeed", "true")),
                new TestHostEnvironment("Production"),
                NullLogger.Instance));

        Assert.Contains("EnableDemoSeed", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class TestHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "Bakery.Api.Tests";
        public string ContentRootPath { get; set; } = Directory.GetCurrentDirectory();
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
