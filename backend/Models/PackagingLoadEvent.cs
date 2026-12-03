using System.ComponentModel.DataAnnotations;

namespace Bakery.Api.Models;

public class PackagingLoadEvent : AuditableEntity
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required]
    public Guid RunId { get; set; }

    [Required]
    public DateTime TsUtc { get; set; } = DateTime.UtcNow;

    public int ProductsInBox { get; set; }
    public int TargetProductsInBox { get; set; }

    [MaxLength(80)]
    public string SourceDeviceId { get; set; } = "packaging";

    public Run? Run { get; set; }
}
