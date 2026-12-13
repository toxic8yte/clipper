using clipper.Models;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace clipper.Services;

public interface ISettingsStore
{
    string? LoadError { get; }
    bool HasSavedSettings { get; }
    LlmSettings Load();
    void Save(LlmSettings settings);
}

public sealed class SettingsStore : ISettingsStore
{
    private readonly string path;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        IgnoreReadOnlyProperties = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public string? LoadError { get; private set; }
    public bool HasSavedSettings => File.Exists(path);

    public SettingsStore(string? path = null)
    {
        this.path = path ?? Path.Combine(Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData), "ClipperAI", "settings.dat");
    }

    public LlmSettings Load()
    {
        LoadError = null;
        try
        {
            byte[] data = ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser);
            try
            {
                var settings = JsonSerializer.Deserialize<LlmSettings>(data, JsonOptions)
                    ?? throw new JsonException("Missing settings");
                settings.Normalize();
                return settings;
            }
            finally { CryptographicOperations.ZeroMemory(data); }
        }
        catch (FileNotFoundException) { return new(); }
        catch (DirectoryNotFoundException) { return new(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException or JsonException)
        {
            LoadError = "Не удалось прочитать настройки. Откройте «Настройки LLM и промпты…».";
            return new();
        }
    }

    public void Save(LlmSettings settings)
    {
        byte[] data = JsonSerializer.SerializeToUtf8Bytes(settings, JsonOptions);
        byte[] encrypted;
        try { encrypted = ProtectedData.Protect(data, null, DataProtectionScope.CurrentUser); }
        finally { CryptographicOperations.ZeroMemory(data); }
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temporary, encrypted);
            if (LoadError != null && File.Exists(path))
                File.Replace(temporary, path, path + "." + Guid.NewGuid().ToString("N") + ".bak");
            else
                File.Move(temporary, path, overwrite: LoadError == null);
            LoadError = null;
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    public static LlmSettings Copy(LlmSettings settings) => JsonSerializer.Deserialize<LlmSettings>(
        JsonSerializer.Serialize(settings, JsonOptions), JsonOptions)!;
}
