using Bakery.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bakery.Api.Controllers;

[ApiController]
[Route("acquisition/market-readiness")]
[Authorize(Policy = "OperatorOrAdmin")]
public class IndustrialAcquisitionMarketReadinessController : ControllerBase
{
    private readonly IndustrialAcquisitionMarketReadinessService _readiness;

    public IndustrialAcquisitionMarketReadinessController(IndustrialAcquisitionMarketReadinessService readiness)
    {
        _readiness = readiness;
    }

    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] Guid? runId, CancellationToken ct)
    {
        return Ok(await _readiness.GetReadinessAsync(runId, ct));
    }
}
