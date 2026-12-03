using System.Security.Claims;
using Bakery.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bakery.Api.Controllers;

[ApiController]
[Route("acquisition/devices")]
[Authorize(Policy = "OperatorOrAdmin")]
public class IndustrialDevicesController : ControllerBase
{
    private readonly IndustrialAcquisitionQueryService _queries;
    private readonly EdgeAcquisitionClient _edge;

    public IndustrialDevicesController(IndustrialAcquisitionQueryService queries, EdgeAcquisitionClient edge)
    {
        _queries = queries;
        _edge = edge;
    }

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        return Ok(await _queries.GetDevicesAsync(ct));
    }

    [HttpGet("{deviceKey}")]
    public async Task<IActionResult> Get(string deviceKey, CancellationToken ct)
    {
        var device = await _queries.GetDeviceAsync(deviceKey, ct);
        return device is null ? NotFound(new { error = "Industrial device not found", deviceKey }) : Ok(device);
    }

    [HttpGet("{deviceKey}/health")]
    public async Task<IActionResult> Health(string deviceKey, [FromQuery] int take = 50, CancellationToken ct = default)
    {
        if (!IndustrialDeviceKeys.All.Contains(deviceKey)) return NotFound(new { error = "Industrial device not found", deviceKey });
        return Ok(await _queries.GetDeviceHealthAsync(deviceKey, take, ct));
    }

    [HttpGet("{deviceKey}/config")]
    public async Task<IActionResult> Config(string deviceKey, [FromQuery] int take = 10, CancellationToken ct = default)
    {
        if (!IndustrialDeviceKeys.All.Contains(deviceKey)) return NotFound(new { error = "Industrial device not found", deviceKey });
        return Ok(await _queries.GetDeviceConfigAsync(deviceKey, take, ct));
    }

    [HttpPost("{deviceKey}/connect")]
    [Authorize(Policy = "AdminOnly")]
    public Task<IActionResult> Connect(string deviceKey, [FromBody] EdgeCommandRequest? request, CancellationToken ct) => Control(deviceKey, "connect", request, ct);

    [HttpPost("{deviceKey}/disconnect")]
    [Authorize(Policy = "AdminOnly")]
    public Task<IActionResult> Disconnect(string deviceKey, [FromBody] EdgeCommandRequest? request, CancellationToken ct) => Control(deviceKey, "disconnect", request, ct);

    [HttpPost("{deviceKey}/start")]
    [Authorize(Policy = "AdminOnly")]
    public Task<IActionResult> Start(string deviceKey, [FromBody] EdgeCommandRequest? request, CancellationToken ct) => Control(deviceKey, "start", request, ct);

    [HttpPost("{deviceKey}/stop")]
    [Authorize(Policy = "AdminOnly")]
    public Task<IActionResult> Stop(string deviceKey, [FromBody] EdgeCommandRequest? request, CancellationToken ct) => Control(deviceKey, "stop", request, ct);

    [HttpPost("{deviceKey}/apply-config")]
    [Authorize(Policy = "AdminOnly")]
    public Task<IActionResult> ApplyConfig(string deviceKey, [FromBody] EdgeCommandRequest? request, CancellationToken ct) => Control(deviceKey, "apply-config", request, ct);

    private async Task<IActionResult> Control(string deviceKey, string command, EdgeCommandRequest? request, CancellationToken ct)
    {
        var user = User.FindFirstValue("email") ?? User.Identity?.Name ?? "unknown";
        var result = await _edge.SendDeviceCommandAsync(deviceKey, command, user, request?.Reason, ct);
        if (!result.Accepted)
        {
            return StatusCode(StatusCodes.Status502BadGateway, result);
        }

        return Accepted(result);
    }
}

public sealed record EdgeCommandRequest(string? Reason);
