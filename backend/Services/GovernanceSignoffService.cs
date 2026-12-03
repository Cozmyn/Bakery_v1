using System.Security.Cryptography;
using System.Text;
using Bakery.Api.Data;
using Bakery.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Api.Services;

public class GovernanceSignoffService
{
    private readonly AppDbContext _db;
    private readonly ILogger<GovernanceSignoffService> _logger;

    public GovernanceSignoffService(AppDbContext db, ILogger<GovernanceSignoffService> logger)
    {
        _db = db;
        _logger = logger;
    }

    public sealed record SignoffSnapshot(
        string ReleaseVersion,
        string Role,
        bool Approved,
        string? ApprovedBy,
        DateTime? ApprovedAtUtc,
        string? Comment,
        string? EvidenceUri,
        bool IsRevoked,
        string? RevokedBy,
        DateTime? RevokedAtUtc,
        string? RevocationComment,
        string? ApprovalHash);

    public async Task<IReadOnlyList<SignoffSnapshot>> GetLatestSignoffsAsync(string releaseVersion, CancellationToken ct)
    {
        var rows = await _db.AIGovernanceSignoffs.AsNoTracking()
            .Where(x => x.ReleaseVersion == releaseVersion)
            .OrderByDescending(x => x.ApprovedAtUtc)
            .ThenByDescending(x => x.Id)
            .ToListAsync(ct);

        return rows
            .GroupBy(x => x.Role, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .OrderBy(x => x.Role)
            .Select(ToSnapshot)
            .ToList();
    }

    public async Task<AIGovernanceSignoff> RecordAsync(string releaseVersion, string role, string approvedBy, string? comment, string? evidenceUri, CancellationToken ct)
    {
        role = NormalizeRole(role);
        if (string.IsNullOrWhiteSpace(role)) throw new ArgumentException("Role is required.", nameof(role));
        if (string.IsNullOrWhiteSpace(approvedBy)) throw new ArgumentException("Approver is required.", nameof(approvedBy));

        var existing = await _db.AIGovernanceSignoffs
            .Where(x => x.ReleaseVersion == releaseVersion && x.Role.ToLower() == role.ToLower() && !x.IsRevoked)
            .ToListAsync(ct);

        foreach (var row in existing)
        {
            row.IsRevoked = true;
            row.RevokedBy = approvedBy;
            row.RevokedAtUtc = DateTime.UtcNow;
            row.RevocationComment = "Superseded by a newer sign-off for the same release and role.";
        }

        var signoff = new AIGovernanceSignoff
        {
            ReleaseVersion = string.IsNullOrWhiteSpace(releaseVersion) ? "current" : releaseVersion.Trim(),
            Role = role,
            ApprovedBy = approvedBy.Trim(),
            ApprovedAtUtc = DateTime.UtcNow,
            Comment = Truncate(comment, 2000),
            EvidenceUri = Truncate(evidenceUri, 500),
            IsRevoked = false
        };
        signoff.ApprovalHash = ComputeApprovalHash(signoff);

        _db.AIGovernanceSignoffs.Add(signoff);
        await _db.SaveChangesAsync(ct);
        _logger.LogInformation("Governance sign-off recorded for role {Role} and release {ReleaseVersion} by {ApprovedBy}", role, signoff.ReleaseVersion, approvedBy);
        return signoff;
    }

    public async Task<bool> RevokeAsync(string releaseVersion, string role, string revokedBy, string? comment, CancellationToken ct)
    {
        role = NormalizeRole(role);
        var latest = await _db.AIGovernanceSignoffs
            .Where(x => x.ReleaseVersion == releaseVersion && x.Role.ToLower() == role.ToLower() && !x.IsRevoked)
            .OrderByDescending(x => x.ApprovedAtUtc)
            .FirstOrDefaultAsync(ct);

        if (latest is null) return false;

        latest.IsRevoked = true;
        latest.RevokedBy = revokedBy;
        latest.RevokedAtUtc = DateTime.UtcNow;
        latest.RevocationComment = Truncate(comment, 2000);
        await _db.SaveChangesAsync(ct);
        _logger.LogWarning("Governance sign-off revoked for role {Role} and release {ReleaseVersion} by {RevokedBy}", role, releaseVersion, revokedBy);
        return true;
    }

    public static string NormalizeRole(string role)
    {
        return new string((role ?? string.Empty).Where(c => char.IsLetterOrDigit(c) || c is '-' or '_' or ' ').ToArray()).Trim();
    }

    private static SignoffSnapshot ToSnapshot(AIGovernanceSignoff x) => new(
        x.ReleaseVersion,
        x.Role,
        !x.IsRevoked,
        x.ApprovedBy,
        x.ApprovedAtUtc,
        x.Comment,
        x.EvidenceUri,
        x.IsRevoked,
        x.RevokedBy,
        x.RevokedAtUtc,
        x.RevocationComment,
        x.ApprovalHash);

    private static string? Truncate(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        value = value.Trim();
        return value.Length <= max ? value : value[..max];
    }

    private static string ComputeApprovalHash(AIGovernanceSignoff signoff)
    {
        var canonical = string.Join("|", new[]
        {
            signoff.ReleaseVersion,
            signoff.Role,
            signoff.ApprovedBy,
            signoff.ApprovedAtUtc.ToUniversalTime().ToString("O"),
            signoff.Comment ?? string.Empty,
            signoff.EvidenceUri ?? string.Empty,
            signoff.IsRevoked.ToString()
        });
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
    }
}
