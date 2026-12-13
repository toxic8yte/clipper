using NAudio.Wave;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using Vosk;

namespace clipper.Services;

internal static class Dictation
{
    private const string Name = "vosk-model-small-ru-0.22";
    private static readonly string Root = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Clipper", "Voice");
    private static readonly string Folder = Path.Combine(Root, Name);
    private static readonly SemaphoreSlim Gate = new(1);
    private static Model? model;
    public static bool Installed => File.Exists(Path.Combine(Folder, "am", "final.mdl"));

    public static async Task PrepareAsync(CancellationToken token)
    {
        if (!Environment.Is64BitProcess || System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture
            != System.Runtime.InteropServices.Architecture.X64)
            throw new NotSupportedException("Диктовка доступна в версии x64.");
        await Gate.WaitAsync(token);
        try
        {
            if (model != null) return;
            if (!Installed)
            {
                Directory.CreateDirectory(Root);
                string temp = Path.Combine(Root, Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(temp);
                try
                {
                    using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
                    var zip = await http.GetByteArrayAsync($"https://alphacephei.com/vosk/models/{Name}.zip", token);
                    if (Convert.ToHexString(SHA256.HashData(zip)) != "961D5FF98A17F4AA6DE69864D0AA71FA5BAC682301D2B5D17A3F24C5C99A46D4")
                        throw new InvalidDataException("Проверка модели не пройдена.");
                    ZipFile.ExtractToDirectory(new MemoryStream(zip), temp);
                    token.ThrowIfCancellationRequested();
                    Directory.Move(Path.Combine(temp, Name), Folder);
                }
                finally { Directory.Delete(temp, true); }
            }
            Vosk.Vosk.SetLogLevel(-1);
            model = new Model(Folder);
        }
        finally { Gate.Release(); }
    }

    public static async Task<byte[]> RecordAsync(CancellationToken stop)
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

    public static string Recognize(byte[] audio, CancellationToken token)
    {
        using var recognizer = new VoskRecognizer(model!, 16000);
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
