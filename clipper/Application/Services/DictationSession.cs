namespace clipper.Services;

public enum DictationStage { Idle, Preparing, Recording, Recognizing }

public sealed class DictationSession(IMicrophone microphone, ITranscriber recognizer, IAppLog? log = null)
{
    private CancellationTokenSource? recording;
    public DictationStage Stage { get; private set; }
    public bool Installed => recognizer.Installed;
    public event Action<DictationStage>? Changed;

    private void SetStage(DictationStage stage)
    {
        Stage = stage;
        Changed?.Invoke(stage);
    }

    // Stop ends capture and keeps the recording. Cancelling the session discards it.
    public void Stop() => recording?.Cancel();

    public async Task<string> RunAsync(CancellationToken token)
    {
        if (Stage != DictationStage.Idle) throw new InvalidOperationException("Диктовка уже запущена.");
        try
        {
            SetStage(DictationStage.Preparing);
            await Task.Run(() => recognizer.PrepareAsync(token), token);
            token.ThrowIfCancellationRequested();
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
            stop.CancelAfter(TimeSpan.FromMinutes(1));
            recording = stop;
            SetStage(DictationStage.Recording);
            var audio = await microphone.RecordAsync(stop.Token);
            recording = null;
            token.ThrowIfCancellationRequested();
            SetStage(DictationStage.Recognizing);
            var text = await Task.Run(() => recognizer.Recognize(audio, token), token);
            token.ThrowIfCancellationRequested();
            return text;
        }
        catch (OperationCanceledException) { throw; }
        catch { log?.Write(AppEvent.DictationFailed); throw; }
        finally
        {
            recording = null;
            SetStage(DictationStage.Idle);
        }
    }
}
