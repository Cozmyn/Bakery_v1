using System.ComponentModel.DataAnnotations;

namespace Bakery.Api.Models;

public class ProductProcessLimits : AuditableEntity
{
    [Key]
    public Guid ProductId { get; set; }

    public decimal? ProoferTemperatureTargetC { get; set; }
    public decimal? ProoferTemperatureMinC { get; set; }
    public decimal? ProoferTemperatureMaxC { get; set; }
    public decimal? ProoferTimeTargetMinutes { get; set; }
    public decimal? ProoferTimeMinMinutes { get; set; }
    public decimal? ProoferTimeMaxMinutes { get; set; }

    public decimal? LineSpeedTargetMps { get; set; }
    public decimal? LineSpeedMinMps { get; set; }
    public decimal? LineSpeedMaxMps { get; set; }
    public decimal? ProductsPerHourTarget { get; set; }
    public decimal? ProductsPerHourMin { get; set; }
    public decimal? ProductsPerHourMax { get; set; }

    public decimal? OvenZone1TemperatureTargetC { get; set; }
    public decimal? OvenZone1TemperatureMinC { get; set; }
    public decimal? OvenZone1TemperatureMaxC { get; set; }
    public decimal? OvenZone2TemperatureTargetC { get; set; }
    public decimal? OvenZone2TemperatureMinC { get; set; }
    public decimal? OvenZone2TemperatureMaxC { get; set; }
    public decimal? OvenZone3TemperatureTargetC { get; set; }
    public decimal? OvenZone3TemperatureMinC { get; set; }
    public decimal? OvenZone3TemperatureMaxC { get; set; }
    public decimal? OvenZone4TemperatureTargetC { get; set; }
    public decimal? OvenZone4TemperatureMinC { get; set; }
    public decimal? OvenZone4TemperatureMaxC { get; set; }

    public decimal? CoolerTemperatureTargetC { get; set; }
    public decimal? CoolerTemperatureMinC { get; set; }
    public decimal? CoolerTemperatureMaxC { get; set; }
    public decimal? FreezerTemperatureTargetC { get; set; }
    public decimal? FreezerTemperatureMinC { get; set; }
    public decimal? FreezerTemperatureMaxC { get; set; }

    public decimal? PackProductsPerBoxTarget { get; set; }
    public decimal? PackProductsPerBoxMin { get; set; }
    public decimal? PackProductsPerBoxMax { get; set; }
    public decimal? PackAverageWeightTargetG { get; set; }
    public decimal? PackAverageWeightMinG { get; set; }
    public decimal? PackAverageWeightMaxG { get; set; }

    /// <summary>Physical travel distance from VIS/VIES exit to P3 in meters. AI cohort alignment uses this with P3 encoder speed integration.</summary>
    public decimal? VisToP3DistanceMeters { get; set; }

    public int? VisTtlOverrideSeconds { get; set; }

    public Product? Product { get; set; }
}
