using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Api.Models;

/// <summary>
/// Evidence record for industrial acquisition SAT, HIL, rollback and pilot-readiness gates.
/// This stores validation metadata and external evidence references only; raw images and 3D point clouds stay outside PostgreSQL.
/// </summary>
public class IndustrialAcquisitionSatEvidence : AuditableEntity
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid? RunId { get; set; }

    [Required]
    [MaxLength(80)]
    public string EvidenceType { get; set; } = string.Empty;

    [MaxLength(40)]
    public string? DeviceKey { get; set; }

    [Required]
    [MaxLength(40)]
    public string Status { get; set; } = "OPEN";

    [Required]
    public DateTime StartedAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime? CompletedAtUtc { get; set; }

    [Precision(8, 3)]
    public decimal? DurationHours { get; set; }

    [Precision(6, 3)]
    public decimal? BeltSpeedMps { get; set; }

    public bool? AllDevicesActive { get; set; }

    [Precision(6, 2)]
    public decimal? MinimumProfileFidelityPct { get; set; }

    public int? AcceptedPieceCount { get; set; }

    public int? RejectedPieceCount { get; set; }

    public long? DroppedFrameCount { get; set; }

    public long? MissedTriggerCount { get; set; }

    public int? EdgeBacklogMaxCount { get; set; }

    [Precision(6, 3)]
    public decimal? RawRingBufferMaxFillPct { get; set; }

    [MaxLength(120)]
    public string? BlockerKey { get; set; }

    [MaxLength(1000)]
    public string? EvidenceUri { get; set; }

    [MaxLength(128)]
    public string? EvidenceHash { get; set; }

    [MaxLength(4000)]
    public string? Notes { get; set; }
}
