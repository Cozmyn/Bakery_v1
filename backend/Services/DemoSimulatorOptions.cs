namespace Bakery.Api.Services;

public sealed class DemoSimulatorOptions
{
    public int PiecesPerRow { get; set; } = 6;
    public int LoopDelaySeconds { get; set; } = 3;
    public int StopEveryMinutes { get; set; } = 5;
    public int StopDurationSeconds { get; set; } = 70;
    public int ProcessAlertEveryMinutes { get; set; } = 3;
    public int ProcessAlertDurationSeconds { get; set; } = 35;
    public int P2DelaySeconds { get; set; } = 30;
    public decimal NormalDefectRatePct { get; set; } = 1.2m;
    public decimal DefectSpikeRatePct { get; set; } = 6.5m;
    public int DefectSpikeEveryMinutes { get; set; } = 8;
    public int DefectSpikeDurationSeconds { get; set; } = 45;
    public decimal DimensionDriftHeightOffsetMm { get; set; } = 0m;
    public List<DemoSimulatorProductProfile> Products { get; set; } = new();

    public DemoSimulatorProductProfile GetProfile(string productCode)
    {
        return Products.FirstOrDefault(x => string.Equals(x.Code, productCode, StringComparison.OrdinalIgnoreCase))
            ?? DemoSimulatorProductProfile.Default(productCode);
    }
}

public sealed class DemoSimulatorProductProfile
{
    public string Code { get; set; } = string.Empty;
    public decimal P1WidthMeanMm { get; set; } = 70m;
    public decimal P1LengthMeanMm { get; set; } = 160m;
    public decimal P1HeightMeanMm { get; set; } = 55m;
    public decimal P1WidthJitterMm { get; set; } = 1.4m;
    public decimal P1LengthJitterMm { get; set; } = 2.2m;
    public decimal P1HeightJitterMm { get; set; } = 1.1m;
    public decimal P2WidthScale { get; set; } = 1.055m;
    public decimal P2LengthScale { get; set; } = 1.035m;
    public decimal P2HeightScale { get; set; } = 1.185m;
    public decimal P2ScaleJitter { get; set; } = 0.006m;
    public decimal P3ShrinkScale { get; set; } = 0.982m;
    public decimal P3ShrinkJitter { get; set; } = 0.004m;
    public int VisToP3Minutes { get; set; } = 3;

    public static DemoSimulatorProductProfile Default(string code) => new()
    {
        Code = code,
        P1WidthMeanMm = 70m,
        P1LengthMeanMm = 160m,
        P1HeightMeanMm = 55m,
        P1WidthJitterMm = 1.4m,
        P1LengthJitterMm = 2.2m,
        P1HeightJitterMm = 1.1m,
        P2WidthScale = 1.055m,
        P2LengthScale = 1.035m,
        P2HeightScale = 1.185m,
        P2ScaleJitter = 0.006m,
        P3ShrinkScale = 0.982m,
        P3ShrinkJitter = 0.004m,
        VisToP3Minutes = 3
    };
}
