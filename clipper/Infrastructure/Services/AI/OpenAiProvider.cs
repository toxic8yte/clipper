using clipper.Data;
using clipper.Models;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;

namespace clipper.Services;

internal sealed class OpenAiProvider(HttpClient client) : ProviderClient(client)
{
    public override ProviderInfo Info { get; } = new("OpenAI", "https://platform.openai.com/api-keys",
        ["gpt-6-luna", "gpt-6-sol", "gpt-6-astra"]);

    protected override void Authenticate(HttpRequestMessage request, ProviderSettings profile) =>
        request.Headers.Authorization = new("Bearer", profile.ApiKey.Trim());

    protected override string ModelsUrl(string? cursor) => "https://api.openai.com/v1/models";
    protected override bool AcceptsModel(string id) => id.StartsWith("gpt-", StringComparison.Ordinal)
        || id.StartsWith("chatgpt-", StringComparison.Ordinal)
        || (id.Length > 1 && id[0] == 'o' && char.IsAsciiDigit(id[1]));

    protected override HttpRequestMessage CreateRequest(ProviderSettings provider, string system, string user)
    {
        var body = new Dictionary<string, object>
        {
            ["model"] = provider.Model, ["instructions"] = system, ["input"] = user,
            ["max_output_tokens"] = provider.Model == "gpt-6-luna" || provider.Model == "gpt-6-sol" ? 256 : 1024,
            ["store"] = false
        };
        if (provider.Model == "gpt-6-luna" || provider.Model == "gpt-6-sol")
            body["reasoning"] = new { effort = "none" };
        else if (provider.Model == "gpt-6-astra")
            body["reasoning"] = new { effort = "low" };
        return new(HttpMethod.Post, "https://api.openai.com/v1/responses") { Content = JsonContent.Create(body) };
    }

    protected override IEnumerable<JsonElement> TextParts(JsonElement root) =>
        root.TryGetProperty("output", out var output)
            ? output.EnumerateArray().Where(item => IsType(item, "message"))
                .Where(item => item.TryGetProperty("content", out _))
                .SelectMany(item => item.GetProperty("content").EnumerateArray())
                .Where(item => IsType(item, "output_text")) : [];
}
