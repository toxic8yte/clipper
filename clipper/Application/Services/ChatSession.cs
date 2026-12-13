namespace clipper.Services;

// Keep only complete turns in provider context. The presentation owns the visible transcript.
public sealed class ChatSession(DialogueService dialogue)
{
    private readonly Queue<ChatTurn> history = new();
    private CancellationTokenSource? request;
    public bool Busy => request != null;
    public event Action? BusyChanged;

    public void Clear()
    {
        request?.Cancel();
        request = null;
        dialogue.Cancel();
        history.Clear();
        BusyChanged?.Invoke();
    }

    public async Task<string> SubmitAsync(string question)
    {
        if (Busy) throw new InvalidOperationException("Предыдущий запрос ещё выполняется.");
        using var pending = new CancellationTokenSource();
        request = pending;
        BusyChanged?.Invoke();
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
            if (request == pending)
            {
                request = null;
                BusyChanged?.Invoke();
            }
        }
    }
}
