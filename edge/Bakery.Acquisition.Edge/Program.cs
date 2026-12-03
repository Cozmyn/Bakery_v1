using System.Text.Json.Serialization;
using Bakery.Acquisition.Edge.Adapters;
using Bakery.Acquisition.Edge.Configuration;
using Bakery.Acquisition.Edge.Contracts;
using Bakery.Acquisition.Edge.Infrastructure;
using Bakery.Acquisition.Edge.Services;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Prometheus;
using Serilog;
using Serilog.Formatting.Compact;

Log.Logger = new LoggerConfiguration()
    .Enrich.FromLogContext()
    .WriteTo.Console(new RenderedCompactJsonFormatter())
    .CreateBootstrapLogger();

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseWindowsService(options =>
{
    options.ServiceName = "Bakery.Acquisition.Edge";
});

builder.Host.UseSerilog((context, services, loggerConfiguration) =>
{
    loggerConfiguration
        .ReadFrom.Configuration(context.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext()
        .WriteTo.Console(new RenderedCompactJsonFormatter());
});

builder.Services.Configure<EdgeAcquisitionOptions>(builder.Configuration.GetSection("EdgeAcquisition"));
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

builder.Services.AddSingleton<IEdgeAlarmEvaluator, EdgeAlarmEvaluator>();
builder.Services.AddSingleton<RulerPieceSegmentationService>();
builder.Services.AddSingleton<IRulerBeltBaselineStore, RulerBeltBaselineStore>();
builder.Services.AddSingleton<ICalibration3DPreviewStore, Calibration3DPreviewStore>();
builder.Services.AddSingleton<EdgeHealthState>();
builder.Services.AddSingleton<EdgeMarketReadinessService>();
builder.Services.AddSingleton<INicValidator, WindowsNicValidator>();
builder.Services.AddSingleton<ISickGenIStreamApi, MissingSickGenIStreamApi>();
builder.Services.AddSingleton<IInspector83xTransport, MissingInspector83xTransport>();
builder.Services.AddSingleton<ISickRulerCameraClient, SickRulerCameraClient>();
builder.Services.AddSingleton<IInspector83xResultAdapter, Inspector83xResultAdapter>();
builder.Services.AddSingleton<IRawRingBufferStore, RawRingBufferStore>();
builder.Services.AddHttpClient("edge-backend");
builder.Services.AddSingleton<IBackendPublisher>(sp => new BackendPublisher(
    sp.GetRequiredService<IHttpClientFactory>().CreateClient("edge-backend"),
    sp.GetRequiredService<IOptionsMonitor<EdgeAcquisitionOptions>>(),
    sp.GetRequiredService<ILogger<BackendPublisher>>()));
builder.Services.AddHostedService<EdgeAcquisitionWorker>();
builder.Services.AddHostedService<EdgeDeviceStreamSupervisor>();

builder.Services.AddHealthChecks()
    .AddCheck("live", () => HealthCheckResult.Healthy("Edge process is running."), tags: new[] { "live" })
    .AddCheck<EdgeReadinessHealthCheck>("edge-ready", tags: new[] { "ready" });

var app = builder.Build();

app.UseHttpMetrics();
app.MapMetrics();

app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = r => r.Tags.Contains("live") });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = r => r.Tags.Contains("ready") });

app.MapGet("/api/edge/health", (EdgeHealthState state) => Results.Ok(state.Snapshot()));

app.MapGet("/api/edge/devices", (EdgeHealthState state) =>
{
    var snapshot = state.Snapshot();
    return Results.Ok(snapshot.Devices);
});

app.MapGet("/api/edge/devices/{deviceKey}", (string deviceKey, EdgeHealthState state) =>
{
    var device = state.Snapshot().Devices.FirstOrDefault(x => string.Equals(x.DeviceKey, deviceKey, StringComparison.OrdinalIgnoreCase));
    return device is null ? Results.NotFound(new { error = "Device not found", deviceKey }) : Results.Ok(device);
});

