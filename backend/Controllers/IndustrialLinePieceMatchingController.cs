using Bakery.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bakery.Api.Controllers;

[ApiController]
[Route("acquisition/line-piece-matching")]
[Authorize(Policy = "OperatorOrAdmin")]
public class IndustrialLinePieceMatchingController : ControllerBase
{
    private readonly LinePieceIdentityMatcher _matcher;

    public IndustrialLinePieceMatchingController(LinePieceIdentityMatcher matcher)
    {
        _matcher = matcher;
    }

    [HttpPost("preview")]
    public async Task<IActionResult> Preview([FromBody] LinePieceMatchRequest request, CancellationToken ct)
    {
        if (request.Detections.Count == 0)
        {
            return BadRequest(new { error = "At least one detected piece candidate is required." });
        }

        var result = await _matcher.MatchAsync(request, ct);
        return Ok(result);
    }
}
