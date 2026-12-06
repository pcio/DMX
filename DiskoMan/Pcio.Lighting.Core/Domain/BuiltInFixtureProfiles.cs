using System.Collections.ObjectModel;

namespace Pcio.Lighting.Core.Domain;

public static class BuiltInFixtureProfiles
{
    public static ObservableCollection<FixtureProfile> Create()
    {
        var assembly = typeof(BuiltInFixtureProfiles).Assembly;
        var profiles = new ObservableCollection<FixtureProfile>();
        foreach (var resource in assembly.GetManifestResourceNames().Where(name => name.Contains(".Profiles.") && name.EndsWith(".json", StringComparison.Ordinal)).Order())
        {
            using var stream = assembly.GetManifestResourceStream(resource)
                ?? throw new InvalidOperationException($"Missing built-in profile resource '{resource}'.");
            using var reader = new StreamReader(stream);
            profiles.Add(FixtureProfileJson.Deserialize(reader.ReadToEnd()));
        }
        if (profiles.Count != 5 || profiles.Select(profile => profile.Id).Distinct().Count() != profiles.Count)
        {
            throw new InvalidOperationException("The built-in fixture profile library is incomplete or has duplicate IDs.");
        }
        return profiles;
    }
}
