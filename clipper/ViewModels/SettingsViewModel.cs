using clipper.Data;
using clipper.Models;
using clipper.Services;

namespace clipper.ViewModels;

internal sealed class SettingsViewModel(LlmSettings settings, Func<LlmSettings, string?> save,
    ITextGenerator generator, IModelSource models, bool requiresRecovery = false)
{
    public LlmSettings Draft { get; } = SettingsStore.Copy(settings);
    public string HelpText => requiresRecovery
        ? "Настройки не читаются. «Сохранить» создаст резервную копию исходного файла и запишет новые настройки. «Отмена» оставит файл как есть."
        : "Без API-ключа используются локальные реплики.";
    public IReadOnlyList<CharacterPersona> Characters => CharacterPromptLibrary.All;
    public LlmProvider[] Providers { get; } = Enum.GetValues<LlmProvider>();

    public string? Validate()
    {
        if (string.IsNullOrWhiteSpace(Draft.ActiveProvider.Model) || string.IsNullOrWhiteSpace(Draft.Language)
            || string.IsNullOrWhiteSpace(Draft.SystemPrompt) || Draft.Prompts.Values.Any(string.IsNullOrWhiteSpace)
            || Draft.CharacterPrompts.Values.Any(string.IsNullOrWhiteSpace))
            return "Укажите модель, язык и заполните все промпты.";
        if (Draft.ActiveProvider.ApiKey.Any(c => c <= 32 || c > 126))
            return "API-ключ содержит недопустимые символы.";
        if (Draft.Provider == LlmProvider.Anthropic
            && Draft.ActiveProvider.WorkspaceId.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_' && c != '-'))
            return "Workspace ID содержит недопустимые символы.";
        return null;
    }

    public string? Save() => Validate() ?? save(Draft);

    public Task<string[]> LoadModelsAsync(LlmSettings snapshot, CancellationToken token) =>
        models.ListModelsAsync(snapshot, token);

    public Task<string> TestAsync(LlmSettings snapshot, CancellationToken token)
    {
        var prompt = PromptLibrary.Build(snapshot, SpeechEvent.Greeting);
        return generator.GenerateAsync(snapshot, prompt.System, prompt.User, token);
    }
}
