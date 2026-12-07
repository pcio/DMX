using System.Collections.ObjectModel;
using Pcio.Lighting.Core.Domain;

namespace Pcio.Lighting.App.ViewModels;

public sealed class ShowStateEditorViewModel
{
    public ShowStateEditorViewModel(ShowState state, IEnumerable<FixtureProfile> profiles, IEnumerable<FixtureInstance> rig)
    {
        ArgumentNullException.ThrowIfNull(state);
        Draft = ShowState.CopyScene(state.Scene);
        Draft.Name = state.Name;
        var profileById = profiles.ToDictionary(profile => profile.Id);
        var rigById = rig.ToDictionary(fixture => fixture.Id);
        foreach (var snapshot in Draft.Scene.Fixtures)
        {
            rigById.TryGetValue(snapshot.Id, out var liveFixture);
            profileById.TryGetValue(snapshot.ProfileId, out var profile);
            var issues = new List<string>();
            if (liveFixture is null) issues.Add("Fixture is missing from the current rig");
            else if (liveFixture.Profile.Id != snapshot.ProfileId) issues.Add($"Current rig uses {liveFixture.Profile.DisplayName}, not this saved profile");
            if (profile is null) issues.Add("Saved profile is unavailable");
            else if (snapshot.Values.Length != profile.ChannelCount) issues.Add("Channel count does not match the saved profile");
            else if (profile.Channels.Any(channel => snapshot.Values[channel.Offset] < channel.Minimum || snapshot.Values[channel.Offset] > channel.Maximum))
                issues.Add("Saved values are outside the profile limits");
            var fixture = new ShowStateFixtureEditor(snapshot, liveFixture?.Name ?? snapshot.Id, profile, issues);
            Fixtures.Add(fixture);
        }
    }

    public ShowState Draft { get; }
    public ObservableCollection<ShowStateFixtureEditor> Fixtures { get; } = [];
}

public sealed class ShowStateFixtureEditor
{
    public ShowStateFixtureEditor(FixtureSceneState snapshot, string name, FixtureProfile? profile, IReadOnlyList<string> issues)
    {
        Name = name;
        ProfileName = profile?.DisplayName ?? snapshot.ProfileId;
        Warning = string.Join(". ", issues);
        if (profile is null || snapshot.Values.Length != profile.ChannelCount || profile.Channels.Any(channel => snapshot.Values[channel.Offset] < channel.Minimum || snapshot.Values[channel.Offset] > channel.Maximum)) return;
        foreach (var definition in profile.Channels)
        {
            var channel = new FixtureChannelState(definition, (changed, value) => snapshot.Values[changed.Offset] = value);
            channel.Value = snapshot.Values[definition.Offset];
            Channels.Add(channel);
        }
    }
    public string Name { get; }
    public string ProfileName { get; }
    public string Warning { get; }
    public ObservableCollection<FixtureChannelState> Channels { get; } = [];
}
