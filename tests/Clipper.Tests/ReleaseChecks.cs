using clipper.Data;
using clipper.Models;
using clipper.Services;
using clipper.ViewModels;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

internal static partial class Program
{
    private static async Task ReleaseChecks(string[] args)
    {
        var dir = Directory.CreateTempSubdirectory("clipper-04-");
        try
        {
            var clock = new TestClock();
            var log = new FileAppLog(dir.FullName, clock, 128);
            for (int i = 0; i < 20; i++) log.Write(AppEvent.LlmFailed);
            Check(dir.GetFiles("clipper.log*").Length == 3 && dir.GetFiles().All(f => f.Length <= 128),
                "Logs rotate within the limit and keep two previous files");
            new FileAppLog(Path.Combine(dir.FullName, "clipper.log"), clock).Write(AppEvent.Started);
            var styleFile = Path.Combine(dir.FullName, "style.json");
            var styles = new StyleStore(styleFile, log);
            foreach (var bad in new[] { "{broken-private", "{\"Profiles\":{\"x\":{\"Tone\":998}}}", "{\"Profiles\":null}" })
            {
                File.WriteAllText(styleFile, bad);
                var style = styles.Load();
                Check(styles.LoadError != null && File.ReadAllText(styleFile) == bad, "Style read preserves damaged bytes");
                Check(styles.TrySave(style) && styles.LoadError == null &&
                    dir.GetFiles("*.bak").Any(file => File.ReadAllText(file.FullName) == bad), "Saving keeps a style backup");
            }
            Check(styles.TrySave(new()) && dir.GetFiles("*.bak").Length == 3, "Healthy style saves do not create backups");
            var store = new SettingsStore(Catalog, Path.Combine(dir.FullName, "settings.dat"), log);
            var settings = Configured();
            settings.Provider = "Missing";
            settings.ShareWindowContext = settings.AutomaticReactions = true;
            store.Save(settings);
            settings = store.Load();
            Check(settings.ProviderConfirmationRequired && !settings.IsConfigured && !settings.ShareWindowContext &&
                !settings.AutomaticReactions, "Missing provider cannot fall through to a saved key");
            store.Save(settings);
            settings = store.Load();
            using var client = new HttpClient(new FakeHandler((_, _) => throw new Exception("Unexpected API call")));
            var llm = BuiltInProviders.Create(client, log);
            var draft = settings.Copy();
            using var editor = new ConnectionViewModel(draft, Catalog, llm, llm);
            await editor.StartAsync();
            await editor.TestAsync();
            Check(editor.Provider == "" && !draft.IsConfigured, "Reopening an unconfirmed profile does not make requests");
            try { await llm.ListModelsAsync(settings); throw new Exception("Expected blocked provider"); }
            catch (LlmException) { Check(true, "Model listing requires explicit provider selection"); }
            editor.Dispose();
            using var confirmed = new ConnectionViewModel(draft, Catalog, llm, llm);
            confirmed.Provider = "OpenAI";
            Check(draft.IsConfigured && !settings.IsConfigured && !draft.ShareWindowContext,
                "Choosing a provider reactivates only the draft with context off");
            Check(dir.GetFiles("clipper.log*").SelectMany(f => File.ReadLines(f.FullName))
                .All(line => line.Split(' ') is [var first, var last] && DateTimeOffset.TryParse(first, out _)
                && Enum.TryParse<AppEvent>(last, out _)), "Only timestamp and event code appear in the log");

            var low = new Personality { Profile = Profile.Bipolar };
            var now = clock.Now;
            Check(!low.Quiet(now) && low.Quiet(now.AddMinutes(30))
                && low.Delay(TimeSpan.FromSeconds(4), now) == TimeSpan.FromSeconds(3)
                && low.Delay(TimeSpan.FromSeconds(4), now.AddMinutes(30)) == TimeSpan.FromSeconds(8),
                "Personality follows injected time across the half hour");
            var local = new AppReactionService(ReactionFiles.Load(), new Random(1));
            var window = new ActiveWindowInfo { ProcessName = "a", Title = "private" };
            var coordinator = new ReactionCoordinator(local, clock, () => window);
            var ai = Configured();
            ai.ShareWindowContext = ai.AutomaticReactions = true;
            var count = 0;
            Task Poll() => coordinator.PollAsync(new(), new(ArchetypeFiles.Load("default")), new(), ai,
                _ => { count++; return Task.FromResult(true); });
            await Poll();
            Check(coordinator.LastWindow == window && count == 1, "Window context captured with consent");
            coordinator.Reset();
            Check(coordinator.LastWindow == null, "Reset forgets captured window titles");
            window = new ActiveWindowInfo { ProcessName = "b", Title = "other" };
            await Poll();
            Check(count == 1, "Switching characters keeps global AI cooldown");
            clock.Now += TimeSpan.FromSeconds(50);
            coordinator.Reset();
            window = new ActiveWindowInfo { ProcessName = "a", Title = "again" };
            await Poll();
            Check(count == 1, "Switching characters keeps per-process cooldown");
            ai.ShareWindowContext = false;
            await Poll();
            Check(coordinator.LastWindow == null, "Disabled window sharing drops previous AI context");

            await UpdateChecks(dir.FullName, log, clock);
            var voice = new VoiceModelStore(dir.FullName, _ => Task.FromResult(new byte[8]), log);
            Directory.CreateDirectory(Path.Combine(voice.Folder, "am"));
            string model = Path.Combine(voice.Folder, "am", "final.mdl");
            File.WriteAllText(model, "original");
            Check(!voice.Installed, "A partial voice model is not installed");
            try { await voice.EnsureAsync(default); throw new Exception("Bad archive accepted"); }
            catch (InvalidDataException) { Check(File.ReadAllText(model) == "original", "Bad archive leaves original intact"); }
            int index = Array.IndexOf(args, "--voice-archive");
            if (index >= 0)
            {
                int calls = 0;
                voice = new VoiceModelStore(dir.FullName, token => { calls++; return File.ReadAllBytesAsync(args[index + 1], token); }, log);
                await voice.EnsureAsync(default);
                Check(voice.Installed && dir.GetDirectories("*.bak").Length == 1, "Partial model replaced with verified copy");
                using (var stream = File.OpenWrite(model)) stream.WriteByte(0xff);
                await voice.EnsureAsync(default);
                await voice.EnsureAsync(default);
                Check(calls == 2 && dir.GetDirectories("*.bak").Length == 2, "Same-size corruption repaired and valid model reused");
            }
        }
        finally { dir.Delete(true); }
    }

