using clipper;
using clipper.Data;
using System.Windows.Controls;
using clipper.Models;
using clipper.Services;
using clipper.ViewModels;
using System.IO;
using System.Security.Cryptography;
using System.Text;

internal static partial class Program
{
    private sealed class ExtraProvider(string id) : ILlmProvider
    {
        public ProviderInfo Info { get; } = new(id, "https://example.test/keys", ["extra-model"]);
        public Task<string> CompleteAsync(ProviderSettings profile, string system, string user, CancellationToken token)
            => Task.FromResult("extra " + profile.Model);
        public Task<string[]> ListModelsAsync(ProviderSettings profile, CancellationToken token)
            => Task.FromResult<string[]>(["extra-remote"]);
    }

    private sealed class TestStyles : IStyleStore
    {
        public int Writes { get; private set; }
        public bool Fail { get; set; }
        public Personalization Load() => new();
        public bool TrySave(Personalization style) { Writes++; return !Fail; }
    }

    private sealed class FakeVoice : IMicrophone, ITranscriber
    {
        public bool Installed => true;
        public TaskCompletionSource Capturing { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task PrepareAsync(CancellationToken token) => Task.CompletedTask;
        public async Task<byte[]> RecordAsync(CancellationToken stop)
        {
            Capturing.TrySetResult();
            try { await Task.Delay(Timeout.Infinite, stop); }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
            return [1, 2, 3];
        }
        public string Recognize(byte[] audio, CancellationToken token) => "привет";
    }

    private static DictationSession TestDictation()
    {
        var voice = new FakeVoice();
        return new(voice, voice);
    }

    private static void SettingsSaveUi()
    {
        var original = Catalog.CreateSettings();
        var llm = new LlmService(Catalog.Ids.Append("TestAI").Select(id => new ExtraProvider(id)));
        original.Normalize(llm.Catalog);
        LlmSettings? saved = null;
        var editor = new SettingsViewModel(original, draft => { saved = draft; return null; }, llm, llm, llm.Catalog);
        var window = new SettingsWindow(editor) { Opacity = 0, ShowActivated = false, ShowInTaskbar = false };
        window.ContentRendered += (_, _) =>
        {
            try
            {
                window.ProviderBox.SetCurrentValue(ComboBox.SelectedItemProperty, "TestAI");
                window.KeyBox.Password = " test-key ";
                window.ModelBox.SetCurrentValue(ComboBox.TextProperty, "custom-choice");
                window.CharacterBox.SetCurrentValue(ComboBox.SelectedValueProperty, "goth");
                window.CharacterPromptBox.SetCurrentValue(TextBox.TextProperty, "goth prompt");
                window.SaveButton.Command?.Execute(null);
            }
            finally { if (window.IsVisible) window.Close(); }
        };
        bool? result = window.ShowDialog();
        Check(result == true && saved?.Provider == "TestAI" && saved.ActiveProvider.ApiKey == "test-key"
            && saved.ActiveProvider.Model == "custom-choice", "Bound save button commits custom provider and model");
        Check(saved?.ArchetypeId == "goth" && saved.CharacterPrompts["goth"] == "goth prompt"
            && original.ArchetypeId == "default", "Bound save button commits the character draft without mutating the original");
    }

