using Microsoft.Extensions.Options;

namespace Bakery.Api.Services;

public sealed class AcquisitionSourceCatalog
{
    private readonly IReadOnlyDictionary<string, IAcquisitionSource> _sources;
    private readonly IOptions<AcquisitionOptions> _options;

    public AcquisitionSourceCatalog(IEnumerable<IAcquisitionSource> sources, IOptions<AcquisitionOptions> options)
    {
        _sources = sources.ToDictionary(x => x.Descriptor.SourceId, StringComparer.OrdinalIgnoreCase);
        _options = options;
    }

    public IReadOnlyList<AcquisitionSourceDescriptor> ListSources()
    {
        return _sources.Values
            .Select(x => x.Descriptor)
            .OrderBy(x => x.SourceId, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public IReadOnlyList<AcquisitionSourceHealth> GetHealthSnapshot()
    {
        return _sources.Values
            .Select(x => x.GetHealth())
            .OrderBy(x => x.SourceId, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public IAcquisitionSource? Find(string sourceId)
    {
        if (string.IsNullOrWhiteSpace(sourceId)) return null;
        return _sources.TryGetValue(sourceId, out var source) ? source : null;
    }

    public IAcquisitionSource? ActiveSource()
    {
        return Find(_options.Value.ActiveSourceId);
    }
}