    private static async Task UpdateChecks(string root, IAppLog log, TestClock clock)
    {
        string path = Path.Combine(root, "updates.json");
        var prefs = new UpdatePreferences(path, clock, log);
        Check(prefs.Due, "Automatic checks enabled on first launch");
        prefs.MarkAttempt();
        clock.Now += TimeSpan.FromHours(23);
        prefs = new UpdatePreferences(path, clock, log);
        Check(!prefs.Due, "Update schedule survives restart");
        clock.Now += TimeSpan.FromHours(1);
        Check(prefs.Due && prefs.SetEnabled(false) && !new UpdatePreferences(path, clock, log).Due,
            "Daily interval and persistent opt-out");
        File.WriteAllText(path, "bad");
        Check(!new UpdatePreferences(path, clock, log).Enabled, "Unreadable update preferences fail closed");

        const string payload = "verified";
        var digest = "sha256:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload)));
        string tag = "v0.5.0";
        bool prerelease = false, draft = false;
        string host = "release-assets.githubusercontent.com";
        string content = payload;
        string name = "";
        using var http = new HttpClient(new FakeHandler((request, _) =>
        {
            if (request.RequestUri!.Host == "api.github.com")
            {
                Check(request.RequestUri.AbsolutePath == "/repos/toxic8yte/clipper/releases/latest"
                    && request.Headers.UserAgent.Count > 0, "Pinned public release endpoint");
                return Task.FromResult(Response(JsonSerializer.Serialize(new
                {
                    tag_name = tag, prerelease, draft, assets = new[] { new { name, size = payload.Length,
                        digest, browser_download_url = "https://example.invalid/evil" } }
                })));
            }
            if (request.RequestUri.Host == "github.com")
            {
                Check(request.RequestUri.AbsolutePath == "/toxic8yte/clipper/releases/download/v0.5.0/" + name,
                    "Download URL built from trusted version and file name");
                var redirect = new HttpResponseMessage(HttpStatusCode.Found);
                redirect.Headers.Location = new Uri("https://" + host + "/asset");
                return Task.FromResult(redirect);
            }
            if (request.RequestUri.Host != "release-assets.githubusercontent.com")
                throw new Exception("Unsafe redirect followed");
            return Task.FromResult(Response(content));
        }));
        foreach (var (format, suffix) in new[] { (PackageFormat.Msi, ".msi"), (PackageFormat.Setup, "-setup.exe"),
            (PackageFormat.Portable, ".zip") })
        {
            name = "clipper-0.5.0-win-x64" + suffix;
            var updates = new GitHubUpdates(http, new Version(0, 4, 0, 0), format);
            var package = await updates.CheckAsync(default) ?? throw new Exception("Missing update");
            string target = await updates.DownloadAsync(package, root, default);
            Check(File.ReadAllText(target) == payload && Path.GetFileName(target) == name, "Verified " + suffix + " update");
            content = "unsecure";
            try { await updates.DownloadAsync(package, root, default); throw new Exception("Corrupt download accepted"); }
            catch (InvalidDataException)
            {
                Check(File.ReadAllText(target) == payload && !Directory.EnumerateFiles(root, "*.part").Any(),
                    "Failed checksum preserves verified package and cleans staging");
            }
            content = payload;
            host = "example.invalid";
            try { await updates.DownloadAsync(package, root, default); throw new Exception("Unsafe redirect accepted"); }
            catch (HttpRequestException) { Check(true, "Refuses unrelated hosts"); }
            host = "release-assets.githubusercontent.com";
        }
        var stable = new GitHubUpdates(http, new Version(0, 4, 0), PackageFormat.Portable);
        draft = true;
        Check(await stable.CheckAsync(default) == null, "Skip draft");
        draft = false;
        prerelease = true;
        Check(await stable.CheckAsync(default) == null, "Skip preview");
        prerelease = false;
        tag = "v0.4.0";
        Check(await stable.CheckAsync(default) == null, "Ignore current version");
        tag = "v0.3.0";
        Check(await stable.CheckAsync(default) == null, "Never downgrade");
        tag = "v0.5.0";
        digest = "";
        try { await stable.CheckAsync(default); throw new Exception("Missing digest accepted"); }
        catch (InvalidDataException) { Check(true, "Release must include SHA-256"); }
    }
}
