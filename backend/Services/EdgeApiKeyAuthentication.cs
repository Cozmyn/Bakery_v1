using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Bakery.Api.Services;

public static class EdgeApiKeyAuthenticationDefaults
{
    public const string Scheme = "EdgeApiKey";
}

public sealed class EdgeApiKeyAuthenticationOptions : AuthenticationSchemeOptions
{
    public string HeaderName { get; set; } = "X-Edge-Ingest-Key";

    public string ApiKey { get; set; } = string.Empty;
}

/// <summary>
/// Dedicated machine-to-machine authentication for Bakery.Acquisition.Edge ingest.
/// Edge ingest must not borrow human Admin credentials. This handler authenticates a
/// scoped Edge identity from a pre-shared key or mTLS-terminating gateway secret.
/// </summary>
public sealed class EdgeApiKeyAuthenticationHandler : AuthenticationHandler<EdgeApiKeyAuthenticationOptions>
{
    public EdgeApiKeyAuthenticationHandler(
        IOptionsMonitor<EdgeApiKeyAuthenticationOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : base(options, logger, encoder)
    {
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var headerName = string.IsNullOrWhiteSpace(Options.HeaderName) ? "X-Edge-Ingest-Key" : Options.HeaderName;
        var configuredKey = Options.ApiKey;
        if (string.IsNullOrWhiteSpace(configuredKey))
        {
            return Task.FromResult(AuthenticateResult.Fail("Edge ingest API key is not configured."));
        }

        if (!Request.Headers.TryGetValue(headerName, out var values))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var providedKey = values.FirstOrDefault();
        if (string.IsNullOrWhiteSpace(providedKey) || !FixedTimeEquals(providedKey.Trim(), configuredKey.Trim()))
        {
            return Task.FromResult(AuthenticateResult.Fail("Invalid Edge ingest API key."));
        }

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, "edge-ingest"),
            new Claim(ClaimTypes.Name, "Bakery.Acquisition.Edge"),
            new Claim("scope", "edge.ingest"),
            new Claim("client_type", "machine")
        };
        var identity = new ClaimsIdentity(claims, EdgeApiKeyAuthenticationDefaults.Scheme);
        var principal = new ClaimsPrincipal(identity);
        var ticket = new AuthenticationTicket(principal, EdgeApiKeyAuthenticationDefaults.Scheme);
        return Task.FromResult(AuthenticateResult.Success(ticket));
    }

    private static bool FixedTimeEquals(string provided, string expected)
    {
        var providedBytes = Encoding.UTF8.GetBytes(provided);
        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        return providedBytes.Length == expectedBytes.Length &&
               CryptographicOperations.FixedTimeEquals(providedBytes, expectedBytes);
    }
}