app.MapGet("/api/edge/blockers", (EdgeHealthState state) => Results.Ok(state.Snapshot().Blockers));

app.MapGet("/api/edge/alarms", (EdgeHealthState state) => Results.Ok(state.Snapshot().Alarms));

app.MapGet("/api/edge/deadletters", (EdgeHealthState state) => Results.Ok(state.Snapshot().DeadLetters));

app.MapGet("/api/edge/raw-ring-buffer", (IRawRingBufferStore store) => Results.Ok(store.Snapshot()));


app.MapGet("/api/edge/calibration-3d", (ICalibration3DPreviewStore store) => Results.Ok(store.GetState()));

app.MapGet("/api/edge/calibration-3d/{deviceKey}/snapshot", (string deviceKey, ICalibration3DPreviewStore store) => Results.Ok(store.GetSnapshot(deviceKey)));

app.MapGet("/api/edge/calibration-3d/baselines", (IRulerBeltBaselineStore baselines) => Results.Ok(baselines.GetAll()));

app.MapGet("/api/edge/calibration-3d/{deviceKey}/baseline", (string deviceKey, IRulerBeltBaselineStore baselines) => Results.Ok(baselines.Get(deviceKey)));

app.MapPost("/api/edge/calibration-3d/baseline/capture", (Calibration3DBeltBaselineControlRequest request, HttpContext http, IRulerBeltBaselineStore baselines, IOptions<EdgeAcquisitionOptions> options) =>
{
    var auth = ValidateControlHeader(http, options.Value);
    if (auth is not null) return auth;
    if (string.IsNullOrWhiteSpace(request.DeviceKey)) return Results.BadRequest(new { error = "DeviceKey is required for belt baseline capture." });
    return Results.Ok(baselines.StartCapture(request.DeviceKey, request.RequestedBy, request.Reason, request.RequiredSampleCount));
});


app.MapPost("/api/edge/calibration-3d/enable", (Calibration3DPreviewControlRequest request, HttpContext http, ICalibration3DPreviewStore store, IOptions<EdgeAcquisitionOptions> options) =>
{
    var auth = ValidateControlHeader(http, options.Value);
    return auth ?? Results.Ok(store.Enable(request.RequestedBy, request.Reason));
});

app.MapPost("/api/edge/calibration-3d/disable", (Calibration3DPreviewControlRequest request, HttpContext http, ICalibration3DPreviewStore store, IOptions<EdgeAcquisitionOptions> options) =>
{
    var auth = ValidateControlHeader(http, options.Value);
    return auth ?? Results.Ok(store.Disable(request.RequestedBy, request.Reason));
});

app.MapPost("/api/edge/calibration-3d/pause", (Calibration3DPreviewControlRequest request, HttpContext http, ICalibration3DPreviewStore store, IOptions<EdgeAcquisitionOptions> options) =>
{
    var auth = ValidateControlHeader(http, options.Value);
    return auth ?? Results.Ok(store.Pause(request.RequestedBy, request.Reason));
});

app.MapPost("/api/edge/calibration-3d/resume", (Calibration3DPreviewControlRequest request, HttpContext http, ICalibration3DPreviewStore store, IOptions<EdgeAcquisitionOptions> options) =>
{
    var auth = ValidateControlHeader(http, options.Value);
    return auth ?? Results.Ok(store.Resume(request.RequestedBy, request.Reason));
});

app.MapPost("/api/edge/calibration-3d/request-next-line", (Calibration3DPreviewControlRequest request, HttpContext http, ICalibration3DPreviewStore store, IOptions<EdgeAcquisitionOptions> options) =>
{
    var auth = ValidateControlHeader(http, options.Value);
    return auth ?? Results.Ok(store.RequestNextLine(request.RequestedBy, request.Reason, request.DeviceKey));
});

app.MapGet("/api/edge/market-readiness", (EdgeMarketReadinessService readiness) => Results.Ok(readiness.Evaluate()));

