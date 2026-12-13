using clipper;
using clipper.Data;
using clipper.Models;
using clipper.Services;
using clipper.ViewModels;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

internal static partial class Program
{
    private static SettingsWindow CreateSettings(LlmSettings settings, HttpClient client)
    {
        var llm = BuiltInProviders.Create(client);
        var window = new SettingsWindow(new SettingsViewModel(settings, _ => null, llm, llm, llm.Catalog));
        // Tests inspect controls before Show. Let bindings on inactive tabs run first.
        window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.DataBind);
        return window;
    }

    private static MainWindow CreateMain(SettingsStore store, HttpClient client, string folder,
        Func<string, ArchetypeDefinition> load)
    {
        var llm = BuiltInProviders.Create(client);
        return App.CreateMainWindow(store, new StyleStore(Path.Combine(folder, "style.json")), llm,
            new WaveMicrophone(), new VoskTranscriber(new VoiceModelStore()),
            new AppReactionService(ReactionFiles.Load(), new Random(42)), TimeProvider.System,
            () => new ActiveWindowInfo(), load, () => TimeSpan.Zero);
    }

    private sealed class TestStore : ISettingsStore
    {
        public string? LoadError => null;
        public bool HasSavedSettings => true;
        public bool Fail;
        private LlmSettings saved = Configured();
        public LlmSettings Load() => saved.Copy();
        public void Save(LlmSettings settings)
        {
            if (Fail) throw new IOException();
            saved = settings.Copy();
        }
    }

    private sealed class Generator : ITextGenerator
    {
        public string LastUser = "";
        public CancellationToken LastToken;
        public Task<string> Result = Task.FromResult("First answer");
        public Task<string> GenerateAsync(LlmSettings settings, string system, string user,
            CancellationToken cancellationToken = default, bool chatMode = false)
        {
            LastUser = user;
            LastToken = cancellationToken;
            return Result;
        }
    }

    private sealed class TestClock : TimeProvider
    {
        public DateTimeOffset Now = DateTimeOffset.UnixEpoch;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static async Task SessionChecks()
    {
        var state = new ClippyStateService();
        Check(!state.TryTransition(ClippyState.WakingUp) && state.CanReact, "Cannot wake an idle character");
        Check(state.TryTransition(ClippyState.Speaking) && state.CanBlink && !state.CanReact, "Speaking blocks automatic reactions");
        Check(state.TryTransition(ClippyState.Sleeping) && !state.CanBlink && !state.TryTransition(ClippyState.Speaking),
            "Sleeping blocks speech and blinking");
        Check(!state.TryTransition(ClippyState.Idle) && state.TryTransition(ClippyState.WakingUp)
            && state.TryTransition(ClippyState.Idle), "Wake transition is mandatory");

        var store = new TestStore();
        var style = new Personalization();
        var selected = new CharacterSelection(store, style, _ => () => { }, ArchetypeFiles.Load);
        selected.Initialize();
        store.Fail = true;
        Check(selected.Select("goth") != null && style.Character == "default" && selected.Character.Current.Id == "default",
            "Failed persistence leaves the character untouched");
        store.Fail = false;
        var generator = new Generator();
        var local = new AppReactionService(ReactionFiles.Load(), new Random(42));
        var clock = new TestClock();
        var dialogue = new DialogueService(selected, style, generator, local, clock);
        var spoken = new List<string>();
        dialogue.Spoken += spoken.Add;
        await dialogue.SpeakAsync(SpeechEvent.Greeting);
        clock.Now += TimeSpan.FromSeconds(4);
        var pending = new TaskCompletionSource<string>();
        generator.Result = pending.Task;
        var old = dialogue.SpeakAsync(SpeechEvent.Poked);
        Check(generator.LastUser.Contains("First answer"), "Same character gets prior speech context");
        selected.Select("punk");
        dialogue.Reset();
        Check(generator.LastToken.IsCancellationRequested, "Reset cancels pending speech");
        pending.SetResult("Late response");
        Check(!await old && spoken.Count == 1, "Late speech never plays after a switch");
        Check(!await dialogue.SpeakAsync(SpeechEvent.Poked), "Character switch keeps the request throttle");
        clock.Now += TimeSpan.FromSeconds(3);
        generator.Result = Task.FromResult("New answer");
        await dialogue.SpeakAsync(SpeechEvent.Poked);
        Check(!generator.LastUser.Contains("First answer") && spoken.Last() == "New answer", "Reset clears dialogue history");

        var chat = new ChatSession(dialogue);
        for (int i = 0; i < 8; i++) await chat.SubmitAsync($"turn {i}");
        using var payload = JsonDocument.Parse(generator.LastUser);
        var history = payload.RootElement.GetProperty("history");
        Check(history.GetArrayLength() == 6 && history[0].GetProperty("user").GetString() == "turn 1"
            && history[5].GetProperty("assistant").GetString() == "New answer", "Chat sends six complete turns");
        var late = new TaskCompletionSource<string>();
        generator.Result = late.Task;
        var oldChat = chat.SubmitAsync("old");
        Check(chat.Busy, "No concurrent chat submits");
        chat.Clear();
        late.SetResult("Stale");
        try { await oldChat; throw new Exception("Stale answer accepted"); }
        catch (OperationCanceledException) { Check(!chat.Busy && !spoken.Contains("Stale"), "Clear cancels stale chat"); }
        generator.Result = Task.FromResult(new string('x', 500));
        Check((await chat.SubmitAsync("new")).Length == 500 && spoken.Last().Length <= 180
            && generator.LastUser.Contains("\"history\":[]"), "Full response and short bubble after clear");

        var window = new ActiveWindowInfo { ProcessName = "Telegram", Title = "a" };
        var reactions = new ReactionCoordinator(local, clock, () => window);
        int count = 0;
        Task Poll(LlmSettings settings) => reactions.PollAsync(state, selected.Character, style.Current(), settings,
            _ => { count++; return Task.FromResult(true); });
        await Poll(Configured());
        Check(count == 0, "AI disabled for foreground changes without consent");
        reactions.Reset();
        await Poll(new());
        window = new() { ProcessName = "TELEGRAM", Title = "b" };
        await Poll(new());
        Check(count == 1, "Cooldown survives process name case changes");
        clock.Now += TimeSpan.FromSeconds(61);
        window = new() { ProcessName = "Telegram", Title = "c" };
        await Poll(new());
        Check(count == 2, "Cooldown expires according to the test clock");
    }

    private static void RecoveryChecks()
    {
        var folder = Directory.CreateTempSubdirectory("clipper-recovery-").FullName;
        var path = Path.Combine(folder, "settings.dat");
        var store = new SettingsStore(Catalog, path);
        using var client = new HttpClient(new FakeHandler((_, _) => throw new Exception("Unexpected API call")));
        ArchetypeDefinition Broken(string id)
        {
            var definition = ArchetypeFiles.Load(id);
            if (id == "skater") definition.Sprites.Base = "skater/missing.png";
            return definition;
        }
        MainWindow? window = null;
        try
        {
            File.WriteAllText(path, "corrupt");
            window = CreateMain(store, client, folder, Broken);
            window.Opacity = 0;
            window.ShowActivated = false;
            window.Show();
            window.UpdateLayout();
            Check(store.LoadError != null && window.StatusPanel.Visibility == Visibility.Visible
                && window.SpeechBubble.Visibility == Visibility.Collapsed, "Greeting cannot hide corrupted settings warning");
            window.ChangeArchetypeAsync("goth").GetAwaiter().GetResult();
            Check(File.ReadAllText(path) == "corrupt", "Menu never overwrites unreadable settings");
            window.Exit();
            window = null;
            store.Save(Configured());
            Check(File.ReadAllText(Directory.GetFiles(folder, "*.bak").Single()) == "corrupt"
                && store.LoadError == null, "Explicit restore backs up original settings");
            window = CreateMain(store, client, folder, Broken);
            var prior = window.ClippyImage.Source;
            window.ChangeArchetypeAsync("skater").GetAwaiter().GetResult();
            Check(window.ClippyImage.Source == prior && store.Load().ArchetypeId == "default",
                "Missing PNG leaves current view and saved selection intact");
            window.Exit();
            window = null;
            var settings = Configured();
            settings.ArchetypeId = "skater";
            store.Save(settings);
            window = CreateMain(store, client, folder, Broken);
            Check(window.ClippyImage.Source != null && store.Load().ArchetypeId == "skater",
                "Unavailable saved hero falls back without rewriting user data");
            window.Exit();
            window = null;
            var damaged = new CharacterSelection(store, new Personalization(), _ => () => { },
                id => id == "skater" ? throw new JsonException() : ArchetypeFiles.Load(id));
            damaged.Initialize();
            var vm = new SettingsViewModel(damaged.Settings, damaged.Save, new Generator(), BuiltInProviders.Create(client), Catalog);
            vm.Draft.ArchetypeId = "skater";
            var bytes = File.ReadAllBytes(path);
            Check(vm.Save() != null && File.ReadAllBytes(path).SequenceEqual(bytes) && damaged.Character.Current.Id == "default",
                "Settings dialog rejects invalid character JSON before persisting");
            var unavailable = new CharacterSelection(store, new Personalization(), _ => () => { }, _ => throw new FileNotFoundException());
            try { unavailable.Initialize(); throw new Exception("Unavailable characters accepted"); }
            catch (InvalidDataException) { Check(true, "All characters missing produces a controlled startup error"); }

            var chatModel = new ChatViewModel(new ChatSession(new DialogueService(damaged, new Personalization(), new Generator(),
                new AppReactionService(ReactionFiles.Load(), new Random(7)), TimeProvider.System)), () => true, TestDictation());
            var chat = new ChatWindow(chatModel, () => { }, new Grid())
                { Opacity = 0, ShowActivated = false };
            chatModel.Refresh("Test", "Fake");
            chat.Show();
            chat.UpdateLayout();
            chat.Input.SetCurrentValue(TextBox.TextProperty, "hello");
            chat.Send.Command!.Execute(null);
            Check(chat.Messages.Items.Count == 2 && chat.Input.Text.Length == 0, "Chat window submits through the bound model");
            _ = chatModel.DictateAsync();
            Check(!chat.Send.IsEnabled && chat.Input.IsReadOnly, "Recording blocks simultaneous submit in WPF");
            chat.Close();

            var styles = new StyleStore(Path.Combine(folder, "style.json"));
            var oldStyle = new Personalization { Scale = 75, Character = "rose", Head = Headwear.Hat };
            oldStyle.Current().Tone = Tone.Sarcastic;
            Check(styles.TrySave(oldStyle) && styles.Load().Current().Tone == Tone.Sarcastic && styles.Load().Scale == 75,
                "Style, scale and personality round trip");
            Check(ReactionFiles.Load(path).AppReactions.Length >= 48, "Invalid catalog falls back to bundled reactions");
        }
        finally
        {
            window?.Exit();
            foreach (var file in Directory.GetFiles(folder)) File.Delete(file);
            Directory.Delete(folder);
        }
    }
}
