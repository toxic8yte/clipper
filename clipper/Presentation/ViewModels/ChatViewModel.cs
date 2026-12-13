using clipper.Services;
using System.Collections.ObjectModel;

namespace clipper.ViewModels;

public sealed record ChatMessage(string Text, bool Mine);

public sealed class ChatViewModel : ObservableObject, IDisposable
{
    private readonly ChatSession session;
    private readonly DictationSession dictation;
    private readonly Func<bool> configured;
    private CancellationTokenSource? voice;
    private string input = "", hint = "", name = "", provider = "";
    private bool disposed;
    private int conversation;
    private const string Ready = "Enter — отправить · Shift+Enter — новая строка";

    public ChatViewModel(ChatSession session, Func<bool> configured, DictationSession dictation)
    {
        this.session = session;
        session.BusyChanged += UpdateControls;
        this.configured = configured;
        this.dictation = dictation;
        Send = new(async () => await SendAsync(), () => CanSend);
        ClearHistory = new(Clear);
        Dictate = new(async () => await DictateAsync(), () => !disposed && (!Transcribing || Recording));
        dictation.Changed += OnStageChanged;
    }

    public event Action? Dictated;
    public Command Send { get; }
    public Command ClearHistory { get; }
    public Command Dictate { get; }
    public ObservableCollection<ChatMessage> Messages { get; } = new();
    public string Input { get => input; set => Set(ref input, value); }
    public string Hint { get => hint; private set => Set(ref hint, value); }
    public string Name { get => name; private set => Set(ref name, value); }
    public string Provider { get => provider; private set => Set(ref provider, value); }
    public bool NeedsKey => !configured();
    public bool CanSend => !disposed && !NeedsKey && !Transcribing && !session.Busy;
    public bool Recording => dictation.Stage == DictationStage.Recording;
    public bool Transcribing => dictation.Stage != DictationStage.Idle;

    public void Refresh(string character, string? provider)
    {
        if (Name != character) Input = "";
        Clear();
        Name = character;
        Provider = provider ?? "Без подключения";
        Notify(nameof(NeedsKey));
        Hint = NeedsKey ? "Для ответа нужен API-ключ. Диктовка работает локально." : Ready;
    }

    private void UpdateControls()
    {
        Notify(nameof(CanSend));
        Notify(nameof(Transcribing));
        Notify(nameof(Recording));
        Send.Refresh();
        Dictate.Refresh();
    }

    public void Clear()
    {
        conversation++;
        voice?.Cancel();
        session.Clear();
        Messages.Clear();
        Hint = "История очищена.";
        UpdateControls();
    }

    public async Task SendAsync()
    {
        var question = Input.Trim();
        if (question.Length == 0 || !CanSend) return;
        int startedIn = conversation;
        Input = "";
        Messages.Add(new(question, true));
        Hint = "Думаю…";
        try
        {
            var answer = await session.SubmitAsync(question);
            if (startedIn != conversation) return;
            Messages.Add(new(answer, false));
            if (!Transcribing) Hint = Ready;
        }
        catch (OperationCanceledException) { }
        catch (LlmException ex)
        {
            if (startedIn != conversation) return;
            Hint = ex.Message;
            if (Input.Length == 0) Input = question;
            Messages.RemoveAt(Messages.Count - 1);
        }
    }

    private void OnStageChanged(DictationStage stage)
    {
        UpdateControls();
        Hint = stage switch
        {
            DictationStage.Preparing => dictation.Installed ? "Подготовка микрофона…" : "Загрузка русской модели Vosk…",
            DictationStage.Recording => "Слушаю до 60 секунд. Нажмите ещё раз для остановки.",
            DictationStage.Recognizing => "Распознаю речь…",
            _ => Hint
        };
    }

    public async Task DictateAsync()
    {
        if (Recording) { dictation.Stop(); return; }
        if (Transcribing || disposed) return;
        using var pending = new CancellationTokenSource();
        voice = pending;
        try
        {
            string text = await dictation.RunAsync(pending.Token);
            if (pending.IsCancellationRequested) return;
            Hint = text.Length == 0 ? "Не расслышал. Попробуйте ещё раз." : "Проверьте текст и нажмите Enter.";
            if (text.Length != 0) Input = (Input.TrimEnd() + " " + text).TrimStart();
            Dictated?.Invoke();
        }
        catch (OperationCanceledException) { if (!pending.IsCancellationRequested) Hint = "Диктовка прервана."; }
        catch (Exception ex) { if (!pending.IsCancellationRequested) Hint = "Диктовка недоступна. " + ex.Message; }
        finally { if (voice == pending) voice = null; }
    }

    public void Dispose()
    {
        disposed = true;
        dictation.Changed -= OnStageChanged;
        session.BusyChanged -= UpdateControls;
        Clear();
    }
}
