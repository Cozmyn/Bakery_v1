using System.ComponentModel.DataAnnotations;

namespace Bakery.Api.Models;

public class PackagingWeightEvent : AuditableEntity
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required]
    public Guid RunId { get; set; }

    [Required]
    public DateTime TsUtc { get; set; } = DateTime.UtcNow;

    public decimal WeightG { get; set; }

    [MaxLength(80)]
    public string SourceDeviceId { get; set; } = "box-scale";

    public Run? Run { get; set; }
}
