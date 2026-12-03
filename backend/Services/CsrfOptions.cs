namespace Bakery.Api.Services;

public class CsrfOptions
{
    public bool Enabled { get; set; } = true;
    public string CookieName { get; set; } = "bakery_csrf";
    public string HeaderName { get; set; } = "X-CSRF-Token";
    public bool RequireSecureCookie { get; set; } = true;
}
