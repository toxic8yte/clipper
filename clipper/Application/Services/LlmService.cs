using clipper.Models;
using clipper.Data;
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

public interface ILlmProvider
{
    ProviderInfo Info { get; }
    Task<string[]> ListModelsAsync(ProviderSettings profile, CancellationToken token);
    Task<string> CompleteAsync(ProviderSettings profile, string system, string user, CancellationToken token);
}

public sealed class LlmService : ITextGenerator, IModelSource
{
    private readonly IReadOnlyDictionary<string, ILlmProvider> providers;
    private readonly IAppLog? log;
    public ModelCatalog Catalog { get; }

    public LlmService(IEnumerable<ILlmProvider> registrations, IAppLog? log = null)
    {
        this.log = log;
        var clients = registrations.ToArray();
        Catalog = new ModelCatalog(clients.Select(p => p.Info));
        providers = clients.ToDictionary(p => p.Info.Id, StringComparer.OrdinalIgnoreCase);
    }

    private ILlmProvider For(LlmSettings settings) => !settings.ProviderConfirmationRequired && settings.Providers.ContainsKey(settings.Provider)
        && providers.TryGetValue(settings.Provider, out var provider)
        ? provider : throw new LlmException("Выберите провайдера LLM в настройках.");

    public async Task<string[]> ListModelsAsync(LlmSettings settings, CancellationToken cancellationToken = default)
    {
        if (!settings.Providers.TryGetValue(settings.Provider, out var profile) || string.IsNullOrWhiteSpace(profile.ApiKey))
            throw new LlmException("Добавьте API-ключ в настройках LLM.");
        try { return await For(settings).ListModelsAsync(profile, cancellationToken); }
        catch (LlmException) { log?.Write(AppEvent.ModelListFailed); throw; }
    }

    public async Task<string> GenerateAsync(LlmSettings settings, string system, string user,
        CancellationToken cancellationToken = default, bool chatMode = false)
    {
        if (!settings.IsConfigured)
            throw new LlmException("Добавьте API-ключ в настройках LLM.");

        try
        {
            string text = await For(settings).CompleteAsync(settings.ActiveProvider, system, user, cancellationToken);
            if (string.IsNullOrWhiteSpace(text))
                throw new LlmException("Модель не вернула текст. Попробуйте другую модель или промпт.");
            if (chatMode) return text.Trim();
            return SpeechBubble.Shorten(text);
        }
        catch (LlmException) { log?.Write(AppEvent.LlmFailed); throw; }
        catch (JsonException)
        { log?.Write(AppEvent.LlmFailed); throw new LlmException("Сервис LLM вернул некорректный ответ."); }
        catch (InvalidOperationException)
        { log?.Write(AppEvent.LlmFailed); throw new LlmException("Сервис LLM вернул неожиданный формат ответа."); }
    }
}

internal static class SpeechBubble
{
    internal static string Shorten(string text)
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
