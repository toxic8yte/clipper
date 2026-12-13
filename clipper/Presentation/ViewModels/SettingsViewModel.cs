using clipper.Data;
using clipper.Models;
using clipper.Services;

namespace clipper.ViewModels;

public sealed class EventPrompt(SpeechEvent key, Dictionary<SpeechEvent, string> prompts) : ObservableObject
{
    public string Label => PromptLibrary.Label(key);
    public string Text
    {
        get => prompts[key];
        set { prompts[key] = value; Notify(); }
    }
    internal void Reset() => Text = PromptLibrary.Events[key];
}

public sealed class SettingsViewModel : ObservableObject, IDisposable
{
    private readonly Func<LlmSettings, string?> save;
    public LlmSettings Draft { get; }
    public ConnectionViewModel Connection { get; }
    public string HelpText { get; }
    public IReadOnlyList<CharacterPersona> Characters => CharacterPromptLibrary.All;
    public IReadOnlyList<EventPrompt> Events { get; }
    public Command ResetCharacter { get; }
    public Command ResetPrompts { get; }
    public Command TestConnection { get; }
    public Command SaveSettings { get; }
    public event Action? Saved;

    public SettingsViewModel(LlmSettings settings, Func<LlmSettings, string?> save,
        ITextGenerator generator, IModelSource models, ModelCatalog catalog, bool requiresRecovery = false)
    {
        this.save = save;
        Draft = settings.Copy();
        Connection = new(Draft, catalog, models, generator);
        HelpText = requiresRecovery
            ? "Настройки не читаются. «Сохранить» создаст резервную копию исходного файла и запишет новые настройки. «Отмена» оставит файл как есть."
            : "Без API-ключа используются локальные реплики.";
        Events = Enum.GetValues<SpeechEvent>().Select(key => new EventPrompt(key, Draft.Prompts)).ToArray();
        ResetCharacter = new(() => CharacterPrompt = CharacterPromptLibrary.For(CharacterId).Prompt);
        ResetPrompts = new(() =>
        {
            SystemPrompt = PromptLibrary.SystemPrompt;
            foreach (var item in Events) item.Reset();
        });
        TestConnection = new(async () =>
        {
            if (Validate() is { } error) Connection.Status = error;
            else await Connection.TestAsync();
        });
        SaveSettings = new(() =>
        {
            if (Save() is { } error) Connection.Status = error;
            else Saved?.Invoke();
        });
    }

    public string SystemPrompt
    {
        get => Draft.SystemPrompt;
        set { Draft.SystemPrompt = value; Notify(); }
    }
    public string CharacterId
    {
        get => Draft.ArchetypeId;
        set
        {
            if (value == CharacterId || !CharacterPromptLibrary.Contains(value)) return;
            Draft.ArchetypeId = value;
            Notify();
            Notify(nameof(CharacterPrompt));
            Notify(nameof(Behavior));
        }
    }
    public string CharacterPrompt
    {
        get => Draft.CharacterPrompts[CharacterId];
        set { Draft.CharacterPrompts[CharacterId] = value; Notify(); }
    }
    public string Behavior => CharacterId switch
    {
        "goth" => "Готичка не начинает разговор сама. Отвечает на клик и команды меню.",
        "gopnique" => "Общительный персонаж с более частыми реакциями. Общий лимит API-запросов сохраняется.",
        "metalcore" => "Автоматически просыпается при активности в FL Studio. Клик по персонажу будит его всегда.",
        _ => $"{CharacterPromptLibrary.For(CharacterId).DisplayName} — обычная частота реакций."
    };

    private string? Validate()
    {
        if (Draft.ProviderConfirmationRequired) return "Выберите провайдера LLM.";
        if (string.IsNullOrWhiteSpace(Connection.Model) || string.IsNullOrWhiteSpace(Draft.Language)
            || string.IsNullOrWhiteSpace(SystemPrompt) || Draft.Prompts.Values.Any(string.IsNullOrWhiteSpace)
            || Draft.CharacterPrompts.Values.Any(string.IsNullOrWhiteSpace))
            return "Укажите модель, язык и заполните все промпты.";
        if (Connection.ApiKey.Trim().Any(c => c <= 32 || c > 126))
            return "API-ключ содержит недопустимые символы.";
        if (Connection.Info.SupportsWorkspace
            && Connection.Workspace.Trim().Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_' && c != '-'))
            return "Workspace ID содержит недопустимые символы.";
        return null;
    }

    public string? Save()
    {
        if (Validate() is { } error) return error;
        var copy = Draft.Copy();
        foreach (var key in Connection.Providers)
        {
            var profile = copy.Providers[key];
            profile.ApiKey = profile.ApiKey.Trim();
            profile.Model = profile.Model.Trim();
            profile.WorkspaceId = profile.WorkspaceId.Trim();
        }
        copy.Language = copy.Language.Trim();
        copy.SystemPrompt = copy.SystemPrompt.Trim();
        foreach (var id in copy.CharacterPrompts.Keys) copy.CharacterPrompts[id] = copy.CharacterPrompts[id].Trim();
        foreach (var key in copy.Prompts.Keys) copy.Prompts[key] = copy.Prompts[key].Trim();
        return save(copy);
    }

    public void Dispose() => Connection.Dispose();
}
