using System.Collections.ObjectModel;
using Pcio.Lighting.Core.Abstractions;
using Pcio.Lighting.Core.Domain;

namespace Pcio.Lighting.Engine.Services;

public sealed class DmxOutputCoordinator
{
    private readonly byte[] _values = new byte[512];
    private readonly IDmxOutput _output;
    private int _masterDimmer = 255;
    private bool _updatingChannels;

    public DmxOutputCoordinator(IDmxOutput? output = null, IEnumerable<FixtureProfile>? profiles = null)
    {
        _output = output ?? new SimulatedDmxOutput();
        Profiles = profiles is null ? BuiltInFixtureProfiles.Create() : new ObservableCollection<FixtureProfile>(profiles);
        UniverseChannels = new ObservableCollection<DmxSlotState>(
            Enumerable.Range(1, 512).Select(address => new DmxSlotState(address)));

        Fixtures = new ObservableCollection<FixtureInstance>
        {
            CreateFixture("par-left", "PAR 100 · Left", "QTX PAR-100", "7-channel", 1),
            CreateFixture("par-right", "PAR 100 · Right", "QTX PAR-100", "7-channel", 8),
            CreateFixture("tmh", "TMH-13", "Eurolite TMH-13", "11-channel", 15),
            CreateFixture("tetra", "QTX Tetra", "QTX Tetra", "11-channel", 26)
        };

        foreach (var fixture in Fixtures)
        {
            InitializeChannels(fixture);
            RefreshFixture(fixture);
        }
    }

    public ObservableCollection<FixtureProfile> Profiles { get; }
    public ObservableCollection<FixtureInstance> Fixtures { get; }
    public ObservableCollection<DmxSlotState> UniverseChannels { get; }
    public int MasterDimmer => _masterDimmer;
    public event EventHandler? StateChanged;

    public bool TrySetProfile(FixtureInstance fixture, FixtureProfile profile, out string error)
    {
        if (fixture.Profile.Family != profile.Family)
        {
            error = "Choose a profile from the same fixture family.";
            return false;
        }

        if (!IsRangeValid(fixture.StartAddress, profile.ChannelCount))
        {
            error = "This profile would extend beyond DMX channel 512.";
            return false;
        }

        if (Fixtures.Any(other => other != fixture && Overlaps(fixture.StartAddress, profile.ChannelCount, other.StartAddress, other.ChannelCount)))
        {
            error = "This profile would overlap another fixture's DMX address range.";
            return false;
        }

        ClearFixtureOutput(fixture);
        fixture.Profile = profile;
        fixture.NotifyProfileChanged();
        InitializeChannels(fixture);
        RefreshFixture(fixture);
        StateChanged?.Invoke(this, EventArgs.Empty);
        error = string.Empty;
        return true;
    }

    public bool TrySetAddress(FixtureInstance fixture, int address, out string error)
    {
        if (!IsRangeValid(address, fixture.ChannelCount))
        {
            error = "Start address must be 1–512 and the full fixture must fit in the universe.";
            return false;
        }

        if (Fixtures.Any(other => other != fixture && Overlaps(address, fixture.ChannelCount, other.StartAddress, other.ChannelCount)))
        {
            error = "That address overlaps another fixture.";
            return false;
        }

        ClearFixtureOutput(fixture);
        fixture.StartAddress = address;
        WriteFixtureOutput(fixture);
        fixture.NotifyProfileChanged();
        RefreshFixture(fixture);
        StateChanged?.Invoke(this, EventArgs.Empty);
        error = string.Empty;
        return true;
    }

