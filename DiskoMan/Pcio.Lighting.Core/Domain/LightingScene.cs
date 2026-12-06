namespace Pcio.Lighting.Core.Domain;

public sealed class LightingScene
{
    public int Version { get; set; } = 1;
    public string Name { get; set; } = string.Empty;
    public DateTime SavedAt { get; set; }
    public int? MasterDimmer { get; set; }
    public List<FixtureSceneState> Fixtures { get; set; } = [];
}

public sealed class FixtureSceneState
{
    public string Id { get; set; } = string.Empty;
    public string ProfileId { get; set; } = string.Empty;
    public int StartAddress { get; set; }
    public int[] Values { get; set; } = [];
}
