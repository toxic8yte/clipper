using clipper.Models;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace clipper.Services;

public sealed class LlmException(string message, string? code = null) : Exception(message)
{
    public string? Code { get; } = code;
}

public interface ITextGenerator
{
    Task<string> GenerateAsync(LlmSettings settings, string system, string user,
        CancellationToken cancellationToken = default, bool chatMode = false);
}

public interface IModelSource
{
    Task<string[]> ListModelsAsync(LlmSettings settings, CancellationToken cancellationToken = default);
}

internal interface ILlmProvider : IModelSource
{
    Task<string> CompleteAsync(LlmSettings settings, string system, string user, CancellationToken token);
}

public sealed class LlmService : ITextGenerator, IModelSource
{
    private readonly IReadOnlyDictionary<LlmProvider, ILlmProvider> providers;

    public LlmService(HttpClient client) : this(new Dictionary<LlmProvider, ILlmProvider>
    {
        [LlmProvider.OpenAI] = new OpenAiProvider(client),
        [LlmProvider.Anthropic] = new AnthropicProvider(client),
        [LlmProvider.Gemini] = new GeminiProvider(client)
    }) { }

    internal LlmService(IReadOnlyDictionary<LlmProvider, ILlmProvider> providers) => this.providers = providers;

    private ILlmProvider For(LlmSettings settings) => providers.TryGetValue(settings.Provider, out var provider)
        ? provider : throw new LlmException("Выберите провайдера LLM в настройках.");

    public Task<string[]> ListModelsAsync(LlmSettings settings, CancellationToken cancellationToken = default) =>
        For(settings).ListModelsAsync(settings, cancellationToken);

    public async Task<string> GenerateAsync(LlmSettings settings, string system, string user,
        CancellationToken cancellationToken = default, bool chatMode = false)
    {
        if (!settings.IsConfigured)
            throw new LlmException("Добавьте API-ключ в настройках LLM.");

        try
        {
            string text = await For(settings).CompleteAsync(settings, system, user, cancellationToken);
            if (string.IsNullOrWhiteSpace(text))
                throw new LlmException("Модель не вернула текст. Попробуйте другую модель или промпт.");
            if (chatMode) return text.Trim();
            return BubbleText(text);
        }
        catch (JsonException)
        { throw new LlmException("Сервис LLM вернул некорректный ответ."); }
        catch (InvalidOperationException)
        { throw new LlmException("Сервис LLM вернул неожиданный формат ответа."); }
    }

    internal static string BubbleText(string text)
    {
        text = Regex.Replace(text, @"\s+", " ").Trim().Trim('"', '«', '»');
        if (text.Length > 180)
        {
            int end = char.IsHighSurrogate(text[176]) ? 176 : 177;
            text = text[..end].TrimEnd() + "…";
        }
        return text;
    }
}
