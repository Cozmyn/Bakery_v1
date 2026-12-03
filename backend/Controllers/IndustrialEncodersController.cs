using Bakery.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bakery.Api.Controllers;

[ApiController]
[Route("acquisition/encoders")]
[Authorize(Policy = "OperatorOrAdmin")]
public class IndustrialEncodersController : ControllerBase
{
    private readonly IndustrialAcquisitionQueryService _queries;

    public IndustrialEncodersController(IndustrialAcquisitionQueryService queries)
    {
        _queries = queries;
    }

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        return Ok(await _queries.GetEncodersAsync(ct));
    }

    [HttpGet("{encoderKey}/health")]
    public async Task<IActionResult> Health(string encoderKey, [FromQuery] int take = 50, CancellationToken ct = default)
    {
        var encoder = await _queries.GetEncoderAsync(encoderKey, ct);
        if (encoder is null) return NotFound(new { error = "Encoder not found", encoderKey });
        return Ok(await _queries.GetEncoderHealthAsync(encoderKey, take, ct));
    }
}
