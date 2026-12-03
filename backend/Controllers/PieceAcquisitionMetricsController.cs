using Bakery.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bakery.Api.Controllers;

[ApiController]
[Authorize(Policy = "OperatorOrAdmin")]
public class PieceAcquisitionMetricsController : ControllerBase
{
    private readonly IndustrialAcquisitionQueryService _queries;

    public PieceAcquisitionMetricsController(IndustrialAcquisitionQueryService queries)
    {
        _queries = queries;
    }

    [HttpGet("pieces/{pieceUid}/acquisition-metrics")]
    public async Task<IActionResult> PieceMetrics(string pieceUid, [FromQuery] Guid? runId, CancellationToken ct)
    {
        return Ok(await _queries.GetPieceMetricsAsync(pieceUid, runId, ct));
    }

    [HttpGet("runs/{runId:guid}/acquisition-fidelity-summary")]
    public async Task<IActionResult> RunSummary(Guid runId, CancellationToken ct)
    {
        return Ok(await _queries.GetRunFidelitySummaryAsync(runId, ct));
    }
}
