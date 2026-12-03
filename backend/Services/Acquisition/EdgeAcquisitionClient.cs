using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Options;

namespace Bakery.Api.Services;

public sealed class EdgeAcquisitionClient
{
    private readonly HttpClient _httpClient;
    private readonly IndustrialAcquisitionOptions _options;
    private readonly ILogger<EdgeAcquisitionClient> _logger;
    private int _consecutiveFailures;
    private DateTime? _circuitOpenUntilUtc;

    public EdgeAcquisitionClient(HttpClient httpClient, IOptions<IndustrialAcquisitionOptions> options, ILogger<EdgeAcquisitionClient> logger)
    {
        _httpClient = httpClient;
        _options = options.Value;
        _logger = logger;
        _httpClient.BaseAddress = new Uri(_options.EdgeEndpoint.TrimEnd('/') + "/");
        _httpClient.Timeout = TimeSpan.FromSeconds(Math.Clamp(_options.EdgeRequestTimeoutSeconds, 1, 60));
    }

    public async Task<EdgeCommandResult> SendDeviceCommandAsync(string deviceKey, string command, string requestedBy, string? reason, CancellationToken ct)
    {
        if (!IndustrialDeviceKeys.All.Contains(deviceKey))
        {
            return EdgeCommandResult.FromRejected(deviceKey, command, $"Unknown DeviceKey '{deviceKey}'.");
        }

        if (_circuitOpenUntilUtc is { } openUntil && openUntil > DateTime.UtcNow)
        {
            return EdgeCommandResult.FromRejected(deviceKey, command, "Edge circuit breaker is open after repeated failures.");
        }

        var normalized = command.Trim().ToLowerInvariant();
        if (normalized is not ("start" or "stop"))
        {
            return EdgeCommandResult.FromRejected(deviceKey, command, "Phase 2 Edge contract does not yet expose device-scoped connect/disconnect/apply-config commands. No hardware command was sent.");
        }

        var route = normalized == "start" ? "api/edge/acquisition/start" : "api/edge/acquisition/stop";
        var payload = new EdgeControlRequestDto(requestedBy, reason ?? $"Backend {command} request for {deviceKey}", deviceKey);

        for (var attempt = 1; attempt <= 3; attempt++)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, route)
                {
                    Content = JsonContent.Create(payload)
                };

                if (!string.IsNullOrWhiteSpace(_options.EdgeControlHeaderName) && !string.IsNullOrWhiteSpace(_options.EdgeControlHeaderValue))
                {
                    request.Headers.TryAddWithoutValidation(_options.EdgeControlHeaderName, _options.EdgeControlHeaderValue);
                }

                using var response = await _httpClient.SendAsync(request, ct);
                var body = await response.Content.ReadAsStringAsync(ct);
                if (response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.Accepted)
                {
                    _consecutiveFailures = 0;
                    _circuitOpenUntilUtc = null;
                    return EdgeCommandResult.FromAccepted(deviceKey, command, body);
                }

