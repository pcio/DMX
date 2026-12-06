using System.Text.Json;
using Pcio.Lighting.Core.Domain;

namespace Pcio.Lighting.Infrastructure.Persistence;

public static class SceneRepository
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static string DirectoryPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PcioLighting", "Scenes");

    public static IReadOnlyList<LightingScene> LoadAll()
    {
        if (!Directory.Exists(DirectoryPath))
        {
            return [];
        }

        var scenes = new List<LightingScene>();
        foreach (var file in Directory.EnumerateFiles(DirectoryPath, "*.json"))
        {
            var scene = JsonSerializer.Deserialize<LightingScene>(File.ReadAllText(file), Options);
            if (scene is not null && scene.Version == 1 && !string.IsNullOrWhiteSpace(scene.Name))
            {
                scenes.Add(scene);
            }
        }

        return scenes.OrderBy(scene => scene.Name).ToArray();
    }

    public static void Save(LightingScene scene)
    {
        Directory.CreateDirectory(DirectoryPath);
        var safeName = string.Concat(scene.Name.Select(character => Path.GetInvalidFileNameChars().Contains(character) ? '_' : character));
        File.WriteAllText(Path.Combine(DirectoryPath, safeName + ".json"), JsonSerializer.Serialize(scene, Options));
    }
}
