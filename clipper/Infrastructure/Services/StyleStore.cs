using System.Text.Json;

namespace clipper.Services;

public sealed class StyleStore(string file, IAppLog? log = null) : IStyleStore
{
    public string? LoadError { get; private set; }

    public Personalization Load()
    {
        LoadError = null;
        try
        {
            var data = JsonSerializer.Deserialize<Personalization>(File.ReadAllText(file));
            if (data?.Profiles == null || string.IsNullOrWhiteSpace(data.Character)
                || !Enum.IsDefined(data.Top) || !Enum.IsDefined(data.Head)
                || data.Profiles.Values.Any(p => p == null || !Enum.IsDefined(p.Profile) || !Enum.IsDefined(p.Tone)))
                throw new JsonException();
            return data;
        }
        catch (FileNotFoundException) { return new(); }
        catch (DirectoryNotFoundException) { return new(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            log?.Write(AppEvent.StyleLoadFailed);
            LoadError = "Не удалось прочитать стиль. При первом изменении сохраню копию старого файла.";
            return new();
        }
    }

    public bool TrySave(Personalization style)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
            var temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, JsonSerializer.Serialize(style));
                if (LoadError != null && File.Exists(file))
                {
                    File.Replace(temp, file, file + "." + Guid.NewGuid().ToString("N") + ".bak");
                    log?.Write(AppEvent.StyleBackedUp);
                }
                else File.Move(temp, file, overwrite: LoadError == null);
                LoadError = null;
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log?.Write(AppEvent.StyleSaveFailed);
            return false;
        }
    }
}