app.MapGet("/api/edge/pilot-readiness", (EdgeHealthState state) =>
{
    var snapshot = state.Snapshot();
    var runningDevices = snapshot.Devices.Count(x => x.State == EdgeDeviceState.Running && x.IsRealHardwareVerified);
    var blockers = snapshot.Blockers.Select(x => new
    {
        x.Code,
        x.Severity,
        x.MissingDependency,
        x.ExpectedInterface,
        x.TestPlan,
        x.FallbackSimulationContract
    }).ToArray();

    var gates = new[]
    {
        new { key = "EDGE_PRODUCTION_MODE", status = snapshot.ProductionMode ? "PASS" : "WARNING", message = snapshot.ProductionMode ? "Edge production mode is enabled." : "Edge production mode is disabled in this configuration." },
        new { key = "EDGE_REJECTS_SIMULATOR", status = snapshot.RejectSimulatorMeasurements ? "PASS" : "BLOCKED", message = snapshot.RejectSimulatorMeasurements ? "Edge rejects simulator measurements as real hardware." : "Edge is configured to allow simulator measurements." },
        new { key = "ALL_DEVICES_REAL_HARDWARE", status = runningDevices == snapshot.DeviceCount && snapshot.DeviceCount == 4 ? "PASS" : "BLOCKED", message = $"{runningDevices}/{snapshot.DeviceCount} devices are RUNNING with real hardware verification." },
        new { key = "NO_EDGE_BLOCKERS", status = blockers.Length == 0 ? "PASS" : "BLOCKED", message = $"{blockers.Length} blocker(s) reported by Edge." },
        new { key = "NO_EDGE_ALARMS", status = snapshot.Alarms.Count == 0 ? "PASS" : "BLOCKED", message = $"{snapshot.Alarms.Count} active alarm(s) reported by Edge." }
    };

    var status = gates.Any(x => x.status == "BLOCKED") ? "BLOCKED" : gates.Any(x => x.status == "WARNING") ? "WARNING" : "EDGE_READY_FOR_SAT";
    return Results.Ok(new
    {
        evaluatedAtUtc = DateTime.UtcNow,
        status,
        snapshot.ServiceId,
        snapshot.State,
        snapshot.DeviceCount,
        snapshot.RunningDeviceCount,
        snapshot.BlockedDeviceCount,
        snapshot.FaultedDeviceCount,
        snapshot.EdgeBacklogCount,
        gates,
        blockers,
        alarms = snapshot.Alarms
    });
});

app.MapPost("/api/edge/acquisition/start", (EdgeControlRequest request, HttpContext http, EdgeHealthState state, IOptions<EdgeAcquisitionOptions> options) =>
{
    var auth = ValidateControlHeader(http, options.Value);
    if (auth is not null) return auth;

    state.SetDesiredRunning(true);
    return Results.Accepted("/api/edge/health", new
    {
        ok = true,
        message = "Acquisition start requested. Phase 5 stream supervisor will fail closed if SDK/hardware is unavailable.",
        request.RequestedBy,
        request.Reason
    });
});

app.MapPost("/api/edge/acquisition/stop", (EdgeControlRequest request, HttpContext http, EdgeHealthState state, IOptions<EdgeAcquisitionOptions> options) =>
{
    var auth = ValidateControlHeader(http, options.Value);
    if (auth is not null) return auth;

    state.SetDesiredRunning(false);
    return Results.Accepted("/api/edge/health", new
    {
        ok = true,
        message = "Acquisition stop requested.",
        request.RequestedBy,
        request.Reason
    });
});

app.Run();

static IResult? ValidateControlHeader(HttpContext http, EdgeAcquisitionOptions options)
{
    if (string.IsNullOrWhiteSpace(options.ControlHeaderName))
    {
        return Results.StatusCode(StatusCodes.Status403Forbidden);
    }

    var header = http.Request.Headers[options.ControlHeaderName].ToString();
    if (!string.Equals(header, options.RequiredControlRole, StringComparison.Ordinal))
    {
        return Results.StatusCode(StatusCodes.Status403Forbidden);
    }

    return null;
}
