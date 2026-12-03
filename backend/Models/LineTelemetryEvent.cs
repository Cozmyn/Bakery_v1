using System.ComponentModel.DataAnnotations;

namespace Bakery.Api.Models;

public class LineTelemetryEvent : AuditableEntity
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required]
    public Guid RunId { get; set; }

    [Required]
    public DateTime TsUtc { get; set; } = DateTime.UtcNow;

    public decimal? ProoferTemperatureC { get; set; }
    public decimal? ProoferTimeMinutes { get; set; }
    public decimal? LineSpeedMps { get; set; }
    public decimal? ProductsPerHour { get; set; }
    public decimal? OvenZone1TemperatureC { get; set; }
    public decimal? OvenZone2TemperatureC { get; set; }
    public decimal? OvenZone3TemperatureC { get; set; }
    public decimal? OvenZone4TemperatureC { get; set; }
    public decimal? CoolerTemperatureC { get; set; }
    public decimal? FreezerTemperatureC { get; set; }
    public decimal? AmbientTemperatureC { get; set; }
    public decimal? AmbientHumidityPct { get; set; }

    [MaxLength(80)]
    public string SourceDeviceId { get; set; } = "manual";

    public Run? Run { get; set; }
}
