using System.ComponentModel.DataAnnotations;

namespace Bakery.Api.Models;

/// <summary>
/// TTL/reference to raw capture held outside PostgreSQL, for example on the Edge NVMe ring buffer.
/// </summary>
public class RawCaptureReference : AuditableEntity
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required]
    public Guid RunId { get; set; }

    [Required]
    [MaxLength(120)]
    public string PieceUid { get; set; } = string.Empty;

    public int? PieceSeqIndex { get; set; }

    [Required]
    [MaxLength(40)]
    public string DeviceKey { get; set; } = string.Empty;

    [Required]
    [MaxLength(500)]
    public string ObjectKey { get; set; } = string.Empty;

    [Required]
    [MaxLength(40)]
    public string StorageKind { get; set; } = "EDGE_NVME_RING";

    [Required]
    public DateTime ExpiresAtUtc { get; set; }

    [Required]
    [MaxLength(120)]
    public string TriggerReason { get; set; } = string.Empty;

    public long? SizeBytes { get; set; }

    public string MetadataJson { get; set; } = "{}";
}
