using clipper.Models;
using clipper.Data;
using System.Net;
using System.Net.Http;
using System.Text.Json;

namespace clipper.Services;

internal abstract partial class ProviderClient(HttpClient client) : ILlmProvider
{
    public abstract ProviderInfo Info { get; }
    protected HttpClient Client => client;
    protected abstract void Authenticate(HttpRequestMessage request, ProviderSettings profile);
    protected virtual void Validate(ProviderSettings profile) { }
    protected virtual Task<bool> TryResolveAsync(LlmException error, ProviderSettings profile, CancellationToken token)
        => Task.FromResult(false);
    protected virtual LlmException? ProviderError(HttpStatusCode status, string message) => null;

    private async Task<JsonDocument> SendJsonAsync(ProviderSettings profile,
        Func<HttpRequestMessage> createRequest, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(profile.ApiKey) || profile.ApiKey.Trim().Any(c => c <= 32 || c > 126))
            throw new LlmException("Укажите корректный API-ключ в настройках LLM.");
        Validate(profile);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(25));
        try
        {
            for (int attempt = 0; attempt < 2; attempt++)
            {
                using var request = createRequest();
                Authenticate(request, profile);
                using var response = await client.SendAsync(request, timeout.Token);
                if (response.IsSuccessStatusCode)
                    return JsonDocument.Parse(await response.Content.ReadAsStringAsync(timeout.Token));
                var error = await ReadApiErrorAsync(response, timeout.Token);
                if (attempt != 0 || !await TryResolveAsync(error, profile, timeout.Token)) throw error;
            }
            throw new LlmException("Не удалось подключиться к LLM.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        { throw new LlmException("LLM не ответила за 25 секунд. Повторите позже."); }
        catch (HttpRequestException)
        { throw new LlmException("Не удалось подключиться к LLM. Проверьте интернет."); }
        catch (JsonException)
        { throw new LlmException("Сервис LLM вернул некорректный ответ."); }
    }

    private async Task<LlmException> ReadApiErrorAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        // Classify provider errors without exposing raw messages, credentials, or request bodies.
        string message = "";
        string type = "";
        try
        {
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            if (json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty("error", out var error)
                && error.ValueKind == JsonValueKind.Object)
            {
                message = GetString(error, "message") ?? "";
                type = GetString(error, "type") ?? GetString(error, "status") ?? "";
            }
        }
        catch (JsonException) { }
        if (ProviderError(response.StatusCode, message) is { } providerError) return providerError;
        if ((response.StatusCode == HttpStatusCode.BadRequest || response.StatusCode == HttpStatusCode.PaymentRequired
                || response.StatusCode == HttpStatusCode.TooManyRequests)
            && (message.Contains("credit balance", StringComparison.OrdinalIgnoreCase)
                || message.Contains("billing", StringComparison.OrdinalIgnoreCase)
                || type == "insufficient_quota"))
            return new("Недостаточно средств или квоты API. Проверьте баланс API и биллинг провайдера; подписка на чат не заменяет API-кредиты.", "billing");
        return new(response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => "API-ключ не принят. Проверьте значение ключа и его срок действия.",
            HttpStatusCode.Forbidden => "Доступ API запрещён. Проверьте права ключа, workspace и доступ к модели.",
            HttpStatusCode.TooManyRequests => "Лимит API: проверьте квоту или повторите позже.",
            HttpStatusCode.BadRequest or HttpStatusCode.NotFound => "Модель или запрос недоступны. Обновите список моделей и проверьте выбранный ID.",
            _ => $"Сервис LLM временно недоступен (HTTP {(int)response.StatusCode})."
        });
    }

    protected static string? GetString(JsonElement element, string name) => element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
