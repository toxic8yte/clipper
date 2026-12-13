using clipper.Data;
using clipper.Models;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;

namespace clipper.Services;

internal sealed class GeminiProvider(HttpClient client) : ProviderClient(client)
{
    public override ProviderInfo Info { get; } = new("Gemini", "https://aistudio.google.com/api-keys",
        ["gemini-3.5-flash-lite", "gemini-3.8-flash", "gemini-3.1-pro-preview"]);

    protected override void Authenticate(HttpRequestMessage request, ProviderSettings profile) =>
        request.Headers.Add("x-goog-api-key", profile.ApiKey.Trim());

    protected override string ModelsUrl(string? cursor) => "https://generativelanguage.googleapis.com/v1beta/models?pageSize=1000"
        + (cursor == null ? "" : "&pageToken=" + Uri.EscapeDataString(cursor));
    protected override string ModelsProperty => "models";
    protected override bool AcceptsModel(string id) => id.StartsWith("gemini-", StringComparison.Ordinal);
    protected override string? NextPage(JsonElement root) => GetString(root, "nextPageToken");
    protected override string? ModelId(JsonElement model)
    {
        string? id = GetString(model, "name");
        if (id == null || !model.TryGetProperty("supportedGenerationMethods", out var methods)
            || methods.ValueKind != JsonValueKind.Array
            || !methods.EnumerateArray().Any(method => method.ValueKind == JsonValueKind.String && method.GetString() == "generateContent"))
            return null;
        return id.StartsWith("models/", StringComparison.Ordinal) ? id[7..] : id;
    }

    protected override HttpRequestMessage CreateRequest(ProviderSettings provider, string system, string user)
    {
        var config = new Dictionary<string, object>
        {
            ["maxOutputTokens"] = provider.Model == "gemini-3.5-flash-lite" ? 256 : 1024
        };
        if (provider.Model == "gemini-3.5-flash-lite")
            config["thinkingConfig"] = new { thinkingLevel = "MINIMAL" };
        else if (provider.Model == "gemini-3.8-flash" || provider.Model == "gemini-3.1-pro-preview")
            config["thinkingConfig"] = new { thinkingLevel = "LOW" };
        return new(HttpMethod.Post, "https://generativelanguage.googleapis.com/v1beta/models/"
            + Uri.EscapeDataString(provider.Model) + ":generateContent")
        {
            Content = JsonContent.Create(new
            {
                systemInstruction = new { parts = new[] { new { text = system } } },
                contents = new[] { new { role = "user", parts = new[] { new { text = user } } } },
                generationConfig = config
            })
        };
    }

    protected override IEnumerable<JsonElement> TextParts(JsonElement root) =>
        root.TryGetProperty("candidates", out var candidates) && candidates.GetArrayLength() > 0
            && candidates[0].TryGetProperty("content", out var candidate)
            && candidate.TryGetProperty("parts", out var parts)
            ? parts.EnumerateArray().Where(item => !item.TryGetProperty("thought", out var thought)
                || thought.ValueKind != JsonValueKind.True) : [];
}
