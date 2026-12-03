using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Api.Models;

/// <summary>
/// Immutable applied camera configuration evidence. RawGenicamJson must be the vendor/Edge-reported settings,
/// not inferred or invented by the API.
/// </summary>
public class CameraConfigurationSnapshot : AuditableEntity
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required]
    [MaxLength(40)]
    public string DeviceKey { get; set; } = string.Empty;

    [Required]
    [MaxLength(128)]
    public string ConfigHash { get; set; } = string.Empty;

    [Required]
    public DateTime AppliedAtUtc { get; set; } = DateTime.UtcNow;

    [MaxLength(120)]
    public string? AppliedBy { get; set; }

    public int? ProfilesPerImage { get; set; }

    [Precision(8, 3)]
    public decimal? XStepMm { get; set; }

    [Precision(8, 3)]
    public decimal? YStepMm { get; set; }

    [MaxLength(80)]
    public string? PixelFormat { get; set; }

    public int? RectifiedWidthPx { get; set; }

    [MaxLength(120)]
    public string? CalibrationVersion { get; set; }

    public string RoiJson { get; set; } = "{}";

    public string RawGenicamJson { get; set; } = "{}";
}
