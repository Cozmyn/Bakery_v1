using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Api.Models;

/// <summary>
/// One per-piece, per-device acquisition detail row. It stores counts and fidelity only, never continuous raw streams.
/// </summary>
public class PieceAcquisitionMetric : AuditableEntity
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required]
    public Guid RunId { get; set; }

    [Required]
    [MaxLength(120)]
    public string PieceUid { get; set; } = string.Empty;

    public int PieceSeqIndex { get; set; }

    [Required]
    [MaxLength(40)]
    public string DeviceKey { get; set; } = string.Empty;

    [MaxLength(80)]
    public string? CameraId { get; set; }

    [MaxLength(80)]
    public string? EncoderId { get; set; }

    [Precision(12, 3)]
    public decimal? MeasuredLengthMm { get; set; }

    [Precision(8, 3)]
    public decimal TargetYStepMm { get; set; } = 0.500m;

    public int ReadFrameBufferCount { get; set; }

    public int ReadProfileCount { get; set; }

    public int ExpectedProfileCount { get; set; }

    public int ValidProfileCount { get; set; }

    public int InvalidProfileCount { get; set; }

    public int MissingProfileCount { get; set; }

    [Precision(6, 2)]
    public decimal ProfileFidelityPct { get; set; }

    [Precision(6, 2)]
    public decimal ActualOverExpectedPct { get; set; }

    [Precision(8, 3)]
    public decimal? EffectiveYStepMm { get; set; }

    [Required]
    [MaxLength(20)]
    public string DetailFidelityGrade { get; set; } = "UNKNOWN";

    public int DroppedFrameCount { get; set; }

    public int MissedTriggerCount { get; set; }

    public long? ProfileStartIndex { get; set; }

    public long? ProfileEndIndex { get; set; }

    public Guid? ConfigSnapshotId { get; set; }

    public Guid? CalibrationSnapshotId { get; set; }

    public string QualityFlagsJson { get; set; } = "[]";

    [Required]
    public DateTime TsUtc { get; set; } = DateTime.UtcNow;
}
