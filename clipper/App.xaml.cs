using clipper.Data;
using clipper.Models;
using clipper.Services;
using clipper.ViewModels;
using System.IO;
using System.Net.Http;
using System.Windows;

namespace clipper;

public partial class App : System.Windows.Application
{
    private readonly HttpClient http = new(new HttpClientHandler { AllowAutoRedirect = false });

    private static readonly string Root = Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData), "Clipper");
    private readonly IAppLog log = new FileAppLog(Path.Combine(Root, "Logs"), TimeProvider.System);
    private DesktopUpdates? updates;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        log.Write(AppEvent.Started);
        DispatcherUnhandledException += (_, _) => log.Write(AppEvent.UnhandledError);
        var llm = BuiltInProviders.Create(http, log);
        var styles = new StyleStore(Path.Combine(Root, "style.json"), log);
        updates = new DesktopUpdates(Root, log, http);
        try
        {
            MainWindow = CreateMainWindow(new SettingsStore(llm.Catalog, log: log), styles, llm,
                new WaveMicrophone(), new VoskTranscriber(new VoiceModelStore(log: log)),
                new AppReactionService(ReactionFiles.Load(log: log), Random.Shared), TimeProvider.System,
                ActiveWindowService.GetActiveWindow, ArchetypeFiles.Load, IdleTime.Read, updates, log);
            MainWindow.Show();
            updates.Start();
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        {
            log.Write(AppEvent.StartupFailed);
            System.Windows.MessageBox.Show("Не удалось загрузить ресурсы Clipper. Проверьте папки Assets и Archetypes или переустановите приложение.", "Clipper");
            Shutdown(1);
        }
    }

    internal static MainWindow CreateMainWindow(ISettingsStore store, IStyleStore styles, LlmService llm,
        IMicrophone microphone, ITranscriber recognizer, AppReactionService local, TimeProvider clock,
        Func<ActiveWindowInfo> foreground, Func<string, ArchetypeDefinition> loadCharacter, Func<TimeSpan> idle,
        DesktopUpdates? updates = null, IAppLog? log = null)
    {
        var style = styles.Load();
        return new MainWindow((sprites, wardrobe) =>
        {
            Action Prepare(ArchetypeDefinition definition)
            {
                var draw = sprites.PrepareSprites(definition.Sprites);
                var dress = wardrobe.Prepare(definition.Id, style.Top, style.Head);
                return () => { draw(); dress(); };
            }
            var selection = new CharacterSelection(store, style, Prepare, loadCharacter, log);
            selection.Initialize(styles.LoadError);
            var dialogue = new DialogueService(selection, style, llm, local, clock);
            var session = new CompanionSession(selection, style, dialogue,
                new ReactionCoordinator(local, clock, foreground), new SleepService(idle));
            return new MainViewModel(session, styles, (top, head) => wardrobe.Prepare("default", top, head),
                () => new SettingsViewModel(selection.Settings, selection.Save, llm, llm, llm.Catalog, selection.RequiresRecovery),
                () => new ChatViewModel(new ChatSession(dialogue), () => selection.Settings.IsConfigured, new DictationSession(microphone, recognizer, log)));
        }, updates);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        updates?.Dispose();
        log.Write(AppEvent.Stopped);
        http.Dispose();
        base.OnExit(e);
    }
}