    public void SetMasterDimmer(int value)
    {
        _masterDimmer = Math.Clamp(value, 0, 255);
        foreach (var fixture in Fixtures)
        {
            WriteFixtureOutput(fixture);
            RefreshFixture(fixture);
        }

        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Blackout() => SetMasterDimmer(0);

    public LightingScene CreateScene(string name) => new()
    {
        Name = name,
        SavedAt = DateTime.Now,
        MasterDimmer = _masterDimmer,
        Fixtures = Fixtures.Select(fixture => new FixtureSceneState
        {
            Id = fixture.Id,
            ProfileId = fixture.Profile.Id,
            StartAddress = fixture.StartAddress,
            Values = fixture.Channels.Select(channel => channel.Value).ToArray()
        }).ToList()
    };

    public bool TryRecallScene(LightingScene scene, out string error, bool useFullMaster = false)
    {
        if (scene.Version != 1 || scene.Fixtures.Count != Fixtures.Count || scene.MasterDimmer is < 0 or > 255)
        {
            error = "This scene is incompatible with the current fixture setup.";
            return false;
        }

        var proposed = new List<(FixtureInstance Fixture, FixtureProfile Profile, FixtureSceneState State)>();
        foreach (var fixture in Fixtures)
        {
            var state = scene.Fixtures.FirstOrDefault(item => item.Id == fixture.Id);
            var profile = state is null ? null : Profiles.FirstOrDefault(item => item.Id == state.ProfileId);
            if (state is null || profile is null || profile.Family != fixture.Profile.Family || state.Values.Length != profile.ChannelCount)
            {
                error = $"Scene data for {fixture.Name} is missing or incompatible.";
                return false;
            }

            if (profile.Channels.Any(channel => state.Values[channel.Offset] < channel.Minimum || state.Values[channel.Offset] > channel.Maximum))
            {
                error = $"Scene values for {fixture.Name} are outside the profile's channel limits.";
                return false;
            }

            if (!IsRangeValid(state.StartAddress, profile.ChannelCount))
            {
                error = $"The saved address for {fixture.Name} is outside the DMX universe.";
                return false;
            }

            proposed.Add((fixture, profile, state));
        }

        for (var i = 0; i < proposed.Count; i++)
        {
            for (var j = i + 1; j < proposed.Count; j++)
            {
                if (Overlaps(proposed[i].State.StartAddress, proposed[i].Profile.ChannelCount,
                    proposed[j].State.StartAddress, proposed[j].Profile.ChannelCount))
                {
                    error = "The scene contains overlapping fixture address ranges.";
                    return false;
                }
            }
        }

        if (useFullMaster)
        {
            _masterDimmer = 255;
        }

        foreach (var fixture in Fixtures)
        {
            ClearFixtureOutput(fixture);
        }

        foreach (var item in proposed)
        {
            item.Fixture.Profile = item.Profile;
            item.Fixture.StartAddress = item.State.StartAddress;
            item.Fixture.NotifyProfileChanged();
            InitializeChannels(item.Fixture, item.State.Values);
            RefreshFixture(item.Fixture);
        }

        StateChanged?.Invoke(this, EventArgs.Empty);
        error = string.Empty;
        return true;
    }

    public byte[] SnapshotUniverse() => (byte[])_values.Clone();

    public void TransmitFrame() => _output.SendFrame(_values);

    public void ApplyShowValues(IReadOnlyList<FixtureSceneState> values)
    {
        var frame = new ShowFrameComposer(Fixtures).ComposeRawFrame(values);
        _updatingChannels = true;
        try
        {
            foreach (var fixture in Fixtures)
                for (var offset = 0; offset < fixture.ChannelCount; offset++)
                    fixture.Channels[offset].Value = frame[fixture.StartAddress - 1 + offset];
        }
        finally { _updatingChannels = false; }
        foreach (var fixture in Fixtures)
        {
            WriteFixtureOutput(fixture);
            RefreshFixture(fixture);
        }
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public void SetChannelValues(FixtureInstance fixture, IReadOnlyDictionary<int, int> values)
    {
        if (!Fixtures.Contains(fixture)) throw new ArgumentException("The fixture is not in this rig.", nameof(fixture));
        if (values.Keys.Any(offset => offset < 0 || offset >= fixture.ChannelCount))
            throw new ArgumentOutOfRangeException(nameof(values), "Channel offsets must be inside the fixture profile.");
        _updatingChannels = true;
        try
        {
            foreach (var (offset, value) in values) fixture.Channels[offset].Value = value;
        }
        finally
        {
            _updatingChannels = false;
            WriteFixtureOutput(fixture);
            RefreshFixture(fixture);
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private FixtureInstance CreateFixture(string id, string name, string family, string mode, int address)
    {
        var profile = Profiles.SingleOrDefault(item => item.Family == family && item.Mode == mode)
            ?? throw new InvalidOperationException($"No fixture profile is registered for '{family}' in '{mode}' mode.");
        return new FixtureInstance(id, name, profile, address);
    }

    private void InitializeChannels(FixtureInstance fixture, IReadOnlyList<int>? values = null)
    {
        var wasUpdatingChannels = _updatingChannels;
        _updatingChannels = true;
        try
        {
            fixture.Channels.Clear();
            foreach (var definition in fixture.Profile.Channels)
            {
                var channel = new FixtureChannelState(definition, (changed, value) => OnChannelChanged(fixture, changed, value));
                fixture.Channels.Add(channel);
                if (values is not null && definition.Offset < values.Count)
                {
                    channel.Value = values[definition.Offset];
                }
            }
        }
        finally
        {
            _updatingChannels = wasUpdatingChannels;
        }

        WriteFixtureOutput(fixture);
    }

    private void OnChannelChanged(FixtureInstance fixture, FixtureChannelState channel, int value)
    {
        if (_updatingChannels) return;
        WriteSlot(fixture.StartAddress + channel.Offset, GetOutputValue(fixture, channel));
        RefreshFixture(fixture);
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    private void WriteFixtureOutput(FixtureInstance fixture)
    {
        foreach (var channel in fixture.Channels)
        {
            WriteSlot(fixture.StartAddress + channel.Offset, GetOutputValue(fixture, channel));
        }
    }

    private byte GetOutputValue(FixtureInstance fixture, FixtureChannelState channel)
    {
        if (_masterDimmer == 0)
        {
            if (fixture.Profile.Family == "QTX Tetra" && (channel.Offset <= 4 || channel.Offset is >= 6 and <= 10))
            {
                return 0;
            }

            if (fixture.Profile.DimmerOffset == channel.Offset ||
                fixture.Profile.DimmerOffset is null && channel.Offset is var offset &&
                (offset == fixture.Profile.RedOffset || offset == fixture.Profile.GreenOffset || offset == fixture.Profile.BlueOffset))
            {
                return 0;
            }
        }

        if (fixture.Profile.DimmerOffset == channel.Offset ||
            fixture.Profile.DimmerOffset is null && channel.Offset is var componentOffset &&
            (componentOffset == fixture.Profile.RedOffset || componentOffset == fixture.Profile.GreenOffset || componentOffset == fixture.Profile.BlueOffset))
        {
            return (byte)((channel.Value * _masterDimmer + 127) / 255);
        }

        return (byte)channel.Value;
    }

    private void ClearFixtureOutput(FixtureInstance fixture)
    {
        foreach (var channel in fixture.Channels)
        {
            WriteSlot(fixture.StartAddress + channel.Offset, 0);
        }
    }

    private void WriteSlot(int address, byte value)
    {
        if (address is < 1 or > 512)
        {
            return;
        }

        _values[address - 1] = value;
        UniverseChannels[address - 1].Value = value;
    }

    private static bool IsRangeValid(int startAddress, int channelCount) =>
        startAddress >= 1 && channelCount > 0 && startAddress + channelCount - 1 <= 512;

    private static bool Overlaps(int firstStart, int firstCount, int secondStart, int secondCount) =>
        firstStart <= secondStart + secondCount - 1 && secondStart <= firstStart + firstCount - 1;

    private void RefreshFixture(FixtureInstance fixture)
    {
        fixture.Summary = SummaryGenerator.Create(fixture, _masterDimmer);
        fixture.PreviewColor = SummaryGenerator.GetPreviewColor(fixture, _masterDimmer);
    }
}
