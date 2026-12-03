using System.Security.Claims;
using Bakery.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bakery.Api.Controllers;

[ApiController]
[Route("acquisition/pilot-readiness")]
[Authorize(Policy = "OperatorOrAdmin")]
public class IndustrialAcquisitionPilotReadinessController : ControllerBase
{
    private readonly IndustrialAcquisitionPilotReadinessService _readiness;

    public IndustrialAcquisitionPilotReadinessController(IndustrialAcquisitionPilotReadinessService readiness)
    {
        _readiness = readiness;
    }

    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] Guid? runId, CancellationToken ct)
    {
        return Ok(await _readiness.GetReadinessAsync(runId, ct));
    }

    [HttpPost("evidence")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> RecordEvidence([FromBody] IndustrialSatEvidenceRequest request, CancellationToken ct)
    {
        try
        {
            var user = User.FindFirstValue("email") ?? User.Identity?.Name ?? "unknown";
            var evidence = await _readiness.RecordEvidenceAsync(request, user, ct);
            return Created($"/acquisition/pilot-readiness/evidence/{evidence.Id}", evidence);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }
}
