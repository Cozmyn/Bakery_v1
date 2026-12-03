using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Api.Models;

public class EncoderEvent : AuditableEntity
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required]
    public Guid RunId { get; set; }

    [Range(1, 4)]
    public int SegmentId { get; set; }

    [Required]
    public DateTime TsUtc { get; set; } = DateTime.UtcNow;



    [MaxLength(80)]
    public string? EncoderId { get; set; }

    [MaxLength(40)]
    public string? DeviceKey { get; set; }

    public long? RawTicks { get; set; }

    public long? DeltaTicks { get; set; }

    [Precision(14, 3)]
    public decimal? PositionMm { get; set; }

    [MaxLength(20)]
    public string Direction { get; set; } = "UNKNOWN";

    [Precision(12, 3)]
    public decimal? FrequencyHz { get; set; }

    [MaxLength(40)]
    public string Quality { get; set; } = "UNKNOWN";

    public long? Sequence { get; set; }

    public decimal SpeedMps { get; set; }

    public bool IsStopped { get; set; }
}
