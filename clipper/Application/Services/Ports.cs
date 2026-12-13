using clipper.Models;

namespace clipper.Services;

public interface IMicrophone
{
    Task<byte[]> RecordAsync(CancellationToken stop);
}

public interface ITranscriber
{
    bool Installed { get; }
    Task PrepareAsync(CancellationToken token);
    string Recognize(byte[] audio, CancellationToken token);
}

public interface IStyleStore
{
    string? LoadError => null;
    Personalization Load();
    bool TrySave(Personalization style);
}

public interface ISettingsStore
{
    string? LoadError { get; }
    bool HasSavedSettings { get; }
    LlmSettings Load();
    void Save(LlmSettings settings);
}
