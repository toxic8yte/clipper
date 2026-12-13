using clipper.Models;
using System.IO;
using System.Text.Json;

using clipper.Services;

namespace clipper.Data;

public static class ReactionFiles
{
    public static ReactionLibrary Load(string? file = null, IAppLog? log = null)
    {
        file ??= Path.Combine(AppContext.BaseDirectory, "Data", "Reactions", "ru.json");
        try
        {
            using var stream = File.OpenRead(file);
            return Read(stream);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            log?.Write(AppEvent.ReactionsFallback);
            using var backup = typeof(ReactionFiles).Assembly.GetManifestResourceStream("clipper.reactions.json")!;
            return Read(backup);
        }
    }

    public static ReactionLibrary Read(Stream stream)
    {
        static bool Valid(string[]? items) => items is { Length: > 0 } && !items.Any(string.IsNullOrWhiteSpace);
        var library = JsonSerializer.Deserialize<ReactionLibrary>(stream);
        if (library == null || !Valid(library.GenericPhrases) || !Valid(library.VpnPhrases)
            || !Valid(library.VpnKeywords) || library.VpnProbability is < 0 or > 1
            || library.Cooldowns == null || library.Cooldowns.Values.Any(s => s is < 0 or > 86400)
            || library.AppReactions is not { Length: > 0 }
            || library.AppReactions.Any(r => r == null || !Valid(r.Phrases) || !Valid(r.ProcessNames)
                || r.TitleKeywords == null || r.TitleKeywords.Any(string.IsNullOrWhiteSpace)
                || r.PathKeywords == null || r.PathKeywords.Any(string.IsNullOrWhiteSpace)
                || r.Probability is < 0 or > 1))
            throw new InvalidDataException("Invalid reaction catalog.");
        return library;
    }
}
