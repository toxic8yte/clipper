using System.Text.Json;

namespace clipper.Services;

public sealed class UpdatePreferences
{
    private sealed record State(bool Enabled, DateTimeOffset LastAttempt);
    private State state = new(true, DateTimeOffset.MinValue);
    private readonly string file;
    private readonly TimeProvider clock;
    private readonly IAppLog log;

    public UpdatePreferences(string file, TimeProvider clock, IAppLog log)
    {
        this.file = file;
        this.clock = clock;
        this.log = log;
        try { state = JsonSerializer.Deserialize<State>(File.ReadAllText(file)) ?? throw new JsonException(); }
        catch (FileNotFoundException) { }
        catch (DirectoryNotFoundException) { }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            state = state with { Enabled = false };
            log.Write(AppEvent.UpdatePreferencesFailed);
        }
    }

    public bool Enabled => state.Enabled;
    public bool Due => Enabled && (clock.GetUtcNow() < state.LastAttempt ||
        clock.GetUtcNow() - state.LastAttempt >= TimeSpan.FromDays(1));

    public bool SetEnabled(bool enabled) => Save(state with { Enabled = enabled });
    public void MarkAttempt() => Save(state with { LastAttempt = clock.GetUtcNow() });

    private bool Save(State value)
    {
        state = value;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
            string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, JsonSerializer.Serialize(value));
                File.Move(temp, file, true);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.Write(AppEvent.UpdatePreferencesFailed);
            return false;
        }
    }
}
