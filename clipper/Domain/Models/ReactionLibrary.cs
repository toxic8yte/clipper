using clipper.Models;

namespace clipper.Data;

public sealed record ReactionLibrary(string[] GenericPhrases, AppReaction[] AppReactions,
    string[] VpnKeywords, string[] VpnPhrases, double VpnProbability, Dictionary<string, int> Cooldowns);
