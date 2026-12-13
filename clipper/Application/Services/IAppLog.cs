namespace clipper.Services;

// A closed vocabulary prevents accidental logging of exception messages, prompts or window titles.
public enum AppEvent
{
    Started, Stopped, UnhandledError, StartupFailed, SettingsLoadFailed, SettingsSaveFailed,
    StyleLoadFailed, StyleBackedUp, StyleSaveFailed, ProviderUnavailable, CharacterLoadFailed,
    ReactionsFallback, LlmFailed, ModelListFailed, DictationFailed, VoiceModelInstalled, VoiceModelRepaired,
    UpdatePreferencesFailed, UpdateCheck, UpdateCurrent, UpdateAvailable, UpdateCheckFailed,
    DownloadStarted, DownloadFailed, VerificationFailed, DownloadVerified, InstallerStarted, InstallerFailed
}

public interface IAppLog
{
    void Write(AppEvent code);
}
