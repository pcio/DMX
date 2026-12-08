using System.IO;
using System.Text.Json;
using Pcio.Lighting.Core.Domain;

namespace Pcio.Lighting.Engine.Services;

/// <summary>Evaluates an isolated show snapshot; it never connects to or publishes DMX output.</summary>
public sealed class ShowRunner
{
    private const int MaximumTransitionsPerAdvance = 10000;
    private readonly LightingShow _show;
    private readonly Dictionary<Guid, ShowState> _states;
    private readonly Dictionary<Guid, long> _visits = [];
    private Dictionary<string, int[]> _values = [];
    private double _elapsed;
    private ShowTransition? _transition;

    public ShowRunner(LightingShow show, IEnumerable<FixtureProfile> profiles)
    {
        ArgumentNullException.ThrowIfNull(show);
        _show = JsonSerializer.Deserialize<LightingShow>(JsonSerializer.Serialize(show)) ?? throw new InvalidDataException("Could not copy the show.");
        LightingShowValidation.Validate(_show);
        if (_show.StartStateId is null) throw new InvalidDataException("The show needs a starting state before it can be simulated.");
        _states = _show.States.ToDictionary(state => state.Id);
        var profileMap = profiles.ToDictionary(profile => profile.Id);
        foreach (var state in _show.States)
            foreach (var fixture in state.Scene.Fixtures)
            {
                if (!profileMap.TryGetValue(fixture.ProfileId, out var profile) || fixture.Values.Length != profile.ChannelCount)
                    throw new InvalidDataException($"State '{state.Name}' has a missing or incompatible profile '{fixture.ProfileId}'.");
                for (var offset = 0; offset < fixture.Values.Length; offset++)
                    if (fixture.Values[offset] < profile.Channels[offset].Minimum || fixture.Values[offset] > profile.Channels[offset].Maximum)
                        throw new InvalidDataException($"State '{state.Name}', fixture '{fixture.Id}' has a channel outside its profile limits.");
            }
        var warnings = new List<string>();
        foreach (var edge in _show.Transitions)
        {
            var source = _states[edge.SourceStateId]; var destination = _states[edge.DestinationStateId];
            var differences = ShowTransitionBuilder.Create(source, destination, edge.DurationSeconds, profileMap.Values);
            ShowTransitionBuilder.ValidateChannels(edge, source, destination, profileMap);
            if (edge.Channels.Any(channel => channel.Interpolation == ShowInterpolation.Curve))
                throw new InvalidDataException($"Transition '{edge.Title}' uses a curve, which is not supported by the simulator.");
            if (differences.Channels.Any(change => !edge.Channels.Any(channel => channel.FixtureId == change.FixtureId && channel.Offset == change.Offset)) ||
                edge.Channels.Any(channel => source.Scene.Fixtures.Single(fixture => fixture.Id == channel.FixtureId).Values[channel.Offset] != channel.From ||
                    destination.Scene.Fixtures.Single(fixture => fixture.Id == channel.FixtureId).Values[channel.Offset] != channel.To))
                warnings.Add($"'{edge.Title}' has custom or missing channel endpoints; unlisted values switch on entry to the destination.");
        }
        foreach (var group in _show.Transitions.GroupBy(edge => edge.SourceStateId))
        {
            if (ShowGraphAnalysis.HasUncoveredVisits(group)) warnings.Add($"State '{_states[group.Key].Name}' has uncovered visit counts and may wait indefinitely.");
        }
        RejectInstantCycles();
        Warnings = warnings.AsReadOnly();
        Reset();
    }

