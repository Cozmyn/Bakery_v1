using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Api.Models;

public class VisualDefectEvent : AuditableEntity
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required]
    public Guid RunId { get; set; }

    [Required]
    public DateTime TsUtc { get; set; } = DateTime.UtcNow;

    [Required]
    public bool IsDefect { get; set; } = true;

    [Required]
    [MaxLength(80)]
    public string DefectType { get; set; } = "UNKNOWN";

    public decimal Confidence { get; set; } = 0.9m;

    // TTL-only reference to an image stored in Redis/memory
    public string? ImageTokenId { get; set; }

    public string? CohortHintId { get; set; }

    /// <summary>
    /// Physical or logical camera identifier. Required for AI/model monitoring and camera-specific quality analysis.
    /// </summary>
    [MaxLength(80)]
    public string? CameraId { get; set; }

    /// <summary>
    /// Vision/AI model version that produced the classification. Keep nullable for historical/manual events.
    /// </summary>
    [MaxLength(120)]
    public string? ModelVersion { get; set; }

    [MaxLength(80)]
    public string? LightingProfile { get; set; }

    /// <summary>
    /// Human review status: UNREVIEWED, CONFIRMED, CORRECTED, FALSE_POSITIVE, FALSE_NEGATIVE.
    /// </summary>
    [MaxLength(40)]
    public string ReviewStatus { get; set; } = "UNREVIEWED";

    [MaxLength(80)]
    public string? HumanCorrectedLabel { get; set; }



    [MaxLength(40)]
    public string? DeviceKey { get; set; }

    [MaxLength(80)]
    public string? EncoderId { get; set; }

    public long? EncoderTicks { get; set; }

    [Precision(14, 3)]
    public decimal? EncoderPositionMm { get; set; }

    public long? InspectionSequence { get; set; }

    public int ReadFrameBufferCount { get; set; }

    public int ExpectedFrameCount { get; set; } = 1;

    [Precision(6, 2)]
    public decimal FrameFidelityPct { get; set; }

    [MaxLength(120)]
    public string? RuleSetVersion { get; set; }

    [MaxLength(80)]
    public string? RawResultCode { get; set; }

    public string QualityFlagsJson { get; set; } = "[]";

    // Stable, monotonically-increasing per-run piece counter shared with P1/P2 (strict alignment by count)
    public int PieceSeqIndex { get; set; }
}
