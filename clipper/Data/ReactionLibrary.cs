using clipper.Models;
using System.IO;
using System.Text.Json;

namespace clipper.Data;

internal sealed record ReactionLibrary(string[] GenericPhrases, AppReaction[] AppReactions,
    string[] VpnKeywords, string[] VpnPhrases, double VpnProbability, Dictionary<string, int> Cooldowns)
{
    internal static ReactionLibrary Load(string? file = null)
    {
        file ??= Path.Combine(AppContext.BaseDirectory, "Data", "Reactions", "ru.json");
        try
        {
            using var stream = File.OpenRead(file);
            return Read(stream);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            using var backup = typeof(ReactionLibrary).Assembly.GetManifestResourceStream("clipper.reactions.json")!;
            return Read(backup);
        }
    }

    internal static ReactionLibrary Read(Stream stream)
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
