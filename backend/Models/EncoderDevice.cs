using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Api.Models;

/// <summary>
/// Encoder identity and scaling configuration for an acquisition point.
/// </summary>
public class EncoderDevice : AuditableEntity
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required]
    [MaxLength(80)]
    public string EncoderKey { get; set; } = string.Empty;

    [Required]
    [MaxLength(40)]
    public string DeviceKey { get; set; } = string.Empty;

    [Required]
    [MaxLength(40)]
    public string SignalType { get; set; } = "UNKNOWN";

    [Precision(12, 6)]
    public decimal? PulsesPerMm { get; set; }

    public int? PulsesPerRevolution { get; set; }

    [Required]
    [MaxLength(20)]
    public string Direction { get; set; } = "UNKNOWN";

    public long ZeroOffsetTicks { get; set; }

    [Precision(12, 3)]
    public decimal? MaxFrequencyHz { get; set; }

    public long? LastTicks { get; set; }

    [Precision(14, 3)]
    public decimal? LastPositionMm { get; set; }

    [Precision(12, 3)]
    public decimal? LastFrequencyHz { get; set; }

    [Required]
    [MaxLength(40)]
    public string Quality { get; set; } = "UNKNOWN";

    public DateTime? LastSeenUtc { get; set; }
}
