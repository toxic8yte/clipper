using NAudio.Wave;
using System.Text.Json;
using Vosk;

namespace clipper.Services;

public sealed class WaveMicrophone : IMicrophone
{
    public async Task<byte[]> RecordAsync(CancellationToken stop)
    {
        using var audio = new MemoryStream();
        using var mic = new WaveInEvent { WaveFormat = new WaveFormat(16000, 16, 1), BufferMilliseconds = 100 };
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        mic.DataAvailable += (_, e) => audio.Write(e.Buffer, 0, e.BytesRecorded);
        mic.RecordingStopped += (_, e) =>
        {
            if (e.Exception != null) done.TrySetException(e.Exception);
            else done.TrySetResult();
        };
        stop.ThrowIfCancellationRequested();
        mic.StartRecording();
        using var registration = stop.Register(mic.StopRecording);
        await done.Task;
        return audio.ToArray();
    }
}

public sealed class VoskTranscriber(VoiceModelStore files) : ITranscriber
{
    private readonly SemaphoreSlim gate = new(1);
    private Model? model;
    public bool Installed => files.Installed;
    public async Task PrepareAsync(CancellationToken token)
    {
        if (!Environment.Is64BitProcess || System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture
            != System.Runtime.InteropServices.Architecture.X64)
            throw new NotSupportedException("Диктовка доступна в версии x64.");
        await gate.WaitAsync(token);
        try
        {
            if (model != null) return;
            await files.EnsureAsync(token);
            Vosk.Vosk.SetLogLevel(-1);
            model = new Model(files.Folder);
        }
        finally { gate.Release(); }
    }

    public string Recognize(byte[] audio, CancellationToken token)
    {
        using var recognizer = new VoskRecognizer(model ?? throw new InvalidOperationException("Модель не загружена."), 16000);
        var parts = new List<string>();
        void Append(string json)
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.GetProperty("text").GetString() is { Length: > 0 } text) parts.Add(text);
        }
        var chunk = new byte[8000];
        for (int i = 0; i < audio.Length; i += chunk.Length)
        {
            token.ThrowIfCancellationRequested();
            int size = Math.Min(chunk.Length, audio.Length - i);
            Buffer.BlockCopy(audio, i, chunk, 0, size);
            if (recognizer.AcceptWaveform(chunk, size)) Append(recognizer.Result());
        }
        Append(recognizer.FinalResult());
        return string.Join(" ", parts);
    }
}
