using Bakery.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Api.Services;

public sealed class LineIdentityService
{
    private readonly IConfiguration _configuration;
    private readonly AppDbContext _db;

    public LineIdentityService(IConfiguration configuration, AppDbContext db)
    {
        _configuration = configuration;
        _db = db;
    }

    public string DefaultLineId
    {
        get
        {
            var configured = _configuration.GetValue<string>("Advisor:DefaultLineId");
            var value = string.IsNullOrWhiteSpace(configured) ? "LINE-1" : configured.Trim();
            return value.Length > 80 ? value[..80] : value;
        }
    }

    public string Normalize(string? lineId)
    {
        var value = string.IsNullOrWhiteSpace(lineId) ? DefaultLineId : lineId.Trim();
        return value.Length > 80 ? value[..80] : value;
    }

    public async Task<string> ResolveForRunAsync(Guid runId, CancellationToken ct = default)
    {
        var lineId = await _db.Runs.AsNoTracking()
            .Where(x => x.Id == runId)
            .Select(x => x.LineId)
            .FirstOrDefaultAsync(ct);

        return Normalize(lineId);
    }
}
