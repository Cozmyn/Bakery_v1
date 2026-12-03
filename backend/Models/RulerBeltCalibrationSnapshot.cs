using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Api.Models;

/// <summary>
/// Persisted empty-belt baseline used to convert Ruler Z values to height-above-belt for market-grade piece segmentation.
/// </summary>
public class RulerBeltCalibrationSnapshot : AuditableEntity
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required]
    [MaxLength(40)]
    public string DeviceKey { get; set; } = string.Empty;

    [Required]
    [MaxLength(120)]
    public string CalibrationVersion { get; set; } = string.Empty;

    public DateTime CapturedAtUtc { get; set; } = DateTime.UtcNow;

    [MaxLength(120)]
    public string? CapturedBy { get; set; }

    public int SampleCount { get; set; }

    [Precision(18, 9)]
    public decimal PlaneA { get; set; }

    [Precision(18, 9)]
    public decimal PlaneB { get; set; }

    [Precision(18, 6)]
    public decimal PlaneC { get; set; }

    [Precision(12, 3)]
    public decimal? MinHeightMm { get; set; }

    [Precision(12, 3)]
    public decimal? MaxHeightMm { get; set; }

    [Precision(12, 3)]
    public decimal? StdDevMm { get; set; }

    [Precision(12, 3)]
    public decimal? MaxAbsResidualMm { get; set; }

    [Required]
    [MaxLength(40)]
    public string Quality { get; set; } = "UNKNOWN";

    public string ThresholdsJson { get; set; } = "{}";

    public string QualityFlagsJson { get; set; } = "[]";

    public bool IsActive { get; set; } = true;
}
