using clipper.Services;
using System.ComponentModel;

namespace clipper.ViewModels;

internal sealed class ChatViewModel(DialogueService dialogue, Func<bool> configured)
    : INotifyPropertyChanged, IDisposable
{
    private readonly Queue<ChatTurn> history = new();
    private CancellationTokenSource? request;
    private bool transcribing;
    public event PropertyChangedEventHandler? PropertyChanged;
    public bool CanSend => configured() && !Transcribing && request == null;
    public bool Transcribing
    {
        get => transcribing;
        set { transcribing = value; Refresh(); }
    }

    private void Refresh()
    {
        PropertyChanged?.Invoke(this, new(nameof(CanSend)));
        PropertyChanged?.Invoke(this, new(nameof(Transcribing)));
    }

    public void Clear()
    {
        request?.Cancel();
        request = null;
        dialogue.Cancel();
        history.Clear();
        Refresh();
    }

    public async Task<string> SubmitAsync(string question)
    {
        if (!CanSend) throw new InvalidOperationException();
        using var pending = new CancellationTokenSource();
        request = pending;
        Refresh();
        try
        {
            var answer = await dialogue.AnswerAsync(history, question, pending.Token);
            pending.Token.ThrowIfCancellationRequested();
            history.Enqueue(new(question, answer));
            if (history.Count > 6) history.Dequeue();
            return answer;
        }
        catch (LlmException) when (pending.IsCancellationRequested) { throw new OperationCanceledException(); }
        finally
        {
            if (request == pending) { request = null; Refresh(); }
        }
    }

    public void Dispose() => Clear();
}
