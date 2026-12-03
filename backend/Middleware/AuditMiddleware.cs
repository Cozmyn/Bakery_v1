using System.Diagnostics;
using Bakery.Api.Models;
using Bakery.Api.Services;

namespace Bakery.Api.Middleware;

/// <summary>
/// Request-level audit logging.
/// - Logs all mutating requests (non-GET/HEAD).
/// - Captures a safe body preview before the endpoint consumes the request body.
/// - Does NOT store sensitive secrets (passwords, MFA codes, tokens).
/// </summary>
public class AuditMiddleware
{
    private readonly RequestDelegate _next;

    public AuditMiddleware(RequestDelegate next) => _next = next;

    public async Task Invoke(HttpContext ctx, AuditService audit)
    {
        var req = ctx.Request;
        var method = req.Method.ToUpperInvariant();
        var path = req.Path.Value ?? "/";
        var shouldLog = method != "GET" && method != "HEAD" && method != "OPTIONS";
        var isLogin = path.StartsWith("/auth/login", StringComparison.OrdinalIgnoreCase);
        var isPromptResolve = path.Contains("/prompts/", StringComparison.OrdinalIgnoreCase) && path.EndsWith("/resolve", StringComparison.OrdinalIgnoreCase);
        var shouldAudit = shouldLog || isLogin || isPromptResolve;

        string? bodyPreview = null;
        if (shouldAudit)
        {
            if (IsSensitiveAuthPath(path))
            {
                bodyPreview = "{\"note\":\"sensitive auth body redacted\"}";
            }
            else
            {
                bodyPreview = await AuditService.ReadBodyPreviewAsync(req, maxChars: 20_000, ctx.RequestAborted);
            }
        }

        var sw = Stopwatch.StartNew();
        await _next(ctx);
        sw.Stop();

        if (!shouldAudit) return;

        var (email, role) = AuditService.ReadUser(ctx.User);
        var (entityType, entityId) = AuditService.GuessEntity(path);

        var detail = AuditService.SafeJson(new
        {
            query = req.QueryString.HasValue ? req.QueryString.Value : null,
            body = RedactBodyPreview(bodyPreview),
            durationMs = (int)sw.ElapsedMilliseconds
        });

        var entry = new AuditLog
        {
            TsUtc = DateTime.UtcNow,
            Method = method,
            Path = path,
            Action = $"{method} {path}",
            UserEmail = email,
            UserRole = role,
            EntityType = entityType,
            EntityId = entityId,
            IpAddress = ctx.Connection.RemoteIpAddress?.ToString(),
            StatusCode = ctx.Response.StatusCode,
            DetailJson = detail
        };

        await audit.WriteAsync(entry, ctx.RequestAborted);
    }

    private static bool IsSensitiveAuthPath(string path)
    {
        return path.StartsWith("/auth/login", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("/auth/refresh", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("/auth/password-reset", StringComparison.OrdinalIgnoreCase)
            || path.Contains("/mfa", StringComparison.OrdinalIgnoreCase);
    }

    private static string? RedactBodyPreview(string? body)
    {
        if (string.IsNullOrWhiteSpace(body)) return body;
        var lowered = body.ToLowerInvariant();
        if (lowered.Contains("password") || lowered.Contains("token") || lowered.Contains("mfacode") || lowered.Contains("totp"))
            return "{\"note\":\"sensitive fields redacted\"}";
        return body;
    }
}
