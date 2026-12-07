using System.IO;

namespace Pcio.Lighting.Core.Domain;

public static class LightingShowValidation
{
    public static void Validate(LightingShow show)
    {
        static void Require(bool valid, string message)
        {
            if (!valid) throw new InvalidDataException(message);
        }
        Require(show.Version == 1 && show.Id != Guid.Empty && !string.IsNullOrWhiteSpace(show.Name), "Show version, ID or name is invalid.");
        Require(double.IsFinite(show.DefaultTransitionSeconds) && show.DefaultTransitionSeconds >= 0, "Default transition duration must be finite and nonnegative.");
        Require(show.States is not null && show.Transitions is not null, "Show states and transitions are required.");
        var states = show.States!;
        var transitions = show.Transitions!;
        Require(states.All(state => state is not null && state.Id != Guid.Empty) && states.Select(state => state.Id).Distinct().Count() == states.Count, "State IDs must be unique and nonempty.");
        Require(transitions.All(transition => transition is not null && transition.Id != Guid.Empty) && transitions.Select(transition => transition.Id).Distinct().Count() == transitions.Count, "Transition IDs must be unique and nonempty.");
        var ids = states.Select(state => state.Id).ToHashSet();
        Require(show.StartStateId is null || ids.Contains(show.StartStateId.Value), "The starting state does not exist.");
        foreach (var state in states)
        {
            Require(!string.IsNullOrWhiteSpace(state.Name) && double.IsFinite(state.X) && double.IsFinite(state.Y)
                && double.IsFinite(state.Width) && double.IsFinite(state.Height) && state.Width > 0 && state.Height > 0, "A state has invalid name or canvas geometry.");
            Require(state.Scene is not null && state.Scene.Version == 1 && state.Scene.Fixtures is not null
                && state.Scene.MasterDimmer is not (< 0 or > 255), "A state contains invalid scene data.");
            var fixtures = state.Scene.Fixtures;
            Require(fixtures.All(fixture => fixture is not null && !string.IsNullOrWhiteSpace(fixture.Id)
                && !string.IsNullOrWhiteSpace(fixture.ProfileId) && fixture.Values is not null
                && fixture.Values.Length is >= 1 and <= 512 && fixture.StartAddress >= 1
                && fixture.StartAddress <= 513 - fixture.Values.Length && fixture.Values.All(value => value is >= 0 and <= 255)), "A state contains invalid fixture data.");
            Require(fixtures.Select(fixture => fixture.Id).Distinct(StringComparer.Ordinal).Count() == fixtures.Count, "Fixture IDs must be unique within a state.");
            var orderedFixtures = fixtures.OrderBy(fixture => fixture.StartAddress).ToArray();
            for (var index = 1; index < orderedFixtures.Length; index++)
                Require(orderedFixtures[index - 1].StartAddress + orderedFixtures[index - 1].Values.Length <= orderedFixtures[index].StartAddress, "Fixture ranges overlap within a state.");
        }
        foreach (var transition in transitions)
        {
            Require(ids.Contains(transition.SourceStateId) && ids.Contains(transition.DestinationStateId), "A transition references a missing state.");
            Require(!string.IsNullOrWhiteSpace(transition.Title) && double.IsFinite(transition.DurationSeconds) && transition.DurationSeconds >= 0
                && double.IsFinite(transition.HoldSeconds) && transition.HoldSeconds >= 0 && Enum.IsDefined(transition.Trigger), "A transition has invalid title, timing or trigger.");
            Require(transition.MinimumVisit is null or >= 1 && transition.MaximumVisit is null or >= 1
                && (transition.MinimumVisit is null || transition.MaximumVisit is null || transition.MinimumVisit <= transition.MaximumVisit), "A transition visit range is invalid.");
            Require(transition.Channels is not null && transition.Channels.All(channel => channel is not null
                && !string.IsNullOrWhiteSpace(channel.FixtureId) && !string.IsNullOrWhiteSpace(channel.ProfileId)
                && channel.Offset is >= 0 and < 512 && channel.From is >= 0 and <= 255 && channel.To is >= 0 and <= 255
                && Enum.IsDefined(channel.Interpolation)), "A transition contains invalid channel changes.");
            Require(transition.Channels.Select(channel => (channel.FixtureId, channel.Offset)).Distinct().Count() == transition.Channels.Count, "A transition contains duplicate channels.");
        }
        foreach (var group in transitions.GroupBy(transition => transition.SourceStateId))
        {
            var branches = group.ToArray();
            if (branches.Length < 2) continue;
            Require(branches.All(branch => branch.MinimumVisit.HasValue || branch.MaximumVisit.HasValue), "Multiple outgoing transitions must all have visit conditions.");
            var ordered = branches.OrderBy(branch => branch.MinimumVisit ?? 1).ToArray();
            for (var index = 1; index < ordered.Length; index++)
                Require(ordered[index - 1].MaximumVisit.HasValue && ordered[index - 1].MaximumVisit < (ordered[index].MinimumVisit ?? 1), "Outgoing visit conditions overlap.");
        }
    }
}
