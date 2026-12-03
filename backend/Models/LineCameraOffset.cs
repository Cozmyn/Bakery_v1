using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Api.Models;

/// <summary>
/// Physical offset model for matching pieces across P1/P2/VIS/P3 encoder domains.
/// </summary>
public class LineCameraOffset : AuditableEntity
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required]
    [MaxLength(40)]
    public string FromDeviceKey { get; set; } = string.Empty;

    [Required]
    [MaxLength(40)]
    public string ToDeviceKey { get; set; } = string.Empty;

    [Precision(12, 3)]
    public decimal DistanceMm { get; set; }

    [Required]
    [MaxLength(80)]
    public string EncoderDomain { get; set; } = string.Empty;

    [Precision(8, 3)]
    public decimal ToleranceMm { get; set; }

    public DateTime? LastCalibratedAtUtc { get; set; }

    public Guid? CalibrationSnapshotId { get; set; }

    public bool IsEnabled { get; set; } = true;
}
