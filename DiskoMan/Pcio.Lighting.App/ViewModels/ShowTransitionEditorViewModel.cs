using System.Collections.ObjectModel;
using System.IO;
using Pcio.Lighting.Core.Domain;
using Pcio.Lighting.Engine.Services;

namespace Pcio.Lighting.App.ViewModels;

public sealed class ShowTransitionEditorViewModel
{
    private readonly LightingShow _show;
    private readonly IReadOnlyDictionary<string, FixtureProfile> _profiles;
    private readonly Guid? _editingId;
    public ShowTransitionEditorViewModel(LightingShow show, ShowTransition? existing, IEnumerable<FixtureProfile> profiles)
    {
        _show = show;
        _profiles = profiles.ToDictionary(profile => profile.Id);
        _editingId = existing?.Id;
        Draft = existing is null ? new ShowTransition { DurationSeconds = show.DefaultTransitionSeconds } : Copy(existing);
        foreach (var channel in Draft.Channels) Channels.Add(channel);
    }

    public ShowTransition Draft { get; }
    public ObservableCollection<ShowChannelChange> Channels { get; } = [];
    public IReadOnlyList<ShowState> States => _show.States;
    public string Describe(ShowChannelChange channel)
    {
        var name = _profiles.TryGetValue(channel.ProfileId, out var profile) && channel.Offset >= 0 && channel.Offset < profile.ChannelCount
            ? profile.Channels[channel.Offset].Name : $"offset {channel.Offset}";
        return $"{channel.FixtureId} · {name}  ({channel.From} → {channel.To}, {channel.Interpolation})";
    }

    public IReadOnlyList<ShowChannelChange> AvailableChannels()
    {
        var source = State(Draft.SourceStateId);
        var destination = State(Draft.DestinationStateId);
        ShowTransitionBuilder.Create(source, destination, Draft.DurationSeconds, _profiles.Values);
        var existing = Channels.Select(channel => (channel.FixtureId, channel.Offset)).ToHashSet();
        var results = new List<ShowChannelChange>();
        foreach (var from in source.Scene.Fixtures)
        {
            var to = destination.Scene.Fixtures.Single(item => item.Id == from.Id);
            var profile = _profiles[from.ProfileId];
            for (var offset = 0; offset < from.Values.Length; offset++)
                if (!existing.Contains((from.Id, offset))) results.Add(new ShowChannelChange
                {
                    FixtureId = from.Id, ProfileId = from.ProfileId, Offset = offset,
                    From = from.Values[offset], To = to.Values[offset], Interpolation = ShowTransitionBuilder.DefaultInterpolation(profile, offset)
                });
        }
        return results;
    }

    public void PopulateDifferences()
    {
        var generated = ShowTransitionBuilder.Create(State(Draft.SourceStateId), State(Draft.DestinationStateId), Draft.DurationSeconds, _profiles.Values);
        Channels.Clear();
        foreach (var channel in generated.Channels) Channels.Add(channel);
    }

    public ShowTransition ValidateAndBuild()
    {
        Draft.Channels = Channels.ToList();
        var source = State(Draft.SourceStateId);
        var destination = State(Draft.DestinationStateId);
        ShowTransitionBuilder.Create(source, destination, Draft.DurationSeconds, _profiles.Values);
        ShowTransitionBuilder.ValidateChannels(Draft, source, destination, _profiles);
        var candidate = new LightingShow
        {
            Id = _show.Id, Name = _show.Name, DefaultTransitionSeconds = _show.DefaultTransitionSeconds,
            StartStateId = _show.StartStateId, States = _show.States,
            Transitions = _show.Transitions.Where(edge => edge.Id != _editingId).Append(Draft).ToList()
        };
        LightingShowValidation.Validate(candidate);
        return Copy(Draft);
    }

    public bool HasStaleEndpoints()
    {
        var source = State(Draft.SourceStateId); var destination = State(Draft.DestinationStateId);
        var differences = ShowTransitionBuilder.Create(source, destination, Draft.DurationSeconds, _profiles.Values).Channels;
        return differences.Any(change => !Channels.Any(channel => channel.FixtureId == change.FixtureId && channel.Offset == change.Offset)) || Channels.Any(channel =>
        {
            var from = source.Scene.Fixtures.FirstOrDefault(fixture => fixture.Id == channel.FixtureId);
            var to = destination.Scene.Fixtures.FirstOrDefault(fixture => fixture.Id == channel.FixtureId);
            return from is null || to is null || channel.Offset < 0 || channel.Offset >= from.Values.Length || channel.Offset >= to.Values.Length ||
                from.Values[channel.Offset] != channel.From || to.Values[channel.Offset] != channel.To;
        });
    }

    private ShowState State(Guid id) => _show.States.SingleOrDefault(state => state.Id == id) ?? throw new InvalidDataException("Select an existing source and destination state.");
    public static ShowTransition Copy(ShowTransition source) => new()
    {
        Id = source.Id, SourceStateId = source.SourceStateId, DestinationStateId = source.DestinationStateId,
        Title = source.Title, DurationSeconds = source.DurationSeconds, Trigger = source.Trigger, HoldSeconds = source.HoldSeconds,
        MinimumVisit = source.MinimumVisit, MaximumVisit = source.MaximumVisit,
        Channels = source.Channels.Select(channel => new ShowChannelChange
        {
            FixtureId = channel.FixtureId, ProfileId = channel.ProfileId, Offset = channel.Offset,
            From = channel.From, To = channel.To, Interpolation = channel.Interpolation
        }).ToList()
    };
}
