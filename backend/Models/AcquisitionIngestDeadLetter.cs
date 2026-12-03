using System.ComponentModel.DataAnnotations;

namespace Bakery.Api.Models;

/// <summary>
/// Records normalized Edge ingest payloads that could not be persisted after validation or database processing.
/// This table stores metadata and a bounded payload preview only; it must not store raw point clouds or full images.
/// </summary>
public class AcquisitionIngestDeadLetter : AuditableEntity
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required]
    public DateTime TsUtc { get; set; } = DateTime.UtcNow;

    [Required]
    [MaxLength(80)]
    public string EdgeNodeId { get; set; } = string.Empty;

    public Guid? BatchId { get; set; }

    [Required]
    [MaxLength(120)]
    public string ReasonCode { get; set; } = string.Empty;

    [Required]
    [MaxLength(2000)]
    public string ErrorMessage { get; set; } = string.Empty;

    [MaxLength(40)]
    public string? DeviceKey { get; set; }

    [MaxLength(120)]
    public string? PieceUid { get; set; }

    public long? Sequence { get; set; }

    [Required]
    public string PayloadPreviewJson { get; set; } = "{}";

    public DateTime? RetryAfterUtc { get; set; }

    public int RetryCount { get; set; }

    [Required]
    [MaxLength(40)]
    public string Status { get; set; } = "OPEN";
}
