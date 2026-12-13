using clipper.Data;
using clipper.Models;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;

namespace clipper.Services;

internal sealed class AnthropicProvider(HttpClient http) : ProviderClient(http)
{
    public override ProviderInfo Info { get; } = new("Anthropic", "https://platform.claude.com/settings/keys",
        ["claude-haiku-4-5", "claude-sonnet-5-5", "claude-opus-5-5"], SupportsWorkspace: true);

    protected override void Validate(ProviderSettings profile)
    {
        if (profile.WorkspaceId.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_' && c != '-'))
            throw new LlmException("Workspace ID содержит недопустимые символы.");
    }

    private static void AddKey(HttpRequestMessage request, ProviderSettings profile)
    {
        request.Headers.Add("x-api-key", profile.ApiKey.Trim());
        request.Headers.Add("anthropic-version", "2023-06-01");
    }

    protected override void Authenticate(HttpRequestMessage request, ProviderSettings profile)
    {
        AddKey(request, profile);
        if (!string.IsNullOrWhiteSpace(profile.WorkspaceId))
            request.Headers.Add("anthropic-workspace-id", profile.WorkspaceId.Trim());
    }

    protected override LlmException? ProviderError(System.Net.HttpStatusCode status, string message) =>
        status == System.Net.HttpStatusCode.BadRequest && message.Contains("anthropic-workspace-id", StringComparison.OrdinalIgnoreCase)
            ? new("Ключ Claude требует Workspace ID. Укажите его в настройках Anthropic.", "workspace_required") : null;

    protected override async Task<bool> TryResolveAsync(LlmException error, ProviderSettings profile, CancellationToken cancellationToken)
    {
        if (error.Code != "workspace_required" || !string.IsNullOrWhiteSpace(profile.WorkspaceId)) return false;
        using var request = new HttpRequestMessage(HttpMethod.Get,
            "https://api.anthropic.com/v1/organizations/workspaces?include_default=true&limit=100");
        AddKey(request, profile);
        using var response = await Client.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new LlmException("Ключ Claude требует Workspace ID. Укажите его в настройках Anthropic или используйте ключ конкретного workspace.", "workspace_required");
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        var root = json.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
            throw new LlmException("Не удалось определить workspace Claude. Укажите Workspace ID вручную.", "workspace_required");
        var ids = data.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.Object)
            .Where(item => !item.TryGetProperty("archived_at", out var archived)
                || archived.ValueKind == JsonValueKind.Null)
            .Select(item => GetString(item, "id")).Where(id => !string.IsNullOrWhiteSpace(id)).ToArray();
        bool more = root.TryGetProperty("has_more", out var hasMore) && hasMore.ValueKind == JsonValueKind.True;
        if (ids.Length != 1 || more)
            throw new LlmException("Ключ Claude требует выбора workspace. Укажите Workspace ID в настройках Anthropic.", "workspace_required");
        profile.WorkspaceId = ids[0]!;
        Validate(profile);
        return true;
    }

    protected override string ModelsUrl(string? cursor) => "https://api.anthropic.com/v1/models?limit=100"
        + (cursor == null ? "" : "&after_id=" + Uri.EscapeDataString(cursor));
    protected override bool AcceptsModel(string id) => id.StartsWith("claude-", StringComparison.Ordinal);

    protected override string? NextPage(JsonElement root)
    {
        if (!root.TryGetProperty("has_more", out var more) || more.ValueKind != JsonValueKind.True) return null;
        var cursor = GetString(root, "last_id");
        if (string.IsNullOrWhiteSpace(cursor)) throw new LlmException("Сервис вернул некорректную страницу моделей.");
        return cursor;
    }

    protected override HttpRequestMessage CreateRequest(ProviderSettings provider, string system, string user)
    {
        return new(HttpMethod.Post, "https://api.anthropic.com/v1/messages")
        {
            Content = JsonContent.Create(new { model = provider.Model, system, max_tokens = 256,
                messages = new[] { new { role = "user", content = user } } })
        };
    }

    protected override IEnumerable<JsonElement> TextParts(JsonElement root) =>
        root.TryGetProperty("content", out var content)
            ? content.EnumerateArray().Where(item => IsType(item, "text")) : [];
}
