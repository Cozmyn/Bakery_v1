using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace Bakery.Api.Services;

public static class ProductionConfigurationValidator
{
    private static readonly Regex PasswordRegex = new("(?:^|;)\\s*Password\\s*=\\s*([^;]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static void Validate(IConfiguration configuration, IHostEnvironment environment)
    {
        if (!environment.IsProduction())
        {
            return;
        }

        var errors = new List<string>();

        ValidatePublicBaseUrl(configuration, errors);
        ValidateAllowedHosts(configuration, errors);
        ValidateAllowedOrigins(configuration, errors);
        ValidateDatabase(configuration, errors);
        ValidateRedis(configuration, errors);
        ValidateJwt(configuration, errors);
        ValidateCookieSecurity(configuration, errors);
        ValidatePasswordReset(configuration, errors);
        ValidateEnterpriseAuth(configuration, errors);
        ValidateDatabaseMigrations(configuration, errors);
        ValidateDemoSeed(configuration, errors);
        ValidateObservability(configuration, errors);
        ValidateIndustrialAcquisition(configuration, errors);
        ValidateEdgeIngest(configuration, errors);
        ValidateBackgroundWorkers(configuration, errors);

        if (errors.Count > 0)
        {
            throw new InvalidOperationException(
                "Unsafe production configuration. Fix the following before starting the API:\n - " +
                string.Join("\n - ", errors));
        }
    }

    private static void ValidatePublicBaseUrl(IConfiguration configuration, List<string> errors)
    {
        var publicBaseUrl = FirstNonEmpty(
            configuration["App:PublicBaseUrl"],
            configuration["PUBLIC_BASE_URL"]);

        if (string.IsNullOrWhiteSpace(publicBaseUrl))
        {
            errors.Add("App__PublicBaseUrl or PUBLIC_BASE_URL must be configured in Production.");
            return;
        }

        if (!Uri.TryCreate(publicBaseUrl, UriKind.Absolute, out var uri) ||
            !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            errors.Add("App__PublicBaseUrl must be an absolute HTTPS URL in Production.");
            return;
        }

        if (IsLocalHost(uri.Host))
        {
            errors.Add("App__PublicBaseUrl must not use localhost, 127.0.0.1, or 0.0.0.0 in Production.");
        }
    }

    private static void ValidateAllowedHosts(IConfiguration configuration, List<string> errors)
    {
        var allowedHosts = configuration["AllowedHosts"];
        var values = SplitList(allowedHosts, ';', ',');

        if (values.Count == 0)
        {
            errors.Add("AllowedHosts must list the production hostname(s).");
            return;
        }

        foreach (var host in values)
        {
            if (host == "*" || host.Contains('*'))
            {
                errors.Add("AllowedHosts must not contain '*' in Production.");
            }
            else if (IsLocalHost(host))
            {
                errors.Add("AllowedHosts must not contain localhost, 127.0.0.1, or 0.0.0.0 in Production.");
            }
        }
    }

    private static void ValidateAllowedOrigins(IConfiguration configuration, List<string> errors)
    {
        var allowedOrigins = SplitList(configuration["ALLOWED_ORIGINS"], ',');
        if (allowedOrigins.Count == 0)
        {
            errors.Add("ALLOWED_ORIGINS must contain at least one HTTPS browser origin in Production.");
            return;
        }

        foreach (var origin in allowedOrigins)
        {
            if (origin == "*" || origin.Contains('*'))
            {
                errors.Add("ALLOWED_ORIGINS must not contain '*' in Production.");
                continue;
            }

            if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri) ||
                !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            {
                errors.Add($"ALLOWED_ORIGINS entry '{origin}' must be an absolute HTTPS origin in Production.");
                continue;
            }

            if (IsLocalHost(uri.Host))
            {
                errors.Add($"ALLOWED_ORIGINS entry '{origin}' must not use localhost, 127.0.0.1, or 0.0.0.0 in Production.");
            }
        }
    }

