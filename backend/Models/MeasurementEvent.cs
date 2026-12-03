using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Api.Models;

public class MeasurementEvent : AuditableEntity
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required]
    public Guid RunId { get; set; }

    [Required]
    public PointCode Point { get; set; }

    [Required]
    public DateTime TsUtc { get; set; } = DateTime.UtcNow;

    // Cohort/time bucket (primary linkage P2↔VIS, VIS↔P3 fallback)
    [MaxLength(32)]
    public string? CohortId { get; set; }

    // For P1/P2 row alignment
    public int? RowIndex { get; set; }
    public int? PosInRow { get; set; }

    public int PieceSeqIndex { get; set; }

    public decimal WidthMm { get; set; }
    public decimal LengthMm { get; set; }
    public decimal HeightMm { get; set; }

    public decimal VolumeMm3 { get; set; }

    public decimal EstimatedWeightG { get; set; }

    // Optional dough temperature captured at P1/P2 measurement points when available.
    // AI Advisor treats this as observed process evidence only when populated.
    public decimal? DoughTemperatureC { get; set; }

    public WeightConfidence WeightConfidence { get; set; } = WeightConfidence.Low;

    [MaxLength(50)]
    public string SourceDeviceId { get; set; } = "sim";



    [MaxLength(80)]
    public string? CameraId { get; set; }

    [MaxLength(40)]
    public string? DeviceKey { get; set; }

    [MaxLength(80)]
    public string? EncoderId { get; set; }

    public long? EncoderTicks { get; set; }

    [Precision(14, 3)]
    public decimal? EncoderPositionMm { get; set; }

    public long? AcquisitionSequence { get; set; }

    public long? FrameId { get; set; }

    public long? ProfileStartIndex { get; set; }

    public long? ProfileEndIndex { get; set; }

    public int ReadFrameBufferCount { get; set; }

    public int ReadProfileCount { get; set; }

    public int ExpectedProfileCount { get; set; }

    public int ValidProfileCount { get; set; }

    public int InvalidProfileCount { get; set; }

    public int MissingProfileCount { get; set; }

    [Precision(8, 3)]
    public decimal TargetYStepMm { get; set; } = 0.500m;

    [Precision(8, 3)]
    public decimal? EffectiveYStepMm { get; set; }

    [Precision(6, 2)]
    public decimal ProfileFidelityPct { get; set; }

    [Precision(6, 2)]
    public decimal ActualOverExpectedPct { get; set; }

    [MaxLength(20)]
    public string DetailFidelityGrade { get; set; } = "UNKNOWN";

    public int DroppedFrameCount { get; set; }

    public int MissedTriggerCount { get; set; }

    public string QualityFlagsJson { get; set; } = "[]";

    public Guid? ConfigSnapshotId { get; set; }

    public Guid? CalibrationSnapshotId { get; set; }

    // piece_uid (internal identity)
    [MaxLength(120)]
    public string PieceUid { get; set; } = string.Empty;
}
