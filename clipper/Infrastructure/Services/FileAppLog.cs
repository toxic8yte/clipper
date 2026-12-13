namespace clipper.Services;

public sealed class FileAppLog(string folder, TimeProvider clock, int limitBytes = 512 * 1024) : IAppLog
{
    private readonly object gate = new();

    public void Write(AppEvent code)
    {
        lock (gate)
        {
            try
            {
                Directory.CreateDirectory(folder);
                var file = Path.Combine(folder, "clipper.log");
                string line = $"{clock.GetUtcNow():O} {code}{Environment.NewLine}";
                if (File.Exists(file) && new FileInfo(file).Length + line.Length > limitBytes)
                {
                    if (File.Exists(file + ".1")) File.Move(file + ".1", file + ".2", true);
                    File.Move(file, file + ".1", true);
                }
                File.AppendAllText(file, line);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                // Logging must also work as a no-op on a full disk or a read-only profile.
            }
        }
    }
}
