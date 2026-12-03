using Bakery.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bakery.Api.Controllers;

[ApiController]
[Route("acquisition/ingest")]
public class AcquisitionIngestController : ControllerBase
{
    private readonly AcquisitionIngestWriter _writer;

    public AcquisitionIngestController(AcquisitionIngestWriter writer)
    {
        _writer = writer;
    }

    [HttpPost("batch")]
    [Authorize(Policy = "EdgeIngest")]
    public async Task<IActionResult> Batch([FromBody] IndustrialAcquisitionIngestRequest request, CancellationToken ct)
    {
        var result = await _writer.EnqueueAsync(request, ct);
        if (!result.Accepted)
        {
            return result.Retryable ? StatusCode(StatusCodes.Status503ServiceUnavailable, result) : BadRequest(result);
        }

        return Ok(result); // Accepted only after the database transaction has committed.
    }

    [HttpGet("status")]
    [Authorize(Policy = "OperatorOrAdmin")]
    public IActionResult Status()
    {
        return Ok(_writer.Snapshot());
    }
}
