using Bakery.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bakery.Api.Controllers;

[ApiController]
[Route("acquisition")]
[Authorize]
public class AcquisitionController : ControllerBase
{
    private readonly AcquisitionSourceCatalog _catalog;

    public AcquisitionController(AcquisitionSourceCatalog catalog)
    {
        _catalog = catalog;
    }

    [HttpGet("sources")]
    public IActionResult Sources()
    {
        var activeSource = _catalog.ActiveSource()?.Descriptor.SourceId;
        return Ok(new
        {
            activeSource,
            implemented = _catalog.ListSources(),
            planned = FutureIndustrialAcquisitionDescriptors.PlannedAdapters
        });
    }

    [HttpGet("health")]
    public IActionResult Health()
    {
        var activeSource = _catalog.ActiveSource()?.Descriptor.SourceId;
        return Ok(new
        {
            activeSource,
            sources = _catalog.GetHealthSnapshot()
        });
    }

    [HttpGet("sources/{sourceId}/health")]
    public IActionResult SourceHealth(string sourceId)
    {
        var source = _catalog.Find(sourceId);
        if (source is null) return NotFound(new { error = "Acquisition source not found", sourceId });
        return Ok(source.GetHealth());
    }
}
