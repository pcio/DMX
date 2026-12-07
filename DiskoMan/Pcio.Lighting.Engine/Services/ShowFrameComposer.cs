using System.IO;
using Pcio.Lighting.Core.Domain;

namespace Pcio.Lighting.Engine.Services;

/// <summary>Composes raw show values into a complete DMX universe without sending it.</summary>
public sealed class ShowFrameComposer
{
    private readonly Dictionary<string, PatchEntry> _patch;

    public ShowFrameComposer(IEnumerable<FixtureInstance> fixtures)
    {
        ArgumentNullException.ThrowIfNull(fixtures);
        _patch = new Dictionary<string, PatchEntry>(StringComparer.Ordinal);
        var occupied = new bool[512];
        foreach (var fixture in fixtures)
        {
            var profile = fixture.Profile;
            if (fixture.StartAddress < 1 || profile.ChannelCount < 1 || fixture.StartAddress > 513 - profile.ChannelCount)
                throw new InvalidDataException($"Fixture '{fixture.Id}' does not fit in the DMX universe.");
            if (!_patch.TryAdd(fixture.Id, new PatchEntry(fixture.StartAddress, profile)))
                throw new InvalidDataException($"The rig contains duplicate fixture ID '{fixture.Id}'.");
            for (var index = fixture.StartAddress - 1; index < fixture.StartAddress - 1 + profile.ChannelCount; index++)
            {
                if (occupied[index]) throw new InvalidDataException($"Fixture '{fixture.Id}' overlaps another fixture in the rig.");
                occupied[index] = true;
            }
        }
    }

    public byte[] ComposeRawFrame(IEnumerable<FixtureSceneState> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var frame = new byte[512];
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var fixture in values)
        {
            if (!seen.Add(fixture.Id)) throw new InvalidDataException($"Show values contain duplicate fixture ID '{fixture.Id}'.");
            if (!_patch.TryGetValue(fixture.Id, out var patch)) throw new InvalidDataException($"Fixture '{fixture.Id}' is not in the rig.");
            if (fixture.ProfileId != patch.Profile.Id || fixture.StartAddress != patch.Address || fixture.Values.Length != patch.Profile.ChannelCount)
                throw new InvalidDataException($"Fixture '{fixture.Id}' does not match the rig profile, address or channel count.");
            for (var offset = 0; offset < fixture.Values.Length; offset++)
            {
                var value = fixture.Values[offset];
                var channel = patch.Profile.Channels[offset];
                if (value < channel.Minimum || value > channel.Maximum || value is < 0 or > 255)
                    throw new InvalidDataException($"Fixture '{fixture.Id}' channel {offset + 1} is outside its profile limits.");
                frame[patch.Address - 1 + offset] = (byte)value;
            }
        }
        if (seen.Count != _patch.Count)
            throw new InvalidDataException("Show values do not include every fixture in the rig.");
        return frame;
    }

    private sealed record PatchEntry(int Address, FixtureProfile Profile);
}