    public IReadOnlyList<string> Warnings { get; }
    public Guid CurrentStateId { get; private set; }
    public string CurrentStateName => _states[CurrentStateId].Name;
    public Guid? ActiveTransitionId => _transition?.Id;
    public string? ActiveTransitionTitle => _transition?.Title;
    public double ElapsedSeconds => _elapsed;
    public double TransitionProgress => _transition is null ? 0 : _transition.DurationSeconds == 0 ? 1 : Math.Clamp(_elapsed / _transition.DurationSeconds, 0, 1);
    public long CurrentVisit => _visits[CurrentStateId];
    public ShowTrigger? AvailableTrigger => _transition is null ? Eligible()?.Trigger : null;
    public string Status => _transition is not null ? $"Transition: {_transition.Title}" : Eligible() is { Trigger: ShowTrigger.Manual } ? "Waiting for manual trigger" : Eligible() is { } ? "Waiting for timer" : "No eligible transition; waiting in state";
    public IReadOnlyList<FixtureSceneState> FixtureValues => _states[CurrentStateId].Scene.Fixtures.Select(fixture => new FixtureSceneState
    {
        Id = fixture.Id, ProfileId = fixture.ProfileId, StartAddress = fixture.StartAddress, Values = (int[])_values[fixture.Id].Clone()
    }).ToArray();

    public void Reset()
    {
        _visits.Clear(); _transition = null; Enter(_show.StartStateId!.Value);
    }

    public void SelectState(Guid stateId)
    {
        if (!_states.ContainsKey(stateId)) throw new ArgumentException("The selected state is not part of this show.", nameof(stateId));
        _transition = null;
        Enter(stateId);
    }

    public bool TriggerManual()
    {
        if (_transition is not null || Eligible() is not { Trigger: ShowTrigger.Manual } edge) return false;
        Begin(edge);
        Advance(0);
        return true;
    }

    public void Advance(double seconds)
    {
        if (!double.IsFinite(seconds) || seconds < 0) throw new ArgumentOutOfRangeException(nameof(seconds));
        var remaining = seconds;
        var completed = 0;
        while (true)
        {
            if (_transition is null)
            {
                var edge = Eligible();
                if (edge is null || edge.Trigger == ShowTrigger.Manual) { _elapsed += remaining; return; }
                var wait = Math.Max(0, edge.HoldSeconds - _elapsed);
                if (remaining < wait) { _elapsed += remaining; return; }
                remaining -= wait; Begin(edge);
            }
            var active = _transition!;
            var durationLeft = Math.Max(0, active.DurationSeconds - _elapsed);
            if (remaining < durationLeft)
            {
                _elapsed += remaining;
                RenderTransition(active, _elapsed / active.DurationSeconds);
                return;
            }
            remaining -= durationLeft;
            RenderTransition(active, 1);
            _transition = null;
            Enter(active.DestinationStateId);
            if (++completed > MaximumTransitionsPerAdvance)
                throw new InvalidOperationException("Simulation stopped: too many transitions in one update. Use longer timings or simplify the loop.");
        }
    }

    private ShowTransition? Eligible() => _show.Transitions.SingleOrDefault(edge => edge.SourceStateId == CurrentStateId &&
        (!edge.MinimumVisit.HasValue || CurrentVisit >= edge.MinimumVisit.Value) && (!edge.MaximumVisit.HasValue || CurrentVisit <= edge.MaximumVisit.Value));
    private void Enter(Guid stateId)
    {
        CurrentStateId = stateId; _elapsed = 0;
        _visits.TryGetValue(stateId, out var count);
        _visits[stateId] = checked(count + 1);
        _values = _states[stateId].Scene.Fixtures.ToDictionary(fixture => fixture.Id, fixture => (int[])fixture.Values.Clone());
    }
    private void Begin(ShowTransition edge)
    {
        _transition = edge; _elapsed = 0;
        RenderTransition(edge, 0);
    }
    private void RenderTransition(ShowTransition edge, double progress)
    {
        foreach (var channel in edge.Channels)
            _values[channel.FixtureId][channel.Offset] = channel.Interpolation == ShowInterpolation.Linear
                ? (int)Math.Round(channel.From + (channel.To - channel.From) * progress, MidpointRounding.AwayFromZero)
                : progress >= 1 ? channel.To : channel.From;
    }
    private void RejectInstantCycles()
    {
        if (ShowGraphAnalysis.InstantCycleTransitions(_show).Count != 0)
            throw new InvalidDataException("The show contains a zero-time automatic cycle. Add a hold or transition duration before simulating.");
    }
}
