namespace Bakery.Api.Middleware;

/// <summary>
/// Supports versioned API URLs without breaking existing clients. Requests to /v1/{existing-route}
/// are internally rewritten to /{existing-route}; legacy unversioned routes remain available during migration.
/// </summary>
public sealed class ApiVersionPrefixMiddleware
{
    private readonly RequestDelegate _next;
    public const string HeaderName = "X-Api-Version";

    public ApiVersionPrefixMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (context.Request.Path.StartsWithSegments("/v1", out var remaining))
        {
            context.Request.Path = remaining.HasValue ? remaining : "/";
            context.Response.Headers[HeaderName] = "v1";
        }

        await _next(context);
    }
}
