using System.IO;
using Pcio.Lighting.Core.Domain;

namespace Pcio.Lighting.Engine.Services;

public enum ShowIssueSeverity { Error, Warning }
public sealed record ShowReadinessIssue(ShowIssueSeverity Severity, string Message, Guid? StateId = null, Guid? TransitionId = null)
{
    public string Display => $"{Severity.ToString().ToUpperInvariant()} · {Message}";
}

public static class ShowReadiness
{
    public static IReadOnlyList<ShowReadinessIssue> Analyze(LightingShow show, IEnumerable<FixtureProfile> profiles, IEnumerable<FixtureInstance> fixtures)
    {
        ArgumentNullException.ThrowIfNull(show);
        var issues = new List<ShowReadinessIssue>();
        void Error(string message, Guid? state = null, Guid? transition = null) => issues.Add(new(ShowIssueSeverity.Error, message, state, transition));
        void Warn(string message, Guid? state = null, Guid? transition = null) => issues.Add(new(ShowIssueSeverity.Warning, message, state, transition));
        try { LightingShowValidation.Validate(show); }
        catch (InvalidDataException ex) { Error($"Invalid show structure: {ex.Message}"); return issues; }
        if (show.StartStateId is null) Error("No starting state is defined.");
        var profileMap = profiles.ToDictionary(profile => profile.Id);
        var live = fixtures.ToDictionary(fixture => fixture.Id);
        var stateMap = show.States.ToDictionary(state => state.Id);
        foreach (var state in show.States)
        {
            var snapshotIds = state.Scene.Fixtures.Select(fixture => fixture.Id).ToHashSet();
            foreach (var extra in live.Values.Where(fixture => !snapshotIds.Contains(fixture.Id)))
                Warn($"State '{state.Name}' does not include live fixture '{extra.Name}' ({extra.Id}); future output behavior for it is undefined.", state.Id);
            foreach (var fixture in state.Scene.Fixtures)
            {
                var label = $"State '{state.Name}', fixture '{fixture.Id}'";
                if (!live.TryGetValue(fixture.Id, out var current)) Error($"{label}: fixture is missing from the current rig.", state.Id);
                else
                {
                    if (current.Profile.Id != fixture.ProfileId) Error($"{label}: saved profile '{fixture.ProfileId}' differs from live profile '{current.Profile.Id}'.", state.Id);
                    if (current.StartAddress != fixture.StartAddress) Error($"{label}: saved address {fixture.StartAddress} differs from live address {current.StartAddress}.", state.Id);
                }
                if (!profileMap.TryGetValue(fixture.ProfileId, out var profile)) { Error($"{label}: profile '{fixture.ProfileId}' is unavailable.", state.Id); continue; }
                if (fixture.Values.Length != profile.ChannelCount) { Error($"{label}: saved channel count does not match profile '{profile.Id}'.", state.Id); continue; }
                for (var index = 0; index < fixture.Values.Length; index++)
                {
                    var channel = profile.Channels[index];
                    if (fixture.Values[index] < channel.Minimum || fixture.Values[index] > channel.Maximum)
                        Error($"{label}, channel '{channel.Name}': value {fixture.Values[index]} is outside profile limits.", state.Id);
                }
                var uncertain = profile.Channels.Where(channel => channel.Offset != profile.RedOffset && channel.Offset != profile.GreenOffset && channel.Offset != profile.BlueOffset && channel.Offset != profile.DimmerOffset).Select(channel => channel.Name).ToArray();
                if (uncertain.Length > 0) Warn($"{label}: physical behavior of {string.Join(", ", uncertain)} is not verified by the simulator. Check the fixture manual and hardware safely.", state.Id);
            }
        }
        foreach (var edge in show.Transitions)
        {
            var source = stateMap[edge.SourceStateId]; var destination = stateMap[edge.DestinationStateId];
            try
            {
                var differences = ShowTransitionBuilder.Create(source, destination, edge.DurationSeconds, profileMap.Values);
                ShowTransitionBuilder.ValidateChannels(edge, source, destination, profileMap);
                foreach (var change in differences.Channels.Where(change => !edge.Channels.Any(row => row.FixtureId == change.FixtureId && row.Offset == change.Offset)))
                    Warn($"Transition '{edge.Title}': fixture '{change.FixtureId}' channel {change.Offset + 1} differs between states but is not in the transition; it switches on state entry.", transition: edge.Id);
                foreach (var row in edge.Channels)
                {
                    var from = source.Scene.Fixtures.Single(fixture => fixture.Id == row.FixtureId).Values[row.Offset];
                    var to = destination.Scene.Fixtures.Single(fixture => fixture.Id == row.FixtureId).Values[row.Offset];
                    if (row.From != from || row.To != to)
                        Warn($"Transition '{edge.Title}': fixture '{row.FixtureId}' channel {row.Offset + 1} uses {row.From} → {row.To}, but its states use {from} → {to}; values may jump.", transition: edge.Id);
                }
            }
            catch (InvalidDataException ex) { Error($"Transition '{edge.Title}': {ex.Message}", transition: edge.Id); }
            if (edge.Channels.Any(row => row.Interpolation == ShowInterpolation.Curve)) Error($"Transition '{edge.Title}' uses unsupported curve interpolation.", transition: edge.Id);
        }
        foreach (var group in show.Transitions.GroupBy(edge => edge.SourceStateId))
            if (ShowGraphAnalysis.HasUncoveredVisits(group)) Warn($"State '{stateMap[group.Key].Name}' has uncovered visit counts and may wait indefinitely.", group.Key);
        foreach (var edgeId in ShowGraphAnalysis.InstantCycleTransitions(show))
        {
            var edge = show.Transitions.Single(item => item.Id == edgeId);
            Error($"Transition '{edge.Title}' is part of an automatic zero-time cycle. Add a hold or duration; conditional cycles are conservatively flagged.", transition: edge.Id);
        }
        return issues;
    }
}
