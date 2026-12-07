using System.Collections.ObjectModel;
using Pcio.Lighting.Core.Domain;
using Pcio.Lighting.Infrastructure.Persistence;

namespace Pcio.Lighting.App.ViewModels;

public sealed class ShowEditorViewModel
{
    private readonly ShowRepository _repository;
    public ShowEditorViewModel(ShowRepository? repository = null) => _repository = repository ?? new ShowRepository();
    public LightingShow? Show { get; private set; }
    public bool IsDirty { get; private set; }
    public ObservableCollection<LightingShow> Library { get; } = [];

    public void RefreshLibrary()
    {
        var loaded = _repository.LoadAll();
        Library.Clear();
        foreach (var show in loaded) Library.Add(show);
    }

    public void New(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Enter a show name.", nameof(name));
        Show = new LightingShow { Name = name.Trim() };
        IsDirty = true;
    }

    public void Load(Guid id)
    {
        Show = _repository.Load(id);
        IsDirty = false;
    }

    public void Save(string name)
    {
        var show = RequireShow();
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Enter a show name.", nameof(name));
        var original = show.Name;
        show.Name = name.Trim();
        var saved = false;
        try { _repository.Save(show); saved = true; }
        finally { if (!saved) show.Name = original; }
        IsDirty = false;
    }

    public void Delete(Guid id)
    {
        _repository.Delete(id);
        if (Show?.Id == id) { Show = null; IsDirty = false; }
    }

    public ShowState AddScene(LightingScene scene, double x, double y)
    {
        var show = RequireShow();
        var state = ShowState.CopyScene(scene, x, y);
        show.States.Add(state);
        show.StartStateId ??= state.Id;
        IsDirty = true;
        return state;
    }

    public ShowState Duplicate(ShowState source)
    {
        var show = RequireShow();
        if (!show.States.Contains(source)) throw new ArgumentException("State is not in this show.", nameof(source));
        var copy = ShowState.CopyScene(source.Scene, source.X + 30, source.Y + 30);
        copy.Name = source.Name + " copy";
        copy.Width = source.Width; copy.Height = source.Height;
        show.States.Add(copy);
        IsDirty = true;
        return copy;
    }

    public void ApplyStateEdit(ShowState state, ShowState draft)
    {
        if (!RequireShow().States.Contains(state)) throw new ArgumentException("State is not in this show.", nameof(state));
        ArgumentNullException.ThrowIfNull(draft);
        if (string.IsNullOrWhiteSpace(draft.Name)) throw new ArgumentException("State name is required.", nameof(draft));
        var scene = ShowState.CopyScene(draft.Scene).Scene;
        if (state.Name == draft.Name && state.Scene.Fixtures.Count == scene.Fixtures.Count &&
            state.Scene.Fixtures.Zip(scene.Fixtures).All(pair => pair.First.Id == pair.Second.Id && pair.First.ProfileId == pair.Second.ProfileId &&
                pair.First.StartAddress == pair.Second.StartAddress && pair.First.Values.SequenceEqual(pair.Second.Values))) return;
        state.Name = draft.Name.Trim();
        state.Scene = scene;
        IsDirty = true;
    }

    public void DeleteState(ShowState state)
    {
        var show = RequireShow();
        if (!show.States.Remove(state)) throw new ArgumentException("State is not in this show.", nameof(state));
        show.Transitions.RemoveAll(edge => edge.SourceStateId == state.Id || edge.DestinationStateId == state.Id);
        if (show.StartStateId == state.Id) show.StartStateId = show.States.FirstOrDefault()?.Id;
        IsDirty = true;
    }

    public void SetGeometry(ShowState state, double x, double y, double width, double height)
    {
        if (!RequireShow().States.Contains(state)) throw new ArgumentException("State is not in this show.", nameof(state));
        if (!double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(width) || !double.IsFinite(height) || width < 140 || height < 90)
            throw new ArgumentOutOfRangeException(nameof(width), "Invalid state geometry.");
        if (state.X == x && state.Y == y && state.Width == width && state.Height == height) return;
        state.X = x; state.Y = y; state.Width = width; state.Height = height;
        IsDirty = true;
    }

    public void SetDefaultDuration(double seconds)
    {
        if (!double.IsFinite(seconds) || seconds < 0) throw new ArgumentException("Default duration must be a nonnegative finite number.");
        var show = RequireShow();
        if (show.DefaultTransitionSeconds == seconds) return;
        show.DefaultTransitionSeconds = seconds;
        IsDirty = true;
    }

    public void ApplyTransition(ShowTransition transition, Guid? replacingId = null)
    {
        var show = RequireShow();
        var index = replacingId.HasValue ? show.Transitions.FindIndex(edge => edge.Id == replacingId) : -1;
        if (replacingId.HasValue && index < 0) throw new ArgumentException("Transition is not in this show.");
        var copy = ShowTransitionEditorViewModel.Copy(transition);
        var candidate = new LightingShow { Id = show.Id, Name = show.Name, DefaultTransitionSeconds = show.DefaultTransitionSeconds,
            StartStateId = show.StartStateId, States = show.States,
            Transitions = show.Transitions.Where(edge => edge.Id != replacingId).Append(copy).ToList() };
        LightingShowValidation.Validate(candidate);
        if (index >= 0) show.Transitions[index] = copy; else show.Transitions.Add(copy);
        IsDirty = true;
    }

    public void DeleteTransition(ShowTransition transition)
    {
        if (!RequireShow().Transitions.Remove(transition)) throw new ArgumentException("Transition is not in this show.");
        IsDirty = true;
    }

    private LightingShow RequireShow() => Show ?? throw new InvalidOperationException("Create or open a show first.");
}
