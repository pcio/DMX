using System.Text.Json.Serialization;

namespace Pcio.Lighting.Core.Domain;

public sealed class LightingShow
{
    [JsonRequired] public int Version { get; set; } = 1;
    [JsonRequired] public Guid Id { get; set; } = Guid.NewGuid();
    [JsonRequired] public string Name { get; set; } = string.Empty;
    [JsonRequired] public double DefaultTransitionSeconds { get; set; } = 5;
    public Guid? StartStateId { get; set; }
    [JsonRequired] public List<ShowState> States { get; set; } = [];
    [JsonRequired] public List<ShowTransition> Transitions { get; set; } = [];
}

public sealed class ShowState
{
    [JsonRequired] public Guid Id { get; set; } = Guid.NewGuid();
    [JsonRequired] public string Name { get; set; } = string.Empty;
    [JsonRequired] public double X { get; set; }
    [JsonRequired] public double Y { get; set; }
    [JsonRequired] public double Width { get; set; } = 200;
    [JsonRequired] public double Height { get; set; } = 130;
    [JsonRequired] public LightingScene Scene { get; set; } = new();

    public static ShowState CopyScene(LightingScene scene, double x = 0, double y = 0)
    {
        ArgumentNullException.ThrowIfNull(scene);
        return new ShowState
        {
            Name = scene.Name, X = x, Y = y,
            Scene = new LightingScene
            {
                Version = scene.Version, Name = scene.Name, SavedAt = scene.SavedAt, MasterDimmer = scene.MasterDimmer,
                Fixtures = scene.Fixtures.Select(fixture => new FixtureSceneState
                {
                    Id = fixture.Id, ProfileId = fixture.ProfileId, StartAddress = fixture.StartAddress,
                    Values = (int[])fixture.Values.Clone()
                }).ToList()
            }
        };
    }
}

public enum ShowTrigger { Timer, Manual }
public enum ShowInterpolation { Linear, StepAtEnd, Curve }

public sealed class ShowTransition
{
    [JsonRequired] public Guid Id { get; set; } = Guid.NewGuid();
    [JsonRequired] public Guid SourceStateId { get; set; }
    [JsonRequired] public Guid DestinationStateId { get; set; }
    [JsonRequired] public string Title { get; set; } = string.Empty;
    [JsonRequired] public double DurationSeconds { get; set; }
    [JsonRequired] public ShowTrigger Trigger { get; set; }
    [JsonRequired] public double HoldSeconds { get; set; }
    public int? MinimumVisit { get; set; }
    public int? MaximumVisit { get; set; }
    [JsonRequired] public List<ShowChannelChange> Channels { get; set; } = [];
}

public sealed class ShowChannelChange
{
    [JsonRequired] public string FixtureId { get; set; } = string.Empty;
    [JsonRequired] public string ProfileId { get; set; } = string.Empty;
    [JsonRequired] public int Offset { get; set; }
    [JsonRequired] public int From { get; set; }
    [JsonRequired] public int To { get; set; }
    [JsonRequired] public ShowInterpolation Interpolation { get; set; } = ShowInterpolation.StepAtEnd;
}
