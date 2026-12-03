using System.ComponentModel.DataAnnotations;

namespace Bakery.Api.Models;

/// <summary>
/// Physical or logical industrial acquisition device owned by the Edge service.
/// Values that have not been verified from hardware must remain null/UNKNOWN.
/// </summary>
public class IndustrialDevice : AuditableEntity
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required]
    [MaxLength(40)]
    public string DeviceKey { get; set; } = string.Empty;

    [Required]
    [MaxLength(20)]
    public string Role { get; set; } = string.Empty;

    [Required]
    [MaxLength(40)]
    public string Vendor { get; set; } = "SICK";

    [Required]
    [MaxLength(80)]
    public string Model { get; set; } = string.Empty;

    [MaxLength(120)]
    public string? SerialNumber { get; set; }

    [MaxLength(80)]
    public string? MacAddress { get; set; }

    [Required]
    [MaxLength(80)]
    public string IpAddress { get; set; } = string.Empty;

    [MaxLength(80)]
    public string? HostNic { get; set; }

    [Required]
    [MaxLength(40)]
    public string Protocol { get; set; } = string.Empty;

    [MaxLength(120)]
    public string? FirmwareVersion { get; set; }

    [Required]
    [MaxLength(40)]
    public string HealthState { get; set; } = "UNKNOWN";

    public bool IsEnabled { get; set; } = true;

    public DateTime? LastSeenUtc { get; set; }
}
