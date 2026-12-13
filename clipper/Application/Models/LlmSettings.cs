using clipper.Data;

namespace clipper.Models;

public enum SpeechEvent { Greeting, SaySomething, Poked, WakeUp, AppChanged, CurrentWindow }

public sealed class ProviderSettings
{
    public string ApiKey { get; set; } = "";
    public string Model { get; set; } = "";
    public string WorkspaceId { get; set; } = "";
}

public sealed class LlmSettings
{
    // Stable IDs match the string names persisted by 0.3.0.
    public string Provider { get; set; } = "";
    public Dictionary<string, ProviderSettings> Providers { get; set; } = new();
    public bool ProviderConfirmationRequired { get; set; }
    public string Language { get; set; } = "Russian";
    public bool ShareWindowContext { get; set; }
    public bool AutomaticReactions { get; set; }
    public string ArchetypeId { get; set; } = "default";
    public Dictionary<string, string> CharacterPrompts { get; set; } = CharacterPromptLibrary.Defaults();
    public string SystemPrompt { get; set; } = PromptLibrary.SystemPrompt;
    public Dictionary<SpeechEvent, string> Prompts { get; set; } = new(PromptLibrary.Events);

    public ProviderSettings ActiveProvider => Providers.TryGetValue(Provider, out var profile)
        ? profile : throw new InvalidOperationException("Create settings using the provider catalog before accessing the active profile.");
    public bool IsConfigured => !ProviderConfirmationRequired && Providers.TryGetValue(Provider, out var profile)
        && !string.IsNullOrWhiteSpace(profile.ApiKey) && !string.IsNullOrWhiteSpace(profile.Model);

    public LlmSettings Copy()
    {
        var copy = (LlmSettings)MemberwiseClone();
        copy.Providers = Providers.ToDictionary(entry => entry.Key, entry => new ProviderSettings
        {
            ApiKey = entry.Value.ApiKey, WorkspaceId = entry.Value.WorkspaceId, Model = entry.Value.Model
        });
        copy.Prompts = new(Prompts);
        copy.CharacterPrompts = new(CharacterPrompts);
        return copy;
    }

    public void Normalize(ModelCatalog catalog)
    {
        Providers ??= new();
        var match = catalog.Ids.FirstOrDefault(id => string.Equals(id, Provider, StringComparison.OrdinalIgnoreCase));
        if (match == null && (!string.IsNullOrEmpty(Provider) || Providers.Count > 0))
            ProviderConfirmationRequired = true;
        if (ProviderConfirmationRequired)
        {
            ShareWindowContext = false;
            AutomaticReactions = false;
        }
        Provider = match ?? catalog.Ids[0];
        foreach (var id in Providers.Keys.ToArray())
            if (Providers[id] == null) Providers.Remove(id);
        foreach (var id in catalog.Ids)
        {
            if (!Providers.TryGetValue(id, out var value)) Providers[id] = value = new();
            value.ApiKey ??= "";
            value.WorkspaceId ??= "";
            if (string.IsNullOrWhiteSpace(value.Model)) value.Model = catalog[id].Recommended;
        }
        if (string.IsNullOrWhiteSpace(Language)) Language = "Russian";
        if (string.IsNullOrWhiteSpace(SystemPrompt) || PromptLibrary.IsLegacyDefault(SystemPrompt, PromptLibrary.LegacySystemPrompt))
            SystemPrompt = PromptLibrary.SystemPrompt;
        if (!CharacterPromptLibrary.Contains(ArchetypeId)) ArchetypeId = "default";
        CharacterPrompts ??= new();
        foreach (var persona in CharacterPromptLibrary.All)
            if (!CharacterPrompts.TryGetValue(persona.Id, out var prompt) || string.IsNullOrWhiteSpace(prompt))
                CharacterPrompts[persona.Id] = persona.Prompt;
        Prompts ??= new();
        foreach (var entry in PromptLibrary.Events)
            if (!Prompts.TryGetValue(entry.Key, out var value) || string.IsNullOrWhiteSpace(value)
                || PromptLibrary.IsLegacyDefault(value, PromptLibrary.LegacyEvents[entry.Key]))
                Prompts[entry.Key] = entry.Value;
    }
}