                if ((int)response.StatusCode >= 500 && attempt < 3)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(150 * attempt), ct);
                    continue;
                }

                RegisterFailure();
                return EdgeCommandResult.FromRejected(deviceKey, command, $"Edge returned {(int)response.StatusCode}: {body}");
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Edge command {Command} for {DeviceKey} failed on attempt {Attempt}", command, deviceKey, attempt);
                if (attempt < 3)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(150 * attempt), ct);
                    continue;
                }

                RegisterFailure();
                return EdgeCommandResult.FromRejected(deviceKey, command, $"Edge command failed: {ex.Message}");
            }
        }

        RegisterFailure();
        return EdgeCommandResult.FromRejected(deviceKey, command, "Edge command failed after retries.");
    }

    public async Task<EdgeProxyResult> GetEdgeJsonAsync(string route, CancellationToken ct)
    {
        if (_circuitOpenUntilUtc is { } openUntil && openUntil > DateTime.UtcNow)
        {
            return EdgeProxyResult.FromRejected(HttpStatusCode.ServiceUnavailable, "Edge circuit breaker is open after repeated failures.");
        }

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, route.TrimStart('/'));
            using var response = await _httpClient.SendAsync(request, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            if (response.IsSuccessStatusCode)
            {
                _consecutiveFailures = 0;
                _circuitOpenUntilUtc = null;
                return EdgeProxyResult.FromAccepted(response.StatusCode, body);
            }

            RegisterFailure();
            return EdgeProxyResult.FromRejected(response.StatusCode, body);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Edge JSON GET failed for route {Route}", route);
            RegisterFailure();
            return EdgeProxyResult.FromRejected(HttpStatusCode.BadGateway, ex.Message);
        }
    }

    public async Task<EdgeProxyResult> SendCalibration3DCommandAsync(string command, string requestedBy, string? reason, string? deviceKey, CancellationToken ct)
    {
        var normalized = command.Trim().ToLowerInvariant();
        if (normalized is not ("enable" or "disable" or "pause" or "resume" or "request-next-line"))
        {
            return EdgeProxyResult.FromRejected(HttpStatusCode.BadRequest, $"Unsupported calibration 3D command '{command}'.");
        }

        if (!string.IsNullOrWhiteSpace(deviceKey) && !IndustrialDeviceKeys.All.Contains(deviceKey))
        {
            return EdgeProxyResult.FromRejected(HttpStatusCode.BadRequest, $"Unknown DeviceKey '{deviceKey}'.");
        }

        if (_circuitOpenUntilUtc is { } openUntil && openUntil > DateTime.UtcNow)
        {
            return EdgeProxyResult.FromRejected(HttpStatusCode.ServiceUnavailable, "Edge circuit breaker is open after repeated failures.");
        }

        var payload = new EdgeCalibration3DControlRequestDto(
            RequestedBy: requestedBy,
            Reason: string.IsNullOrWhiteSpace(reason) ? $"Admin {normalized} 3D calibration preview" : reason,
            DeviceKey: deviceKey);

        for (var attempt = 1; attempt <= 3; attempt++)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, $"api/edge/calibration-3d/{normalized}")
                {
                    Content = JsonContent.Create(payload)
                };

                if (!string.IsNullOrWhiteSpace(_options.EdgeControlHeaderName) && !string.IsNullOrWhiteSpace(_options.EdgeControlHeaderValue))
                {
                    request.Headers.TryAddWithoutValidation(_options.EdgeControlHeaderName, _options.EdgeControlHeaderValue);
                }

                using var response = await _httpClient.SendAsync(request, ct);
                var body = await response.Content.ReadAsStringAsync(ct);
                if (response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.Accepted)
                {
                    _consecutiveFailures = 0;
                    _circuitOpenUntilUtc = null;
                    return EdgeProxyResult.FromAccepted(response.StatusCode, body);
                }

                if ((int)response.StatusCode >= 500 && attempt < 3)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(150 * attempt), ct);
                    continue;
                }

                RegisterFailure();
                return EdgeProxyResult.FromRejected(response.StatusCode, body);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Edge calibration 3D command {Command} failed on attempt {Attempt}", normalized, attempt);
                if (attempt < 3)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(150 * attempt), ct);
                    continue;
                }

                RegisterFailure();
                return EdgeProxyResult.FromRejected(HttpStatusCode.BadGateway, ex.Message);
            }
        }

        RegisterFailure();
        return EdgeProxyResult.FromRejected(HttpStatusCode.BadGateway, "Edge calibration 3D command failed after retries.");
    }


    public async Task<EdgeProxyResult> SendCalibration3DBaselineCaptureAsync(string requestedBy, string? reason, string deviceKey, int? requiredSampleCount, CancellationToken ct)
    {
        if (!IndustrialDeviceKeys.Rulers.Contains(deviceKey))
        {
            return EdgeProxyResult.FromRejected(HttpStatusCode.BadRequest, $"Belt baseline capture is supported only for Ruler devices. DeviceKey='{deviceKey}'.");
        }

        if (_circuitOpenUntilUtc is { } openUntil && openUntil > DateTime.UtcNow)
        {
            return EdgeProxyResult.FromRejected(HttpStatusCode.ServiceUnavailable, "Edge circuit breaker is open after repeated failures.");
        }

        var payload = new EdgeCalibration3DBaselineControlRequestDto(
            RequestedBy: requestedBy,
            Reason: string.IsNullOrWhiteSpace(reason) ? "Admin requested calibrated empty-belt baseline capture" : reason,
            DeviceKey: deviceKey,
            RequiredSampleCount: requiredSampleCount);

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "api/edge/calibration-3d/baseline/capture")
            {
                Content = JsonContent.Create(payload)
            };

            if (!string.IsNullOrWhiteSpace(_options.EdgeControlHeaderName) && !string.IsNullOrWhiteSpace(_options.EdgeControlHeaderValue))
            {
                request.Headers.TryAddWithoutValidation(_options.EdgeControlHeaderName, _options.EdgeControlHeaderValue);
            }

            using var response = await _httpClient.SendAsync(request, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            if (response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.Accepted)
            {
                _consecutiveFailures = 0;
                _circuitOpenUntilUtc = null;
                return EdgeProxyResult.FromAccepted(response.StatusCode, body);
            }

            RegisterFailure();
            return EdgeProxyResult.FromRejected(response.StatusCode, body);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Edge calibration 3D belt baseline capture failed for {DeviceKey}", deviceKey);
            RegisterFailure();
            return EdgeProxyResult.FromRejected(HttpStatusCode.BadGateway, ex.Message);
        }
    }

    private void RegisterFailure()
    {
        _consecutiveFailures++;
        if (_consecutiveFailures >= 3)
        {
            _circuitOpenUntilUtc = DateTime.UtcNow.AddSeconds(30);
        }
    }
}

public sealed record EdgeControlRequestDto(string RequestedBy, string Reason, string? DeviceKey);

public sealed record EdgeCalibration3DControlRequestDto(string RequestedBy, string Reason, string? DeviceKey);

public sealed record EdgeCalibration3DBaselineControlRequestDto(string RequestedBy, string Reason, string DeviceKey, int? RequiredSampleCount);

public sealed record EdgeProxyResult(bool Accepted, HttpStatusCode StatusCode, string Body)
{
    public static EdgeProxyResult FromAccepted(HttpStatusCode statusCode, string body) => new(true, statusCode, body);
    public static EdgeProxyResult FromRejected(HttpStatusCode statusCode, string body) => new(false, statusCode, body);
}

public sealed record EdgeCommandResult(bool Accepted, string DeviceKey, string Command, string Message)
{
    public static EdgeCommandResult FromAccepted(string deviceKey, string command, string message) => new(true, deviceKey, command, message);
    public static EdgeCommandResult FromRejected(string deviceKey, string command, string message) => new(false, deviceKey, command, message);
}
