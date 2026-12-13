using clipper.Data;
using clipper.Models;
using System.IO;
using System.Security.Cryptography;

namespace clipper.Services;

// A prepared view contains only decoded resources. Commit it after persistence succeeds.
internal sealed class CharacterSelection(ISettingsStore store, Personalization style,
    Func<ArchetypeDefinition, Action> prepare, Func<string, ArchetypeDefinition> load)
{
    public LlmSettings Settings { get; private set; } = new();
    public ArchetypeService Character { get; private set; } = null!;
    public string? Warning { get; private set; }
    public bool RequiresRecovery => store.LoadError != null;

    public void Initialize()
    {
        Settings = store.Load();
        if (store.LoadError == null && !store.HasSavedSettings && CharacterPromptLibrary.Contains(style.Character))
            Settings.ArchetypeId = style.Character;

        Warning = store.LoadError;
        var preferred = Settings.ArchetypeId;
        foreach (var id in CharacterPromptLibrary.All.Select(c => c.Id).Prepend(preferred).Distinct())
        {
            if (!TryPrepare(id, out var show)) continue;
            if (id != preferred)
                Warning ??= "Не удалось загрузить персонажа. Выбран запасной образ. Проверьте файлы приложения.";
            Settings.ArchetypeId = id;
            show();
            return;
        }
        throw new InvalidDataException("Не найдено доступных персонажей. Проверьте папки Assets и Archetypes.");
    }

    private bool TryPrepare(string id, out Action show)
    {
        show = null!;
        if (!CharacterPromptLibrary.Contains(id)) return false;
        try
        {
            var definition = load(id);
            var apply = prepare(definition);
            show = () =>
            {
                apply();
                Character = new ArchetypeService(definition);
                style.Character = id;
            };
            return true;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
            or System.Text.Json.JsonException or FormatException or ArgumentException or NotSupportedException
            or InvalidOperationException or OverflowException or System.Runtime.InteropServices.COMException)
        {
            return false;
        }
    }

    public string? Select(string id)
    {
        if (store.LoadError != null) return store.LoadError;
        var next = SettingsStore.Copy(Settings);
        next.ArchetypeId = id;
        return Save(next);
    }

    // Only the explicit Save button can replace unreadable settings after a backup.
    public string? Save(LlmSettings next)
    {
        if (!TryPrepare(next.ArchetypeId, out var show))
            return "Не удалось загрузить персонажа. Проверьте файлы Assets и Archetypes.";
        try { store.Save(next); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
        {
            return "Не удалось сохранить настройки. Проверьте доступ к папке LocalAppData.";
        }
        Settings = next;
        Warning = null;
        show();
        return null;
    }
}
