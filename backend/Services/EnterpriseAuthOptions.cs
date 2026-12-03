namespace Bakery.Api.Services;

public static class EnterpriseAuthConstants
{
    public const string ExternalCookieScheme = "EnterpriseExternalCookie";
    public const string OidcScheme = "EnterpriseOidc";
}

public class EnterpriseAuthOptions
{
    public bool OidcEnabled { get; set; } = false;
    public string Authority { get; set; } = string.Empty;
    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;
    public string CallbackPath { get; set; } = "/auth/oidc/callback";
    public string Scopes { get; set; } = "openid profile email";
    public bool AutoProvisionUsers { get; set; } = false;
    public string DefaultRole { get; set; } = "Operator";
    public string AdminEmails { get; set; } = string.Empty;
    public string PostLoginRedirectUrl { get; set; } = "/";
    public bool RequireHttpsMetadata { get; set; } = true;

    public HashSet<string> AdminEmailSet() => AdminEmails
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(x => x.ToLowerInvariant())
        .ToHashSet(StringComparer.OrdinalIgnoreCase);
}