    private static async Task LayerChecks()
    {
        var domain = typeof(ClippyStateService).Assembly;
        var app = typeof(CompanionSession).Assembly;
        var presentation = typeof(MainViewModel).Assembly;
        var infrastructure = typeof(SettingsStore).Assembly;
        Check(new[] { domain, app, presentation, infrastructure }.Distinct().Count() == 4,
            "Domain, Application, Presentation and Infrastructure are separate assemblies");
        foreach (var layer in new[] { domain, app, presentation })
        {
            var names = layer.GetReferencedAssemblies().Select(a => a.Name).ToArray();
            Check(!names.Intersect(new[] { "PresentationCore", "PresentationFramework", "System.Windows.Forms",
                "Clipper.Infrastructure", "clipper", "Vosk", "NAudio.WinMM" }).Any(), layer.GetName().Name + " is desktop independent");
            if (layer != presentation) Check(!names.Contains("Clipper.Presentation"), "Core never references presentation");
            if (layer == domain) Check(!names.Contains("Clipper.Application"), "Domain never references application");
        }
        Check(!infrastructure.GetReferencedAssemblies().Any(a => a.Name == "Clipper.Presentation"),
            "Infrastructure never references presentation");
        var llm = new LlmService(Catalog.Ids.Append("TestAI").Select(id => new ExtraProvider(id)));
        var settings = llm.Catalog.CreateSettings();
        using var vm = new SettingsViewModel(settings, _ => null, llm, llm, llm.Catalog);
        var editor = vm.Connection;
        editor.Provider = "TestAI";
        editor.ApiKey = "test-key";
        await editor.RefreshAsync();
        Check(editor.Model == "extra-model" && editor.Models.SequenceEqual(new[] { "extra-model", "extra-remote" }),
            "Fourth provider supplies metadata and remote models without editing the UI");
        Check(await llm.GenerateAsync(vm.Draft, "system", "user") == "extra extra-model", "Fourth provider handles generation");
        Check(settings.Provider != "TestAI" && settings.Providers["TestAI"].ApiKey.Length == 0, "Draft does not leak provider edits");
        try { _ = new LlmService([new ExtraProvider("Test"), new ExtraProvider("test")]); throw new Exception("Duplicate accepted"); }
        catch (ArgumentException) { Check(true, "Duplicate registration rejected"); }

        var empty = llm.Catalog.CreateSettings();
        try { await llm.ListModelsAsync(empty); throw new Exception("Missing key accepted"); }
        catch (LlmException) { Check(true, "Catalog key guard applies to custom providers too"); }

        var path = Path.GetTempFileName();
        try
        {
            const string legacy = """{"Provider":"Anthropic","Providers":{"Anthropic":{"ApiKey":"fake","WorkspaceId":"saved","Model":"custom"},"Other":{"Model":"old"}},"Prompts":{"Poked":"hello"}}""";
            File.WriteAllBytes(path, ProtectedData.Protect(Encoding.UTF8.GetBytes(legacy), null, DataProtectionScope.CurrentUser));
            var storage = new SettingsStore(Catalog, path);
            var restored = storage.Load();
            Check(restored.Provider == "Anthropic" && restored.ActiveProvider.ApiKey == "fake"
                && restored.ActiveProvider.WorkspaceId == "saved" && restored.ActiveProvider.Model == "custom"
                && restored.Prompts[SpeechEvent.Poked] == "hello", "0.3.0 encrypted settings retain key, workspace and prompts");
            storage.Save(restored);
            Check(storage.Load().Providers["Other"].Model == "old", "Unavailable provider profile survives round trip");
        }
        finally { File.Delete(path); }

        var style = new Personalization();
        var selection = new CharacterSelection(new TestStore(), style, _ => () => { }, ArchetypeFiles.Load);
        selection.Initialize();
        var local = new AppReactionService(ReactionFiles.Load(), new Random(12));
        var clock = new TestClock();
        var generator = new Generator();
        var dialogue = new DialogueService(selection, style, generator, local, clock);
        var idle = TimeSpan.FromMinutes(5);
        var active = new ActiveWindowInfo { ProcessName = "notepad" };
        var session = new CompanionSession(selection, style, dialogue, new ReactionCoordinator(local, clock, () => active),
            new SleepService(() => idle));
        session.SetVisible(true);
        await session.SelectAsync("metalcore", false);
        await session.CheckIdleAsync();
        Check(session.Sleeping && !session.CanBlink, "Session sleeps without WPF");
        idle = TimeSpan.Zero;
        await session.CheckIdleAsync();
        Check(session.Sleeping, "Wake trigger rejects unrelated app");
        active = new ActiveWindowInfo { ProcessName = "FL64" };
        await session.CheckIdleAsync();
        Check(!session.Sleeping && session.CanBlink && generator.LastUser.Length != 0, "Wake trigger allows FL Studio");
        session.BeginChat();
        idle = TimeSpan.FromMinutes(5);
        await session.CheckIdleAsync();
        Check(!session.Sleeping, "Open chat blocks sleep");
        session.EndChat();
        var styles = new TestStyles();
        var error = "";
        bool applied = false;
        var appearance = new AppearanceViewModel(session, styles, (top, _) =>
            top == Top.Jacket ? throw new IOException() : () => applied = true, text => error = text);
        await appearance.DressAsync(Top.Jacket, Headwear.Hat);
        Check(!applied && !appearance.IsClassic && styles.Writes == 0 && error.Length != 0,
            "Broken outfit changes neither character nor saved style");
        await appearance.DressAsync(Top.Shirt, Headwear.Hat);
        Check(applied && appearance.IsClassic && appearance.Top == Top.Shirt && styles.Writes == 1,
            "Ready outfit selects the classic character and saves");
        appearance.Resize(150);
        appearance.ScaleBy(1);
        Check(appearance.Scale == 150 && styles.Writes == 2, "Scale stays within range without duplicate writes");
        appearance.Resize(30);
        appearance.ScaleBy(-1);
        Check(appearance.Scale == 30, "Minimum size maintained");
        styles.Fail = true;
        error = "";
        appearance.SelectTone(Tone.Calm);
        Check(error.Length > 0 && appearance.Tone == Tone.Calm, "Style write failure reported");
        var voice = new FakeVoice();
        using var chat = new ChatViewModel(new ChatSession(dialogue), () => true, new DictationSession(voice, voice)) { Input = "тест" };
        var capture = chat.DictateAsync();
        await voice.Capturing.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Check(chat.Recording && !chat.CanSend, "Recording disables sends");
        await chat.DictateAsync();
        await capture;
        Check(chat.Input == "тест привет" && chat.CanSend && chat.Messages.Count == 0, "Stop appends local transcript without sending");
        var second = new FakeVoice();
        using var other = new ChatViewModel(new ChatSession(dialogue), () => true, new DictationSession(second, second));
        var cancelled = other.DictateAsync();
        await second.Capturing.Task.WaitAsync(TimeSpan.FromSeconds(5));
        other.Refresh("Next", "test");
        await cancelled;
        Check(other.Input == "" && !other.Recording && other.CanSend, "Discard recording when switching characters");
        var testResult = new TaskCompletionSource<string>();
        generator.Result = testResult.Task;
        using var draft = new SettingsViewModel(Configured(), _ => null, generator, llm, Catalog);
        var test = draft.Connection.TestAsync();
        draft.Connection.Model = "new-model";
        testResult.SetResult("outdated");
        await test;
        Check(generator.LastToken.IsCancellationRequested && draft.Connection.Status == "",
            "Late connection result cannot replace status of edited model");
    }
}
