using clipper.Data;
using clipper.Services;
using System.IO;
using System.Net.Http;
using System.Windows;

namespace clipper;

public partial class App : System.Windows.Application
{
    private readonly HttpClient http = new(new HttpClientHandler { AllowAutoRedirect = false });

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var llm = new LlmService(http);
        var styles = new StyleStore(Path.Combine(Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData), "Clipper", "style.json"));
        try
        {
            MainWindow = new MainWindow(new SettingsStore(), styles, llm, llm,
                new WaveMicrophone(), new VoskTranscriber(new VoiceModelStore()),
                new AppReactionService(ReactionLibrary.Load(), Random.Shared), TimeProvider.System,
                ActiveWindowService.GetActiveWindow, ArchetypeService.Load);
            MainWindow.Show();
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        {
            System.Windows.MessageBox.Show("Не удалось загрузить ресурсы Clipper. Проверьте папки Assets и Archetypes или переустановите приложение.", "Clipper");
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        http.Dispose();
        base.OnExit(e);
    }
}
