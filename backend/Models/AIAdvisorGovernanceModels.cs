using System.ComponentModel.DataAnnotations;

namespace Bakery.Api.Models;

public class AIGovernanceSignoff : AuditableEntity
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    [MaxLength(80)]
    public string ReleaseVersion { get; set; } = "current";

    [Required]
    [MaxLength(80)]
    public string Role { get; set; } = string.Empty;

    [Required]
    [MaxLength(200)]
    public string ApprovedBy { get; set; } = string.Empty;

    public DateTime ApprovedAtUtc { get; set; } = DateTime.UtcNow;

    [MaxLength(2000)]
    public string? Comment { get; set; }

    [MaxLength(500)]
    public string? EvidenceUri { get; set; }

    public bool IsRevoked { get; set; }

    [MaxLength(200)]
    public string? RevokedBy { get; set; }

    public DateTime? RevokedAtUtc { get; set; }

    [MaxLength(2000)]
    public string? RevocationComment { get; set; }

    [MaxLength(64)]
    public string ApprovalHash { get; set; } = string.Empty;
}

public class AIValidationEvidenceRecord : AuditableEntity
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    [MaxLength(80)]
    public string ReleaseVersion { get; set; } = "current";

    [Required]
    [MaxLength(80)]
    public string EvidenceType { get; set; } = string.Empty;

    [Required]
    [MaxLength(200)]
    public string Title { get; set; } = string.Empty;

    [MaxLength(500)]
    public string? EvidenceUri { get; set; }

    [MaxLength(200)]
    public string? Owner { get; set; }

    [MaxLength(80)]
    public string Status { get; set; } = "Pending";

    public DateTime RecordedAtUtc { get; set; } = DateTime.UtcNow;

    [MaxLength(200)]
    public string RecordedBy { get; set; } = string.Empty;

    [MaxLength(4000)]
    public string? Notes { get; set; }
}
