using System.Text.Json;
using Pcio.Lighting.Core.Domain;

namespace Pcio.Lighting.Infrastructure.Persistence;

public sealed class FixtureProfileRepository
{
    public string DirectoryPath { get; }

    public FixtureProfileRepository(string? directoryPath = null)
    {
        DirectoryPath = directoryPath ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PcioLighting", "Profiles");
    }

    public IReadOnlyList<FixtureProfile> LoadAll()
    {
        var profiles = BuiltInFixtureProfiles.Create().ToList();
        if (!Directory.Exists(DirectoryPath)) return profiles;
        foreach (var file in Directory.EnumerateFiles(DirectoryPath, "*.json").Order())
        {
            try
            {
                var profile = FixtureProfileJson.Deserialize(File.ReadAllText(file));
                ValidateAddition(profile, profiles);
                profiles.Add(profile);
            }
            catch (JsonException exception)
            {
                throw new JsonException($"Profile '{Path.GetFileName(file)}': {exception.Message}", exception);
            }
        }
        return profiles;
    }

    public FixtureProfile Import(string filePath)
    {
        var profile = FixtureProfileJson.Deserialize(File.ReadAllText(filePath));
        ValidateAddition(profile, LoadAll());
        Directory.CreateDirectory(DirectoryPath);
        var target = Path.Combine(DirectoryPath, Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(target, FixtureProfileJson.Serialize(profile));
        return profile;
    }

    public void Export(FixtureProfile profile, string filePath) => File.WriteAllText(filePath, FixtureProfileJson.Serialize(profile));

    private static void ValidateAddition(FixtureProfile profile, IEnumerable<FixtureProfile> profiles)
    {
        var existing = profiles.FirstOrDefault(existing => existing.Id == profile.Id || existing.Family == profile.Family && existing.Mode == profile.Mode);
        if (existing is not null)
        {
            throw new JsonException($"Profile already found: {existing.DisplayName} (ID: {existing.Id}). Nothing changed. Existing IDs and family/mode pairs cannot be overwritten.");
        }
        if (profile.Family == "QTX PAR-100" && profile.RedOffset is not null && profile.GreenOffset is not null && profile.BlueOffset is not null) return;
        if (profile.Family == "Eurolite TMH-13" && profile.DimmerOffset is not null) return;
        throw new JsonException("Custom profiles currently support PAR-100 RGB and TMH-13 dimmer modes only. Other families, including custom Tetra layouts, need a verified blackout strategy before use.");
    }
}