    private static void ValidateDatabase(IConfiguration configuration, List<string> errors)
    {
        var db = configuration.GetConnectionString("Db");
        if (string.IsNullOrWhiteSpace(db))
        {
            errors.Add("ConnectionStrings__Db must be configured in Production.");
            return;
        }

        var password = ExtractPassword(db);
        if (string.IsNullOrWhiteSpace(password))
        {
            errors.Add("ConnectionStrings__Db must include a PostgreSQL password in Production.");
        }
        else if (IsUnsafeSecret(password))
        {
            errors.Add("ConnectionStrings__Db uses a default or placeholder PostgreSQL password.");
        }
    }

    private static void ValidateRedis(IConfiguration configuration, List<string> errors)
    {
        var redis = configuration["Redis:ConnectionString"];
        if (string.IsNullOrWhiteSpace(redis))
        {
            errors.Add("Redis__ConnectionString must be configured in Production.");
            return;
        }

        var hasPassword = redis.Contains("password=", StringComparison.OrdinalIgnoreCase) ||
                          redis.Contains(",pass=", StringComparison.OrdinalIgnoreCase) ||
                          redis.Contains(";password=", StringComparison.OrdinalIgnoreCase);
        if (!hasPassword)
        {
            errors.Add("Redis__ConnectionString must include password= in Production.");
        }

        if (ContainsAny(redis, "changeme", "change_me", "replace_with", "replace-with", "default", "password=redis", "password=password", "changeme-redis-password"))
        {
            errors.Add("Redis__ConnectionString uses a default or placeholder Redis password.");
        }
    }

    private static void ValidateJwt(IConfiguration configuration, List<string> errors)
    {
        var issuer = configuration["Jwt:Issuer"];
        var audience = configuration["Jwt:Audience"];
        var secret = configuration["Jwt:Secret"];

        if (string.IsNullOrWhiteSpace(issuer) || IsDefaultJwtName(issuer))
        {
            errors.Add("Jwt__Issuer must be explicitly configured for the production tenant/domain.");
        }

        if (string.IsNullOrWhiteSpace(audience) || IsDefaultJwtName(audience))
        {
            errors.Add("Jwt__Audience must be explicitly configured for the production tenant/domain.");
        }

        if (string.IsNullOrWhiteSpace(secret) || secret.Length < 32 || IsUnsafeSecret(secret))
        {
            errors.Add("Jwt__Secret must be a non-default secret with at least 32 characters in Production.");
        }
    }

    private static void ValidateCookieSecurity(IConfiguration configuration, List<string> errors)
    {
        if (!configuration.GetValue<bool>("Jwt:RequireSecureRefreshCookie"))
        {
            errors.Add("Jwt__RequireSecureRefreshCookie must be true in Production.");
        }

        var csrfEnabled = configuration.GetValue<bool>("Csrf:Enabled");
        if (csrfEnabled && !configuration.GetValue<bool>("Csrf:RequireSecureCookie"))
        {
            errors.Add("Csrf__RequireSecureCookie must be true when CSRF protection is enabled in Production.");
        }
    }

    private static void ValidatePasswordReset(IConfiguration configuration, List<string> errors)
    {
        if (configuration.GetValue<bool>("PasswordReset:ExposeTokenInDevelopmentResponse"))
        {
            errors.Add("PasswordReset__ExposeTokenInDevelopmentResponse must be false in Production.");
        }
    }

