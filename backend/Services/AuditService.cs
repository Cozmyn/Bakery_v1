using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Bakery.Api.Data;
using Bakery.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Api.Services;

public class AuditService
{
    private readonly AppDbContext _db;
    private readonly ILogger<AuditService> _log;

    public AuditService(AppDbContext db, ILogger<AuditService> log)
    {
        _db = db;
        _log = log;
    }

    public sealed record AuditIntegrityResult(
        bool Valid,
        int CheckedRows,
        Guid? FirstInvalidAuditId,
        string? FirstInvalidReason,
        DateTime CheckedAtUtc);

    public async Task WriteAsync(AuditLog entry, CancellationToken ct = default)
    {
        try
        {
            var previousHash = await _db.AuditLogs.AsNoTracking()
                .OrderByDescending(x => x.TsUtc)
                .ThenByDescending(x => x.Id)
                .Select(x => x.RowHash)
                .FirstOrDefaultAsync(ct);

            entry.PreviousRowHash = previousHash;
            entry.IntegrityVersion = "v1";
            entry.RowHash = ComputeRowHash(entry);

            _db.AuditLogs.Add(entry);
            await _db.SaveChangesAsync(ct);
        }
        catch (Exception ex)
        {
            // Never break production flow due to audit write.
            _log.LogWarning(ex, "Audit write failed");
        }
    }

    public async Task<AuditIntegrityResult> VerifyIntegrityAsync(int maxRows = 5000, CancellationToken ct = default)
    {
        maxRows = Math.Clamp(maxRows, 1, 100_000);
        var rows = await _db.AuditLogs.AsNoTracking()
            .OrderBy(x => x.TsUtc)
            .ThenBy(x => x.Id)
            .Take(maxRows)
            .ToListAsync(ct);

        string? previousHash = null;
        var checkedRows = 0;
        foreach (var row in rows)
        {
            if (string.IsNullOrWhiteSpace(row.RowHash))
            {
                // Legacy rows created before Step 10 are unsealed. They are retained but not part of the hash chain.
                previousHash = null;
                continue;
            }

            checkedRows++;
            if (!string.Equals(row.PreviousRowHash, previousHash, StringComparison.OrdinalIgnoreCase))
            {
                return new AuditIntegrityResult(false, checkedRows, row.Id, "previous_hash_mismatch", DateTime.UtcNow);
            }

            var expectedHash = ComputeRowHash(row);
            if (!string.Equals(row.RowHash, expectedHash, StringComparison.OrdinalIgnoreCase))
            {
                return new AuditIntegrityResult(false, checkedRows, row.Id, "row_hash_mismatch", DateTime.UtcNow);
            }

            previousHash = row.RowHash;
        }

        return new AuditIntegrityResult(true, checkedRows, null, null, DateTime.UtcNow);
    }

    public static (string? email, string? role) ReadUser(ClaimsPrincipal user)
    {
        var email = user.Identity?.Name;
        var role = user.FindFirst(ClaimTypes.Role)?.Value;
        return (email, role);
    }

    public static (string? entityType, string? entityId) GuessEntity(string path)
    {
        var segs = path.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segs.Length == 0) return (null, null);

        var entityType = segs[0];
        string? entityId = null;

        if (segs.Length >= 2)
        {
            var s = segs[1];
            if (Guid.TryParse(s, out _)) entityId = s;
            else if (s.Length <= 80) entityId = s;
        }
        return (entityType, entityId);
    }

    public static string SafeJson(object obj)
    {
        return JsonSerializer.Serialize(obj, new JsonSerializerOptions
        {
            WriteIndented = false,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        });
    }

    public static async Task<string?> ReadBodyPreviewAsync(HttpRequest req, int maxChars, CancellationToken ct)
    {
        if (req.ContentLength is null || req.ContentLength == 0) return null;
        if (req.ContentLength > 64_000) return "{\"note\":\"body too large\"}";

        req.EnableBuffering();
        using var reader = new StreamReader(req.Body, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
        var body = await reader.ReadToEndAsync(ct);
        req.Body.Position = 0;

        if (string.IsNullOrWhiteSpace(body)) return null;
        if (body.Length > maxChars) body = body[..maxChars] + "…";
        return body;
    }

    public static string ComputeRowHash(AuditLog row)
    {
        var canonical = string.Join("|", new[]
        {
            row.Id.ToString("D"),
            row.TsUtc.ToUniversalTime().ToString("O"),
            row.Method ?? string.Empty,
            row.Path ?? string.Empty,
            row.Action ?? string.Empty,
            row.UserEmail ?? string.Empty,
            row.UserRole ?? string.Empty,
            row.EntityType ?? string.Empty,
            row.EntityId ?? string.Empty,
            row.IpAddress ?? string.Empty,
            row.StatusCode.ToString(),
            row.DetailJson ?? string.Empty,
            row.PreviousRowHash ?? string.Empty,
            row.IntegrityVersion ?? "v1"
        });
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
    }
}
