using clipper.Models;
using System.Net.Http;
using System.Text.Json;

namespace clipper.Services;

internal abstract partial class ProviderClient
{
    public async Task<string[]> ListModelsAsync(LlmSettings settings, CancellationToken cancellationToken = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(25));
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var cursors = new HashSet<string>(StringComparer.Ordinal);
        string? cursor = null;
        try
        {
            for (int page = 0; page < 100; page++)
            {
                string url = ModelsUrl(cursor);
                using var json = await SendJsonAsync(settings, () => new HttpRequestMessage(HttpMethod.Get, url), timeout.Token);
                var root = json.RootElement;
                string property = ModelsProperty;
                if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(property, out var models)
                    || models.ValueKind != JsonValueKind.Array)
                    throw new LlmException("Сервис вернул неожиданный формат списка моделей.");
                foreach (var model in models.EnumerateArray())
                {
                    string? id = ModelId(model);
                    if (id != null && AcceptsModel(id) && !Excluded.Any(part => id.Contains(part, StringComparison.OrdinalIgnoreCase)))
                        ids.Add(id);
                }
                cursor = NextPage(root);
                if (string.IsNullOrWhiteSpace(cursor)) return ids.Order(StringComparer.Ordinal).ToArray();
                if (!cursors.Add(cursor)) throw new LlmException("Сервис повторяет одну и ту же страницу моделей.");
            }
            throw new LlmException("Слишком много страниц моделей. Повторите загрузку позже.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        { throw new LlmException("Список моделей не загрузился за 25 секунд."); }
    }

    private static readonly string[] Excluded = ["audio", "realtime", "transcri", "-tts", "-image", "-live", "embedding"];
    protected abstract string ModelsUrl(string? cursor);
    protected abstract bool AcceptsModel(string id);
    protected virtual string ModelsProperty => "data";
    protected virtual string? ModelId(JsonElement model) => GetString(model, "id");
    protected virtual string? NextPage(JsonElement root) => null;
    protected abstract HttpRequestMessage CreateRequest(ProviderSettings provider, string system, string user);
    protected abstract IEnumerable<JsonElement> TextParts(JsonElement root);
    protected static bool IsType(JsonElement item, string type) => GetString(item, "type") == type;

    public async Task<string> CompleteAsync(LlmSettings settings, string system, string user, CancellationToken token)
    {
        using var json = await SendJsonAsync(settings, () => CreateRequest(settings.ActiveProvider, system, user), token);
        return string.Join(" ", TextParts(json.RootElement).Select(part => GetString(part, "text")).OfType<string>());
    }
}