    private static void ValidateEnterpriseAuth(IConfiguration configuration, List<string> errors)
    {
        var oidcEnabled = configuration.GetValue<bool>("EnterpriseAuth:OidcEnabled");
        if (!oidcEnabled)
        {
            return;
        }

        if (!configuration.GetValue<bool>("EnterpriseAuth:RequireHttpsMetadata"))
        {
            errors.Add("EnterpriseAuth__RequireHttpsMetadata must be true in Production when OIDC is enabled.");
        }

        var authority = configuration["EnterpriseAuth:Authority"];
        if (!Uri.TryCreate(authority, UriKind.Absolute, out var authorityUri) ||
            !string.Equals(authorityUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            errors.Add("EnterpriseAuth__Authority must be an absolute HTTPS URL when OIDC is enabled in Production.");
        }

        if (string.IsNullOrWhiteSpace(configuration["EnterpriseAuth:ClientId"]))
        {
            errors.Add("EnterpriseAuth__ClientId must be configured when OIDC is enabled in Production.");
        }

        if (string.IsNullOrWhiteSpace(configuration["EnterpriseAuth:ClientSecret"]) || IsUnsafeSecret(configuration["EnterpriseAuth:ClientSecret"]))
        {
            errors.Add("EnterpriseAuth__ClientSecret must be a real non-placeholder secret when OIDC is enabled in Production.");
        }
    }


    private static void ValidateDatabaseMigrations(IConfiguration configuration, List<string> errors)
    {
        var mode = configuration["DatabaseMigrations:Mode"] ?? "Startup";
        var applyAndExit = string.Equals(mode, "ApplyAndExit", StringComparison.OrdinalIgnoreCase) ||
                           string.Equals(mode, "MigrateOnly", StringComparison.OrdinalIgnoreCase);

        if (applyAndExit)
        {
            return;
        }

        if (configuration.GetValue<bool>("DatabaseMigrations:RunOnStartup"))
        {
            errors.Add("DatabaseMigrations__RunOnStartup must be false for production API replicas. Run the dedicated migrator first.");
        }
    }

    private static void ValidateDemoSeed(IConfiguration configuration, List<string> errors)
    {
        if (configuration.GetValue<bool>("Seed:EnableDemoSeed"))
        {
            errors.Add("Seed__EnableDemoSeed must be false in Production.");
        }
    }


    private static void ValidateObservability(IConfiguration configuration, List<string> errors)
    {
        if (configuration.GetValue<bool?>("Observability:MetricsEnabled") == false)
        {
            errors.Add("Observability__MetricsEnabled should remain true in Production so Prometheus/SRE probes can inspect the API.");
        }

        var livePath = configuration["Observability:HealthLivePath"] ?? "/health/live";
        var readyPath = configuration["Observability:HealthReadyPath"] ?? "/health/ready";
        var metricsPath = configuration["Observability:PrometheusPath"] ?? "/metrics";
        foreach (var path in new[] { livePath, readyPath, metricsPath })
        {
            if (string.IsNullOrWhiteSpace(path) || !path.StartsWith('/'))
            {
                errors.Add($"Observability path '{path}' must be an absolute application path starting with '/'.");
            }
        }

        if (configuration.GetValue<int?>("Observability:WorkerStaleSeconds") is { } staleSeconds && staleSeconds < 30)
        {
            errors.Add("Observability__WorkerStaleSeconds must be at least 30 seconds in Production.");
        }
    }


    private static void ValidateIndustrialAcquisition(IConfiguration configuration, List<string> errors)
    {
        var productionMode = configuration.GetValue<bool>("IndustrialAcquisition:ProductionMode");
        if (!productionMode)
        {
            return;
        }

        if (configuration.GetValue<bool>("IndustrialAcquisition:AllowSimulatorInProduction"))
        {
            errors.Add("IndustrialAcquisition__AllowSimulatorInProduction must remain false in ProductionMode.");
        }

        var activeSourceId = configuration["Acquisition:ActiveSourceId"];
        if (string.IsNullOrWhiteSpace(activeSourceId) || string.Equals(activeSourceId, SimulatorAcquisitionSource.SourceId, StringComparison.OrdinalIgnoreCase))
        {
            errors.Add("Acquisition__ActiveSourceId must reference a validated real Edge source when IndustrialAcquisition__ProductionMode=true.");
        }

        var edgeEndpoint = configuration["IndustrialAcquisition:EdgeEndpoint"];
        if (!Uri.TryCreate(edgeEndpoint, UriKind.Absolute, out var endpointUri) ||
            !string.Equals(endpointUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            errors.Add("IndustrialAcquisition__EdgeEndpoint must be an absolute HTTPS/mTLS endpoint in ProductionMode.");
        }
    }


    private static void ValidateEdgeIngest(IConfiguration configuration, List<string> errors)
    {
        var headerName = configuration["EdgeIngest:HeaderName"] ?? "X-Edge-Ingest-Key";
        if (string.IsNullOrWhiteSpace(headerName))
        {
            errors.Add("EdgeIngest__HeaderName must be configured in Production.");
        }

        var apiKey = configuration["EdgeIngest:ApiKey"];
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            errors.Add("EdgeIngest__ApiKey must be configured in Production.");
            return;
        }

        if (Encoding.UTF8.GetByteCount(apiKey) < 32 || IsUnsafeSecret(apiKey))
        {
            errors.Add("EdgeIngest__ApiKey must be a non-placeholder production secret of at least 32 bytes.");
        }
    }


    private static void ValidateBackgroundWorkers(IConfiguration configuration, List<string> errors)
    {
        var migrationMode = configuration["DatabaseMigrations:Mode"] ?? "Startup";
        var applyAndExit = string.Equals(migrationMode, "ApplyAndExit", StringComparison.OrdinalIgnoreCase) ||
                           string.Equals(migrationMode, "MigrateOnly", StringComparison.OrdinalIgnoreCase);
        if (applyAndExit)
        {
            return;
        }

        var mode = configuration["BackgroundWorkers:Mode"] ?? "ApiAndWorkers";
        var validModes = new[] { "ApiOnly", "WorkerOnly" };
        if (!validModes.Any(x => string.Equals(x, mode, StringComparison.OrdinalIgnoreCase)))
        {
            errors.Add("BackgroundWorkers__Mode must be ApiOnly for production API replicas or WorkerOnly for the dedicated worker. ApiAndWorkers is development-only.");
        }

        if (string.Equals(mode, "WorkerOnly", StringComparison.OrdinalIgnoreCase) &&
            !configuration.GetValue<bool>("BackgroundWorkers:DistributedLeasesEnabled"))
        {
            errors.Add("BackgroundWorkers__DistributedLeasesEnabled should remain true in Production worker mode to prevent duplicate job execution.");
        }
    }

    private static string? ExtractPassword(string connectionString)
    {
        var match = PasswordRegex.Match(connectionString);
        return match.Success ? match.Groups[1].Value.Trim() : null;
    }

    private static string? FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));

    private static List<string> SplitList(string? value, params char[] separators) =>
        string.IsNullOrWhiteSpace(value)
            ? new List<string>()
            : value.Split(separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(v => !string.IsNullOrWhiteSpace(v))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

    private static bool IsLocalHost(string value)
    {
        var normalized = value.Trim().TrimEnd('.').ToLowerInvariant();
        return normalized is "localhost" or "127.0.0.1" or "0.0.0.0" or "::1";
    }

    private static bool IsDefaultJwtName(string value)
    {
        var normalized = value.Trim().ToLowerInvariant();
        return normalized is "bakery.app" or "localhost" or "local" or "example.com";
    }

    private static bool IsUnsafeSecret(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        var normalized = value.Trim().ToLowerInvariant();
        return normalized is "app" or "admin" or "password" or "postgres" or "redis" or "secret" or "default" or "changeme" or "change_me" ||
               normalized.Contains("change_me") ||
               normalized.Contains("changeme") ||
               normalized.Contains("placeholder") ||
               normalized.Contains("replace_with") ||
               normalized.Contains("replace-with") ||
               normalized.Contains("replace ") ||
               normalized.Contains("default") ||
               normalized.Contains("secret_32chars_min");
    }

    private static bool ContainsAny(string value, params string[] needles) =>
        needles.Any(needle => value.Contains(needle, StringComparison.OrdinalIgnoreCase));
}
