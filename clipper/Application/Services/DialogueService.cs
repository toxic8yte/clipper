using clipper.Data;
using clipper.Models;

namespace clipper.Services;

public sealed class DialogueService(CharacterSelection selection, Personalization style,
    ITextGenerator llm, AppReactionService local, TimeProvider clock)
{
    private readonly Queue<string> recentLines = new();
    private CancellationTokenSource? speechRequest;
    private bool speechRequestAutomatic;
    private DateTimeOffset lastRequestAt = DateTimeOffset.MinValue;
    public event Action<string>? Spoken;
    public event Action<string>? Status;

    public bool Quiet => style.Current().Quiet(clock.GetLocalNow());
    public string Personalize(string text, bool automatic = false) =>
        style.Current().Speak(text, clock.GetLocalNow(), local.RandomSource, automatic);

    public void Reset()
    {
        Cancel();
        recentLines.Clear();
    }

    public async Task<bool> SpeakAsync(SpeechEvent speechEvent, bool automatic = false, ActiveWindowInfo? window = null)
    {
        var settings = selection.Settings;
        if (automatic && !selection.Character.CanSpeakAutomatically()) return false;
        if (!settings.IsConfigured)
        {
            string? line = speechEvent switch
            {
                SpeechEvent.AppChanged when window != null => local.TryGetReaction(window),
                SpeechEvent.WakeUp => "А? Я не спал.",
                SpeechEvent.Greeting => $"Теперь я {selection.Character.Current.DisplayName}.",
                _ => local.GetGenericPhrase()
            };
            if (string.IsNullOrWhiteSpace(line)) return false;
            Spoken?.Invoke(Personalize(line, automatic || speechEvent == SpeechEvent.Greeting));
            return true;
        }
        if (speechRequest != null)
        {
            if (automatic || !speechRequestAutomatic) return false;
            // User actions take priority over background reactions, including waking up.
            Cancel();
            lastRequestAt = DateTimeOffset.MinValue;
        }
        if (clock.GetUtcNow() - lastRequestAt < TimeSpan.FromSeconds(2)) return false;
        var request = new CancellationTokenSource();
        speechRequest = request;
        speechRequestAutomatic = automatic;
        lastRequestAt = clock.GetUtcNow();
        Status?.Invoke("Думаю…");
        var snapshot = settings.Copy();
        if (style.Current().Tone != Tone.Default)
            snapshot.SystemPrompt += $"\nUse a {style.Current().Tone} conversational tone.";
        var prompt = PromptLibrary.Build(snapshot, speechEvent, window?.ProcessName, window?.Title, recentLines, local.RandomSource);
        try
        {
            string text = await llm.GenerateAsync(snapshot, prompt.System, prompt.User, request.Token);
            if (request.IsCancellationRequested || speechRequest != request) return false;
            Spoken?.Invoke(text);
            recentLines.Enqueue(text);
            while (recentLines.Count > 5) recentLines.Dequeue();
            Status?.Invoke("");
            return true;
        }
        catch (OperationCanceledException) { return false; }
        catch (LlmException ex)
        {
            if (speechRequest == request) Status?.Invoke(ex.Message);
            return false;
        }
        finally
        {
            if (speechRequest == request) speechRequest = null;
            request.Dispose();
        }
    }

    public void Cancel()
    {
        speechRequest?.Cancel();
        speechRequest = null;
        Status?.Invoke("");
    }

    public async Task<string> AnswerAsync(IReadOnlyCollection<ChatTurn> history, string question, CancellationToken token)
    {
        Cancel();
        Status?.Invoke("Думаю…");
        try
        {
            var snapshot = selection.Settings.Copy();
            string instructions = PromptLibrary.IsLegacyDefault(snapshot.SystemPrompt, PromptLibrary.SystemPrompt)
                ? PromptLibrary.ChatPrompt : snapshot.SystemPrompt;
            string system = instructions + "\n" + snapshot.CharacterPrompts[snapshot.ArchetypeId]
                + $"\nLanguage: {snapshot.Language}. Tone: {style.Current().Tone}. Reply to the latest message in this chat.";
            var user = System.Text.Json.JsonSerializer.Serialize(new { history, message = question },
                System.Text.Json.JsonSerializerOptions.Web);
            var result = await llm.GenerateAsync(snapshot, system, user, token, chatMode: true);
            token.ThrowIfCancellationRequested();
            Spoken?.Invoke(SpeechBubble.Shorten(result));
            return result;
        }
        finally { if (!token.IsCancellationRequested) Status?.Invoke(""); }
    }
}

public sealed record ChatTurn(string User, string Assistant);
