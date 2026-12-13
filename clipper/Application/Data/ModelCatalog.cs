using clipper.Models;

namespace clipper.Data;

public sealed record ProviderInfo(string Id, string KeyUrl, IReadOnlyList<string> Models,
    bool SupportsWorkspace = false)
{
    public string Recommended => Models[0];
}

public sealed class ModelCatalog
{
    private readonly Dictionary<string, ProviderInfo> entries = new(StringComparer.OrdinalIgnoreCase);
    public IReadOnlyList<string> Ids { get; }
    public ProviderInfo this[string id] => entries[id];

    public ModelCatalog(IEnumerable<ProviderInfo> providers)
    {
        foreach (var info in providers)
        {
            if (string.IsNullOrWhiteSpace(info.Id) || info.Id != info.Id.Trim() ||
                info.Models.Count == 0 || info.Models.Any(string.IsNullOrWhiteSpace) ||
                !Uri.TryCreate(info.KeyUrl, UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps)
                throw new ArgumentException("Invalid provider metadata.", nameof(providers));
            if (!entries.TryAdd(info.Id, info with { Models = Array.AsReadOnly(info.Models.ToArray()) }))
                throw new ArgumentException($"Duplicate provider ID: {info.Id}", nameof(providers));
        }
        if (entries.Count == 0) throw new ArgumentException("No providers registered.", nameof(providers));
        Ids = Array.AsReadOnly(entries.Keys.ToArray());
    }

    public LlmSettings CreateSettings()
    {
        var settings = new LlmSettings();
        settings.Normalize(this);
        return settings;
    }
}
