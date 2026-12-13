using Microsoft.Win32;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Threading;
using MessageBox = System.Windows.MessageBox;

namespace clipper.Services;

internal sealed class DesktopUpdates : IDisposable
{
    private readonly string root;
    private readonly IAppLog log;
    private readonly GitHubUpdates source;
    private readonly UpdatePreferences settings;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromHours(1) };
    private readonly CancellationTokenSource lifetime = new();
    private bool busy;
    private GitHubUpdates.Package? available;
    public bool Enabled => settings.Enabled;
    public event Action<string>? Notify;
    public event Action? ExitRequested;

    public DesktopUpdates(string root, IAppLog log, HttpClient http)
    {
        this.root = root;
        this.log = log;
        settings = new UpdatePreferences(Path.Combine(root, "updates.json"), TimeProvider.System, log);
        source = new GitHubUpdates(http, typeof(App).Assembly.GetName().Version!, DetectFormat());
        timer.Tick += async (_, _) => await CheckAsync(false);
    }

    private static PackageFormat DetectFormat()
    {
        string installed = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs", "Clipper");
        if (!Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory).Equals(installed, StringComparison.OrdinalIgnoreCase))
            return PackageFormat.Portable;
        try
        {
            return Registry.GetValue(@"HKEY_CURRENT_USER\Software\toxic8yte\Clipper", "Format", null) switch
            {
                "exe" => PackageFormat.Setup,
                "msi" => PackageFormat.Msi,
                _ => PackageFormat.Portable
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        { return PackageFormat.Portable; }
    }

    public void Start()
    {
        timer.Start();
        _ = CheckAsync(false);
    }

    public void Toggle()
    {
        if (!settings.SetEnabled(!Enabled))
            MessageBox.Show("Не удалось сохранить выбор. Он действует до закрытия приложения.", "Clipper");
        if (Enabled) _ = CheckAsync(false);
    }

    public async Task CheckAsync(bool manual)
    {
        if (!manual && !settings.Due) return;
        if (busy)
        {
            if (manual) MessageBox.Show("Проверка или загрузка уже идёт.", "Clipper");
            return;
        }
        busy = true;
        try
        {
            settings.MarkAttempt();
            log.Write(AppEvent.UpdateCheck);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            available = await source.CheckAsync(timeout.Token);
            if (lifetime.IsCancellationRequested) return;
            log.Write(available == null ? AppEvent.UpdateCurrent : AppEvent.UpdateAvailable);
            if (available == null)
            {
                if (manual) MessageBox.Show("У вас актуальная версия Скрепыша.", "Clipper");
            }
            else if (manual) await OfferAsync(available);
            else if (Enabled) Notify?.Invoke($"Доступен Скрепыш {available.Version}. Нажмите, чтобы посмотреть обновление.");
        }
        catch (Exception)
        {
            if (lifetime.IsCancellationRequested) return;
            log.Write(AppEvent.UpdateCheckFailed);
            if (manual) MessageBox.Show("Не удалось проверить релиз на GitHub. Попробуйте позже.", "Clipper");
        }
        finally { busy = false; }
    }

    public async Task OpenOfferAsync()
    {
        if (busy || available == null) return;
        busy = true;
        try { await OfferAsync(available); }
        finally { busy = false; }
    }

    private async Task OfferAsync(GitHubUpdates.Package package)
    {
        bool portable = package.Format == PackageFormat.Portable;
        string action = portable ? "После проверки откроется папка с ZIP. Распакуйте его в новую папку."
            : "После проверки Скрепыш закроется и запустится установщик. Сохраните нужные сообщения из чата.";
        if (MessageBox.Show($"Скачать {package.Name} ({package.Size / 1048576.0:F1} МБ) из GitHub Releases?\n\n{action}",
            "Обновление Скрепыша", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;

        string folder = Path.Combine(root, "Updates");
        var failure = AppEvent.DownloadFailed;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            timeout.CancelAfter(TimeSpan.FromMinutes(15));
            log.Write(AppEvent.DownloadStarted);
            Notify?.Invoke($"Загружаю Скрепыша {package.Version}…");
            string file = await source.DownloadAsync(package, folder, timeout.Token);
            timeout.Token.ThrowIfCancellationRequested();
            log.Write(AppEvent.DownloadVerified);
            if (portable)
            {
                OpenFolder(folder);
                return;
            }

            failure = AppEvent.InstallerFailed;
            string dictionary = Path.Combine(AppContext.BaseDirectory, "Data", "Reactions", "ru.json");
            if (File.Exists(dictionary))
            {
                string backup = Path.Combine(root, "Backups");
                Directory.CreateDirectory(backup);
                File.Copy(dictionary, Path.Combine(backup, $"ru-{DateTime.UtcNow:yyyyMMdd-HHmmss}.json"));
            }
            var start = package.Format == PackageFormat.Msi
                ? new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "msiexec.exe")) { ArgumentList = { "/i", file } }
                : new ProcessStartInfo(file);
            start.WorkingDirectory = folder;
            using var process = Process.Start(start) ?? throw new InvalidOperationException();
            log.Write(AppEvent.InstallerStarted);
            ExitRequested?.Invoke();
        }
        catch (Exception ex)
        {
            if (lifetime.IsCancellationRequested) return;
            log.Write(ex is InvalidDataException ? AppEvent.VerificationFailed : failure);
            MessageBox.Show(ex is InvalidDataException ? "Размер или SHA-256 не совпал. Обновление отменено."
                : "Обновление не удалось. Попробуйте ещё раз или скачайте выпуск на GitHub.", "Clipper");
        }
    }

    public void OpenLogs() => OpenFolder(Path.Combine(root, "Logs"));

    private static void OpenFolder(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception) { MessageBox.Show($"Не удалось открыть папку {folder}", "Clipper"); }
    }

    public void Dispose()
    {
        timer.Stop();
        lifetime.Cancel();
        lifetime.Dispose();
    }
}
