using clipper.Models;
using System.IO;
using System.Text.Json;

namespace clipper.Services
{
    public static class ArchetypeFiles
    {
        public static IReadOnlyList<string> GetAvailableArchetypeIds()
        {
            string folder = Path.Combine(
                AppContext.BaseDirectory,
                "Archetypes"
            );

            return Directory
                .GetFiles(folder, "*.json")
                .Select(Path.GetFileNameWithoutExtension)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Cast<string>()
                .ToList();
        }
        public static ArchetypeDefinition Load(string id)
        {
            string path = Path.Combine(
                AppContext.BaseDirectory,
                "Archetypes",
                $"{id}.json"
            );

            if (!File.Exists(path))
            {
                throw new FileNotFoundException(
                    $"Archetype '{id}' not found.",
                    path
                );
            }

            string json = File.ReadAllText(path);

            ArchetypeDefinition? definition =  JsonSerializer.Deserialize<ArchetypeDefinition>(json, new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true
                    }
                );

            if (definition?.Id != id || string.IsNullOrWhiteSpace(definition.DisplayName) ||
                definition.Sprites == null || definition.Behavior?.WakeTriggers == null ||
                definition.Sprites.Eyes is { ProceduralLids: true, LidColor: null } ||
                definition.Behavior.WakeTriggers.Any(string.IsNullOrWhiteSpace) ||
                definition.Behavior.CooldownMultiplier is < 0 or > 100)
                throw new InvalidDataException($"Invalid archetype '{id}'.");
            return definition;
        }
    }
}
