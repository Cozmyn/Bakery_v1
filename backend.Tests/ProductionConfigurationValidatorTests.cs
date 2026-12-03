using Bakery.Api.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace Bakery.Api.Tests;

public class ProductionConfigurationValidatorTests
{
    private static IConfiguration Config(params (string Key, string Value)[] values)
    {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(x => new KeyValuePair<string, string?>(x.Key, x.Value)))
            .Build();
    }

    [Fact]
    public void Development_AllowsDefaultLocalConfiguration()
    {
        ProductionConfigurationValidator.Validate(Config(), new TestHostEnvironment("Development"));
    }

    [Fact]
    public void Production_BlocksWildcardAllowedHostsAndHttpOrigin()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ProductionConfigurationValidator.Validate(
                Config(
                    ("App:PublicBaseUrl", "http://localhost:5173"),
                    ("AllowedHosts", "*"),
                    ("ALLOWED_ORIGINS", "http://localhost:5173"),
                    ("ConnectionStrings:Db", "Host=db;Database=bakery;Username=app;Password=app"),
                    ("Redis:ConnectionString", "redis:6379,password=changeme-redis-password,abortConnect=false"),
                    ("Jwt:Issuer", "bakery.app"),
                    ("Jwt:Audience", "bakery.app"),
                    ("Jwt:Secret", "CHANGE_ME_SUPER_SECRET_32CHARS_MIN"),
                    ("Jwt:RequireSecureRefreshCookie", "false"),
                    ("Csrf:Enabled", "true"),
                    ("Csrf:RequireSecureCookie", "false"),
                    ("PasswordReset:ExposeTokenInDevelopmentResponse", "true")),
                new TestHostEnvironment("Production")));

        Assert.Contains("AllowedHosts", ex.Message);
        Assert.Contains("ALLOWED_ORIGINS", ex.Message);
        Assert.Contains("Jwt__Secret", ex.Message);
        Assert.Contains("PasswordReset", ex.Message);
    }


    [Fact]
    public void Production_BlocksStartupMigrationMutation()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ProductionConfigurationValidator.Validate(
                Config(
                    ("App:PublicBaseUrl", "https://bakery.example.com"),
                    ("AllowedHosts", "bakery.example.com"),
                    ("ALLOWED_ORIGINS", "https://bakery.example.com"),
                    ("ConnectionStrings:Db", "Host=db;Database=bakery;Username=app;Password=LongRandomDatabasePassword2026!"),
                    ("Redis:ConnectionString", "redis:6379,password=LongRandomRedisPassword2026!,abortConnect=false"),
                    ("Jwt:Issuer", "https://bakery.example.com"),
                    ("Jwt:Audience", "bakery-ai-advisor-prod"),
                    ("Jwt:Secret", "This-Is-A-Long-Random-Jwt-Secret-For-Production-2026"),
                    ("Jwt:RequireSecureRefreshCookie", "true"),
                    ("Csrf:Enabled", "true"),
                    ("Csrf:RequireSecureCookie", "true"),
                    ("PasswordReset:ExposeTokenInDevelopmentResponse", "false"),
                    ("Seed:EnableDemoSeed", "false"),
                    ("BackgroundWorkers:Mode", "ApiOnly"),
                    ("DatabaseMigrations:RunOnStartup", "true")),
                new TestHostEnvironment("Production")));

        Assert.Contains("DatabaseMigrations__RunOnStartup", ex.Message);
    }


    [Fact]
    public void Production_BlocksDisabledMetrics()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ProductionConfigurationValidator.Validate(
                Config(
                    ("App:PublicBaseUrl", "https://bakery.example.com"),
                    ("AllowedHosts", "bakery.example.com"),
                    ("ALLOWED_ORIGINS", "https://bakery.example.com"),
                    ("ConnectionStrings:Db", "Host=db;Database=bakery;Username=app;Password=LongRandomDatabasePassword2026!"),
                    ("Redis:ConnectionString", "redis:6379,password=LongRandomRedisPassword2026!,abortConnect=false"),
                    ("Jwt:Issuer", "https://bakery.example.com"),
                    ("Jwt:Audience", "bakery-ai-advisor-prod"),
                    ("Jwt:Secret", "This-Is-A-Long-Random-Jwt-Secret-For-Production-2026"),
                    ("Jwt:RequireSecureRefreshCookie", "true"),
                    ("Csrf:Enabled", "true"),
                    ("Csrf:RequireSecureCookie", "true"),
                    ("PasswordReset:ExposeTokenInDevelopmentResponse", "false"),
                    ("Seed:EnableDemoSeed", "false"),
                    ("BackgroundWorkers:Mode", "ApiOnly"),
                    ("Observability:MetricsEnabled", "false")),
                new TestHostEnvironment("Production")));

        Assert.Contains("Observability__MetricsEnabled", ex.Message);
    }

    [Fact]
    public void Production_BlocksSimulatorAsRealIndustrialAcquisitionSource()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ProductionConfigurationValidator.Validate(
                Config(
                    ("App:PublicBaseUrl", "https://bakery.example.com"),
                    ("AllowedHosts", "bakery.example.com"),
                    ("ALLOWED_ORIGINS", "https://bakery.example.com"),
                    ("ConnectionStrings:Db", "Host=db;Database=bakery;Username=app;Password=LongRandomDatabasePassword2026!"),
                    ("Redis:ConnectionString", "redis:6379,password=LongRandomRedisPassword2026!,abortConnect=false"),
                    ("Jwt:Issuer", "https://bakery.example.com"),
                    ("Jwt:Audience", "bakery-ai-advisor-prod"),
                    ("Jwt:Secret", "This-Is-A-Long-Random-Jwt-Secret-For-Production-2026"),
                    ("Jwt:RequireSecureRefreshCookie", "true"),
                    ("Csrf:Enabled", "true"),
                    ("Csrf:RequireSecureCookie", "true"),
                    ("PasswordReset:ExposeTokenInDevelopmentResponse", "false"),
                    ("Seed:EnableDemoSeed", "false"),
                    ("BackgroundWorkers:Mode", "ApiOnly"),
                    ("Acquisition:ActiveSourceId", "simulator"),
                    ("IndustrialAcquisition:ProductionMode", "true"),
                    ("IndustrialAcquisition:EdgeEndpoint", "https://edge-acq.local:7443")),
                new TestHostEnvironment("Production")));

        Assert.Contains("Acquisition__ActiveSourceId", ex.Message);
    }


    [Fact]
    public void Production_AllowsExplicitSecureConfiguration()
    {
        ProductionConfigurationValidator.Validate(
            Config(
                ("App:PublicBaseUrl", "https://bakery.example.com"),
                ("AllowedHosts", "bakery.example.com"),
                ("ALLOWED_ORIGINS", "https://bakery.example.com"),
                ("ConnectionStrings:Db", "Host=db;Database=bakery;Username=app;Password=LongRandomDatabasePassword2026!"),
                ("Redis:ConnectionString", "redis:6379,password=LongRandomRedisPassword2026!,abortConnect=false"),
                ("Jwt:Issuer", "https://bakery.example.com"),
                ("Jwt:Audience", "bakery-ai-advisor-prod"),
                ("Jwt:Secret", "This-Is-A-Long-Random-Jwt-Secret-For-Production-2026"),
                ("Jwt:RequireSecureRefreshCookie", "true"),
                ("Csrf:Enabled", "true"),
                ("Csrf:RequireSecureCookie", "true"),
                ("PasswordReset:ExposeTokenInDevelopmentResponse", "false"),
                ("Seed:EnableDemoSeed", "false"),
                ("BackgroundWorkers:Mode", "ApiOnly"),
                ("EdgeIngest:ApiKey", "ci-only-explicit-industrial-ingest-test-key-2026")),
            new TestHostEnvironment("Production"));
    }

    private sealed class TestHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "Bakery.Api.Tests";
        public string ContentRootPath { get; set; } = Directory.GetCurrentDirectory();
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
