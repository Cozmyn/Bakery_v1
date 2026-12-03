namespace Bakery.Api.Services;

public sealed class ObservabilityOptions
{
    public string ServiceName { get; set; } = "Bakery.Api";
    public string ServiceVersion { get; set; } = "1.0.0";
    public bool MetricsEnabled { get; set; } = true;
    public bool TracingEnabled { get; set; } = true;
    public string OtlpEndpoint { get; set; } = string.Empty;
    public string PrometheusPath { get; set; } = "/metrics";
    public string HealthLivePath { get; set; } = "/health/live";
    public string HealthReadyPath { get; set; } = "/health/ready";
    public int WorkerStartupGraceSeconds { get; set; } = 60;
    public int WorkerStaleSeconds { get; set; } = 180;
    public int WorkerFailureThreshold { get; set; } = 3;
}
