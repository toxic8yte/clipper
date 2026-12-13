using clipper.Models;

namespace clipper.Services;

// Owns the lifecycle independently of any dispatcher, visual tree or native window.
public sealed class CompanionSession
{
    private readonly ReactionCoordinator reactions;
    private readonly SleepService inactivity;
    private readonly ClippyStateService state = new();
    private readonly DialogueService dialogue;
    public CharacterSelection Selection { get; }
    public Personalization Style { get; }
    public bool Visible { get; private set; }
    public bool ChatOpen { get; private set; }
    public bool Editing { get; private set; }
    public bool CanBlink => state.CanBlink;
    public bool Quiet => dialogue.Quiet;
    public bool Sleeping => state.IsSleeping;
    public event Action<string>? Status;
    public event Action<string>? Spoken;
    public event Action<bool>? SleepChanged;
    public event Action? CharacterChanged;

    public CompanionSession(CharacterSelection selection, Personalization style, DialogueService dialogue,
        ReactionCoordinator reactions, SleepService inactivity)
    {
        Selection = selection;
        Style = style;
        this.dialogue = dialogue;
        this.reactions = reactions;
        this.inactivity = inactivity;
        dialogue.Status += text => Status?.Invoke(text);
        dialogue.Spoken += Say;
    }

    private bool Available => Visible && !Editing && !ChatOpen;
    private LlmSettings Settings => Selection.Settings;
    private ArchetypeService Character => Selection.Character;

    public async Task StartAsync()
    {
        Visible = true;
        if (Selection.Warning is { } warning) Status?.Invoke(warning);
        else await SpeakAsync(Settings.IsConfigured ? SpeechEvent.Greeting : SpeechEvent.SaySomething, true);
    }

    public void SetVisible(bool visible)
    {
        Visible = visible;
        if (!visible) dialogue.Cancel();
    }

    private void Say(string text)
    {
        if (Visible && state.TryTransition(ClippyState.Speaking)) Spoken?.Invoke(text);
    }

    public void EndSpeech()
    {
        if (state.CurrentState == ClippyState.Speaking) state.TryTransition(ClippyState.Idle);
    }

    private Task<bool> SpeakAsync(SpeechEvent reason, bool automatic = false, ActiveWindowInfo? window = null)
    {
        if (!Available || Sleeping || (automatic && Selection.RequiresRecovery)) return Task.FromResult(false);
        return dialogue.SpeakAsync(reason, automatic, window);
    }

    public Task PollAsync() => !Available || Selection.RequiresRecovery ? Task.CompletedTask
        : reactions.PollAsync(state, Character, Style.Current(), Settings, window => SpeakAsync(SpeechEvent.AppChanged, true, window));

    public async Task CheckIdleAsync()
    {
        if (!Available) return;
        switch (inactivity.CheckIdle())
        {
            case IdleSignal.Sleep when state.TryTransition(ClippyState.Sleeping):
                dialogue.Cancel();
                SleepChanged?.Invoke(true);
                break;
            case IdleSignal.Activity when Sleeping && reactions.CanWake(Character):
                Wake();
                await SpeakAsync(SpeechEvent.WakeUp, true);
                break;
        }
    }

    private void Wake()
    {
        inactivity.ResetIdleCycle();
        if (!state.TryTransition(ClippyState.WakingUp)) return;
        state.TryTransition(ClippyState.Idle);
        SleepChanged?.Invoke(false);
    }

    public Task PokeAsync()
    {
        Wake();
        return SpeakAsync(SpeechEvent.Poked);
    }

    public Task SpeakAsync()
    {
        Wake();
        return SpeakAsync(SpeechEvent.SaySomething);
    }

    public Task DescribeAsync()
    {
        if (!Available) return Task.CompletedTask;
        Wake();
        if (!Settings.IsConfigured)
            Say(reactions.LastWindow is { } info ? $"{info.ProcessName}\n{info.Title}" : "Пока ничего не видел.");
        else if (!Settings.ShareWindowContext)
            Status?.Invoke("Передача контекста выключена. Включите её в настройках LLM.");
        else if (reactions.LastWindow == null)
            Status?.Invoke("Сначала переключитесь на окно приложения.");
        else return SpeakAsync(SpeechEvent.CurrentWindow, window: reactions.LastWindow);
        return Task.CompletedTask;
    }

    public void BeginChat()
    {
        ChatOpen = true;
        dialogue.Cancel();
        Wake();
    }

    public void EndChat()
    {
        ChatOpen = false;
        inactivity.ResetIdleCycle();
        Status?.Invoke(Selection.Warning ?? "");
    }

    public void BeginSettings()
    {
        Editing = true;
        dialogue.Cancel();
        Wake();
    }

    public async Task EndSettingsAsync(bool saved)
    {
        Editing = false;
        if (!saved)
        {
            if (Selection.Warning is { } warning) Status?.Invoke(warning);
            return;
        }
        ResetCharacter();
        await SpeakAsync(SpeechEvent.Greeting, true);
    }

    private void ResetCharacter()
    {
        dialogue.Reset();
        reactions.Reset();
        Wake();
        EndSpeech();
        CharacterChanged?.Invoke();
    }

    public async Task SelectAsync(string id, bool greet = true)
    {
        if (Editing || (Settings.ArchetypeId == id && Selection.Warning == null)) return;
        if (Selection.Select(id) is { } error) { Status?.Invoke(error); return; }
        ResetCharacter();
        if (greet) await SpeakAsync(SpeechEvent.Greeting);
    }

    public void ConfirmStyle(string message) => Say(dialogue.Personalize(message));
}
