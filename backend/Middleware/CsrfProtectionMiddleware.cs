using System.Security.Cryptography;
using System.Text;
using Bakery.Api.Services;
using Microsoft.Extensions.Options;

namespace Bakery.Api.Middleware;

public class CsrfProtectionMiddleware
{
    private static readonly HashSet<string> SafeMethods = new(StringComparer.OrdinalIgnoreCase)
    {
        "GET", "HEAD", "OPTIONS", "TRACE"
    };

    private readonly RequestDelegate _next;
    private readonly CsrfOptions _options;

    public CsrfProtectionMiddleware(RequestDelegate next, IOptions<CsrfOptions> options)
    {
        _next = next;
        _options = options.Value;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (!_options.Enabled || SafeMethods.Contains(context.Request.Method) || IsExempt(context.Request.Path) || IsMachineIngest(context))
        {
            await _next(context);
            return;
        }

        var cookieName = string.IsNullOrWhiteSpace(_options.CookieName) ? "bakery_csrf" : _options.CookieName;
        var headerName = string.IsNullOrWhiteSpace(_options.HeaderName) ? "X-CSRF-Token" : _options.HeaderName;

        var cookie = context.Request.Cookies.TryGetValue(cookieName, out var cookieValue) ? cookieValue : string.Empty;
        var header = context.Request.Headers.TryGetValue(headerName, out var headerValue) ? headerValue.ToString() : string.Empty;

        if (string.IsNullOrWhiteSpace(cookie) || string.IsNullOrWhiteSpace(header) || !FixedEquals(cookie, header))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            context.Response.ContentType = "application/problem+json";
            await context.Response.WriteAsJsonAsync(new
            {
                type = "https://bakery-ai-advisor.local/problems/csrf-token-invalid",
                title = "Invalid CSRF token",
                status = StatusCodes.Status400BadRequest,
                detail = "Unsafe browser requests must include a valid CSRF token header matching the CSRF cookie.",
                traceId = context.TraceIdentifier
            });
            return;
        }

        await _next(context);
    }

    // Only the exact machine endpoint is exempt; its dedicated EdgeIngest authorization policy remains mandatory.
    private static bool IsMachineIngest(HttpContext context)
    {
        return HttpMethods.IsPost(context.Request.Method) &&
               string.Equals(context.Request.Path.Value?.TrimEnd('/'), "/acquisition/ingest/batch", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsExempt(PathString path)
    {
        return path.StartsWithSegments("/auth/csrf")
            || path.StartsWithSegments("/auth/oidc")
            || path.StartsWithSegments("/health")
            || path.StartsWithSegments("/metrics");
    }

    private static bool FixedEquals(string a, string b)
    {
        var aBytes = Encoding.UTF8.GetBytes(a);
        var bBytes = Encoding.UTF8.GetBytes(b);
        return aBytes.Length == bBytes.Length && CryptographicOperations.FixedTimeEquals(aBytes, bBytes);
    }
}
