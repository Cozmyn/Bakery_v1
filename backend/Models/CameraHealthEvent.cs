using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Api.Models;

/// <summary>
/// Time-series health event emitted by the Edge service. This is evidence for UI, alarms and AI guardrails.
/// </summary>
public class CameraHealthEvent : AuditableEntity
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required]
    [MaxLength(40)]
    public string DeviceKey { get; set; } = string.Empty;

    [Required]
    public DateTime TsUtc { get; set; } = DateTime.UtcNow;

    [Required]
    [MaxLength(40)]
    public string State { get; set; } = "UNKNOWN";

    public int? LinkSpeedMbps { get; set; }

    [Precision(12, 3)]
    public decimal? ProfileRateHz { get; set; }

    [Precision(12, 3)]
    public decimal? FrameRateHz { get; set; }

    public long DroppedFrameCount { get; set; }

    public long MissedTriggerCount { get; set; }

    public long ResendCount { get; set; }

    [Precision(6, 2)]
    public decimal? BufferFillPct { get; set; }

    [Precision(6, 2)]
    public decimal? TemperatureC { get; set; }

    public int? EdgeBacklogCount { get; set; }

    public long? LastFrameId { get; set; }

    public long? LastProfileIndex { get; set; }

    public string QualityFlagsJson { get; set; } = "[]";
}
