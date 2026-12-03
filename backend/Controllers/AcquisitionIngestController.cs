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
            return BadRequest(result);
        }

        return Accepted($"/acquisition/ingest/batches/{result.BatchId}", result);
    }

    [HttpGet("status")]
    [Authorize(Policy = "OperatorOrAdmin")]
    public IActionResult Status()
    {
        return Ok(_writer.Snapshot());
    }
}
