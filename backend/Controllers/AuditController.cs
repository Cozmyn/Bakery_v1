using Bakery.Api.Data;
using Bakery.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Api.Controllers;

[ApiController]
[Route("audit")]
[Authorize(Policy = "AdminOnly")]
public class AuditController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly AuditService _audit;
    public AuditController(AppDbContext db, AuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery] int days = 7,
        [FromQuery] int limit = 200,
        [FromQuery] DateTime? beforeUtc = null,
        [FromQuery] string? userEmail = null,
        [FromQuery] string? entityType = null)
    {
        days = Math.Clamp(days, 1, 3650);
        limit = Math.Clamp(limit, 10, 500);

        var since = DateTime.UtcNow.AddDays(-days);

        var q = _db.AuditLogs.AsNoTracking()
            .Where(x => x.TsUtc >= since);

        if (beforeUtc.HasValue)
        {
            var cursor = DateTime.SpecifyKind(beforeUtc.Value, DateTimeKind.Utc);
            q = q.Where(x => x.TsUtc < cursor);
        }

        if (!string.IsNullOrWhiteSpace(userEmail))
        {
            var ue = userEmail.Trim().ToLowerInvariant();
            q = q.Where(x => x.UserEmail != null && x.UserEmail.ToLower().Contains(ue));
        }

        if (!string.IsNullOrWhiteSpace(entityType))
        {
            var et = entityType.Trim().ToLowerInvariant();
            q = q.Where(x => x.EntityType != null && x.EntityType.ToLower().Contains(et));
        }

        var rows = await q
            .OrderByDescending(x => x.TsUtc)
            .Take(limit + 1)
            .Select(x => new
            {
                x.Id,
                x.TsUtc,
                x.Method,
                x.Path,
                x.Action,
                x.UserEmail,
                x.UserRole,
                x.EntityType,
                x.EntityId,
                x.IpAddress,
                x.StatusCode,
                x.DetailJson,
                x.PreviousRowHash,
                x.RowHash,
                x.IntegrityVersion
            })
            .ToListAsync();

        var hasMore = rows.Count > limit;
        var items = rows.Take(limit).ToList();
        var nextBeforeUtc = hasMore && items.Count > 0 ? items[^1].TsUtc : (DateTime?)null;

        return Ok(new { items, hasMore, nextBeforeUtc });
    }

    [HttpGet("integrity")]
    public async Task<IActionResult> VerifyIntegrity([FromQuery] int maxRows = 5000, CancellationToken ct = default)
    {
        var result = await _audit.VerifyIntegrityAsync(maxRows, ct);
        return Ok(new
        {
            result.Valid,
            result.CheckedRows,
            result.FirstInvalidAuditId,
            result.FirstInvalidReason,
            result.CheckedAtUtc,
            note = result.Valid
                ? "Audit hash chain verified for the requested row window."
                : "Audit hash chain mismatch detected. Treat this as a compliance incident and compare with append-only exported logs."
        });
    }

}
