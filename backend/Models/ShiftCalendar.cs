using System.ComponentModel.DataAnnotations;

namespace Bakery.Api.Models;

/// <summary>
/// Configurable plant shift calendar. Times are local plant clock values; reports convert
/// them to UTC using the requested report timezone.
/// </summary>
public class ShiftCalendar : AuditableEntity
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required]
    [MaxLength(20)]
    public string ShiftCode { get; set; } = string.Empty;

    [Required]
    [MaxLength(80)]
    public string ShiftName { get; set; } = string.Empty;

    [Range(0, 23)]
    public int StartHour { get; set; }

    [Range(0, 59)]
    public int StartMinute { get; set; }

    [Range(1, 1440)]
    public int DurationMinutes { get; set; } = 480;

    public bool IsActive { get; set; } = true;

    public int SortOrder { get; set; } = 100;
}
