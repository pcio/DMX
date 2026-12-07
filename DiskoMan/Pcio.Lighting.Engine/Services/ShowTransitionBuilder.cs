using System.IO;
using Pcio.Lighting.Core.Domain;

namespace Pcio.Lighting.Engine.Services;

public static class ShowTransitionBuilder
{
    public static ShowTransition Create(ShowState source, ShowState destination, double duration, IEnumerable<FixtureProfile> profiles)
    {
        var transition = new ShowTransition
        {
            SourceStateId = source.Id, DestinationStateId = destination.Id,
            Title = $"{source.Name} to {destination.Name}", DurationSeconds = duration
        };
        var profileMap = profiles.ToDictionary(profile => profile.Id);
        foreach (var from in source.Scene.Fixtures)
        {
            var to = destination.Scene.Fixtures.FirstOrDefault(item => item.Id == from.Id);
            if (to is null || to.ProfileId != from.ProfileId || to.Values.Length != from.Values.Length)
                throw new InvalidDataException($"Fixture '{from.Id}' differs between the two states. Resolve fixture/profile differences before creating a transition.");
            if (!profileMap.TryGetValue(from.ProfileId, out var profile) || profile.ChannelCount != from.Values.Length)
                throw new InvalidDataException($"Profile '{from.ProfileId}' is missing or incompatible.");
            for (var index = 0; index < from.Values.Length; index++)
            {
                var definition = profile.Channels[index];
                if (from.Values[index] < definition.Minimum || from.Values[index] > definition.Maximum ||
                    to.Values[index] < definition.Minimum || to.Values[index] > definition.Maximum)
                    throw new InvalidDataException($"Fixture '{from.Id}' / {definition.Name} has a state value outside profile limits.");
                if (from.Values[index] == to.Values[index]) continue;
                transition.Channels.Add(new ShowChannelChange
                {
                    FixtureId = from.Id, ProfileId = from.ProfileId, Offset = index,
                    From = from.Values[index], To = to.Values[index], Interpolation = DefaultInterpolation(profile, index)
                });
            }
        }
        if (source.Scene.Fixtures.Count != destination.Scene.Fixtures.Count)
            throw new InvalidDataException("The two states have different fixtures. Resolve the mismatch before creating a transition.");
        ValidateChannels(transition, source, destination, profileMap);
        return transition;
    }

    public static ShowInterpolation DefaultInterpolation(FixtureProfile profile, int offset)
    {
        // Only single-byte RGB and dimmer semantics are known to be continuous.
        var definition = profile.Channels[offset];
        var isFine = profile.Channels.Any(channel => channel.FineOffset == offset);
        return !isFine && definition.FineOffset is null && (offset == profile.RedOffset || offset == profile.GreenOffset || offset == profile.BlueOffset || offset == profile.DimmerOffset)
            ? ShowInterpolation.Linear : ShowInterpolation.StepAtEnd;
    }

    public static void ValidateChannels(ShowTransition transition, ShowState source, ShowState destination, IReadOnlyDictionary<string, FixtureProfile> profiles)
    {
        foreach (var change in transition.Channels)
        {
            var from = source.Scene.Fixtures.FirstOrDefault(item => item.Id == change.FixtureId);
            var to = destination.Scene.Fixtures.FirstOrDefault(item => item.Id == change.FixtureId);
            if (from is null || to is null || from.ProfileId != change.ProfileId || to.ProfileId != change.ProfileId ||
                !profiles.TryGetValue(change.ProfileId, out var profile) || from.Values.Length != profile.ChannelCount || to.Values.Length != profile.ChannelCount ||
                change.Offset < 0 || change.Offset >= profile.ChannelCount)
                throw new InvalidDataException($"Transition channel '{change.FixtureId}' offset {change.Offset} is incompatible with its states or profile.");
            var definition = profile.Channels[change.Offset];
            if (change.From < definition.Minimum || change.From > definition.Maximum || change.To < definition.Minimum || change.To > definition.Maximum)
                throw new InvalidDataException($"Transition channel '{change.FixtureId}' / {definition.Name} is outside profile limits.");
            if (change.Interpolation == ShowInterpolation.Linear && DefaultInterpolation(profile, change.Offset) != ShowInterpolation.Linear)
                throw new InvalidDataException($"Transition channel '{change.FixtureId}' / {definition.Name} is not known to be safe for linear interpolation. Use StepAtEnd.");
        }
    }
}
