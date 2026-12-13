using System.IO;
using System.Text.Json;

namespace clipper.Services;

internal sealed class StyleStore(string file)
{
    public Personalization Load()
    {
        try
        {
            var data = JsonSerializer.Deserialize<Personalization>(File.ReadAllText(file));
            if (data?.Profiles != null && !string.IsNullOrEmpty(data.Character)) return data;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
        return new();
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
                File.Move(temp, file, overwrite: true);
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}
