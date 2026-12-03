using System.Security.Claims;
using Bakery.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Bakery.Api.Controllers;

[ApiController]
[Route("acquisition/calibration-3d")]
[Authorize(Policy = "AdminOnly")]
public class IndustrialCalibration3DController : ControllerBase
{
    private readonly EdgeAcquisitionClient _edge;

    public IndustrialCalibration3DController(EdgeAcquisitionClient edge)
    {
        _edge = edge;
    }

    [HttpGet]
    public Task<IActionResult> State(CancellationToken ct) => ProxyGet("api/edge/calibration-3d", ct);

    [HttpGet("{deviceKey}/snapshot")]
    public async Task<IActionResult> Snapshot(string deviceKey, CancellationToken ct)
    {
        if (!IndustrialDeviceKeys.Rulers.Contains(deviceKey))
        {
            return NotFound(new { error = "3D calibration preview is supported only for P1_RULER, P2_RULER and P3_RULER.", deviceKey });
        }

        return await ProxyGet($"api/edge/calibration-3d/{Uri.EscapeDataString(deviceKey)}/snapshot", ct);
    }

    [HttpGet("baselines")]
    public Task<IActionResult> Baselines(CancellationToken ct) => ProxyGet("api/edge/calibration-3d/baselines", ct);

    [HttpGet("{deviceKey}/baseline")]
    public async Task<IActionResult> Baseline(string deviceKey, CancellationToken ct)
    {
        if (!IndustrialDeviceKeys.Rulers.Contains(deviceKey))
        {
            return NotFound(new { error = "Belt baseline calibration is supported only for P1_RULER, P2_RULER and P3_RULER.", deviceKey });
        }

        return await ProxyGet($"api/edge/calibration-3d/{Uri.EscapeDataString(deviceKey)}/baseline", ct);
    }

    [HttpPost("enable")]
    [EnableRateLimiting("CalibrationCommands")]
    public Task<IActionResult> Enable([FromBody] Calibration3DCommandRequest? request, CancellationToken ct) => ProxyCommand("enable", request, null, ct);

    [HttpPost("disable")]
    [EnableRateLimiting("CalibrationCommands")]
    public Task<IActionResult> Disable([FromBody] Calibration3DCommandRequest? request, CancellationToken ct) => ProxyCommand("disable", request, null, ct);

    [HttpPost("pause")]
    [EnableRateLimiting("CalibrationCommands")]
    public Task<IActionResult> Pause([FromBody] Calibration3DCommandRequest? request, CancellationToken ct) => ProxyCommand("pause", request, null, ct);

    [HttpPost("resume")]
    [EnableRateLimiting("CalibrationCommands")]
    public Task<IActionResult> Resume([FromBody] Calibration3DCommandRequest? request, CancellationToken ct) => ProxyCommand("resume", request, null, ct);

    [HttpPost("request-next-line")]
    [EnableRateLimiting("CalibrationCommands")]
    public Task<IActionResult> RequestNextLine([FromBody] Calibration3DCommandRequest? request, CancellationToken ct) => ProxyCommand("request-next-line", request, request?.DeviceKey, ct);

    [HttpPost("baseline/capture")]
    [EnableRateLimiting("CalibrationCommands")]
    public async Task<IActionResult> CaptureBaseline([FromBody] Calibration3DBaselineCommandRequest? request, CancellationToken ct)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.DeviceKey) || !IndustrialDeviceKeys.Rulers.Contains(request.DeviceKey))
        {
            return BadRequest(new { error = "A valid Ruler DeviceKey is required for belt baseline capture." });
        }

        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length < 8)
        {
            return BadRequest(new { error = "A clear audit reason of at least 8 characters is required for every 3D calibration command." });
        }

        var user = User.FindFirstValue("email") ?? User.Identity?.Name ?? "unknown";
        var result = await _edge.SendCalibration3DBaselineCaptureAsync(user, request.Reason, request.DeviceKey, request.RequiredSampleCount, ct);
        if (!result.Accepted)
        {
            return StatusCode(StatusCodes.Status502BadGateway, new { error = "Edge belt baseline capture command failed", statusCode = (int)result.StatusCode, detail = result.Body });
        }

        return Content(result.Body, "application/json");
    }

    private async Task<IActionResult> ProxyGet(string edgeRoute, CancellationToken ct)
    {
        var result = await _edge.GetEdgeJsonAsync(edgeRoute, ct);
        if (!result.Accepted)
        {
            return StatusCode(StatusCodes.Status502BadGateway, new { error = "Edge calibration 3D endpoint failed", statusCode = (int)result.StatusCode, detail = result.Body });
        }

        return Content(result.Body, "application/json");
    }

    private async Task<IActionResult> ProxyCommand(string command, Calibration3DCommandRequest? request, string? deviceKey, CancellationToken ct)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length < 8)
        {
            return BadRequest(new { error = "A clear audit reason of at least 8 characters is required for every 3D calibration command." });
        }

        var user = User.FindFirstValue("email") ?? User.Identity?.Name ?? "unknown";
        var result = await _edge.SendCalibration3DCommandAsync(command, user, request.Reason, deviceKey, ct);
        if (!result.Accepted)
        {
            return StatusCode(StatusCodes.Status502BadGateway, new { error = "Edge calibration 3D command failed", statusCode = (int)result.StatusCode, detail = result.Body });
        }

        return Content(result.Body, "application/json");
    }
}

public sealed record Calibration3DCommandRequest(string? Reason, string? DeviceKey);

public sealed record Calibration3DBaselineCommandRequest(string? Reason, string DeviceKey, int? RequiredSampleCount);
