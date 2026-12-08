using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Pcio.Lighting.App.Controls;
using Pcio.Lighting.App.ViewModels;
using Pcio.Lighting.Core.Domain;
using Pcio.Lighting.Engine.Services;
using Pcio.Lighting.Infrastructure.Persistence;

namespace Pcio.Lighting.App.Views;

public sealed class ShowEditorWindow : Window
{
    private readonly ShowEditorViewModel _editor;
    private readonly ShowCanvas _canvas;
    private readonly LightingConsoleViewModel _console;
    private readonly ListBox _shows = new() { DisplayMemberPath = "Name", MinHeight = 120 };
    private readonly ListBox _scenes = new() { DisplayMemberPath = "Name", MinHeight = 120 };
    private readonly TextBox _name = new();
    private readonly TextBox _defaultDuration = new();
    private readonly ListBox _transitions = new() { DisplayMemberPath = "Title", MinHeight = 90, MaxHeight = 160 };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.LightGray };
    private readonly StackPanel _side = new();
    private readonly DispatcherTimer _previewTimer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly Stopwatch _previewClock = new();
    private readonly Button _previewToggle = new() { Content = "PREVIEW SHOW", IsEnabled = false, Margin = new Thickness(0, 0, 8, 0) };
    private readonly Button _previewTrigger = new() { Content = "MANUAL TRIGGER", IsEnabled = false, Margin = new Thickness(0, 0, 8, 0) };
    private readonly Button _previewStop = new() { Content = "STOP PREVIEW", IsEnabled = false, Margin = new Thickness(0, 0, 8, 0) };
    private readonly Button _previewReset = new() { Content = "RESET PREVIEW", IsEnabled = false, Margin = new Thickness(0, 0, 8, 0) };
    private readonly TextBlock _previewStatus = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Goldenrod, VerticalAlignment = VerticalAlignment.Center };
    private OfflineShowPlayer? _previewPlayer;
    private Point _sceneDragStart;
    private bool _updating;

    public ShowEditorWindow(LightingConsoleViewModel console, ShowRepository? repository = null)
    {
        _editor = new ShowEditorViewModel(repository);
        _console = console;
        _canvas = new ShowCanvas(_editor, console.Engine.Profiles, console.Engine.Fixtures);
        _canvas.StateEditRequested += (_, _) => EditSelectedState();
        _canvas.TransitionEditRequested += (_, _) => EditSelectedTransition();
        _canvas.SelectionChanged += (_, _) => { _transitions.SelectedItem = _canvas.SelectedTransition; UpdatePreviewControls(); };
        Title = "Show editor - offline"; Width = 1200; Height = 800; MinWidth = 750; MinHeight = 550;
        Background = new SolidColorBrush(Color.FromRgb(13, 17, 25)); Foreground = Brushes.White;
        PointerMonitorPlacement.Configure(this);
        var root = new DockPanel { Margin = new Thickness(14) };
        var heading = new TextBlock { Text = "SHOW EDITOR · OFFLINE — edits do not affect live output", FontSize = 17, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 12) };
        DockPanel.SetDock(heading, Dock.Top); root.Children.Add(heading);
        var sideScroll = new ScrollViewer { Width = 249, Margin = new Thickness(0, 0, 14, 0), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        DockPanel.SetDock(sideScroll, Dock.Left); root.Children.Add(sideScroll);
        sideScroll.Content = _side;
        _side.Children.Add(Label("SHOW NAME")); _side.Children.Add(_name);
        var actions = new WrapPanel(); _side.Children.Add(actions);
        actions.Children.Add(Button("NEW", NewClick)); actions.Children.Add(Button("SAVE", SaveClick));
        actions.Children.Add(Button("LOAD", LoadClick)); actions.Children.Add(Button("DELETE", DeleteClick));
        _side.Children.Add(Label("SAVED SHOWS")); _shows.ItemsSource = _editor.Library; _side.Children.Add(_shows);
        _side.Children.Add(Label("SCENES · DRAG TO CANVAS")); _scenes.ItemsSource = console.Scenes; _side.Children.Add(_scenes);
        _scenes.PreviewMouseLeftButtonDown += (_, e) => _sceneDragStart = e.GetPosition(_scenes);
        _scenes.MouseMove += SceneDrag;
        _side.Children.Add(Button("ADD SELECTED SCENE", AddClick));
        _side.Children.Add(Button("EDIT STATE", (_, _) => EditSelectedState()));
        _side.Children.Add(Button("DUPLICATE STATE", DuplicateClick));
        _side.Children.Add(Button("DELETE STATE", DeleteStateClick));
        _side.Children.Add(Label("DEFAULT TRANSITION SECONDS")); _side.Children.Add(_defaultDuration);
        _side.Children.Add(Button("SET DEFAULT DURATION", SetDefaultClick));
        _side.Children.Add(Label("TRANSITIONS")); _side.Children.Add(_transitions);
        _transitions.SelectionChanged += (_, _) => { if (_transitions.SelectedItem is ShowTransition edge && !ReferenceEquals(_canvas.SelectedTransition, edge)) _canvas.SelectTransition(edge); };
        _side.Children.Add(Button("NEW TRANSITION", (_, _) => OpenTransition(null, false)));
        _side.Children.Add(Button("EDIT TRANSITION", (_, _) => EditSelectedTransition()));
        _side.Children.Add(Button("REUSE TRANSITION", (_, _) => ReuseTransition()));
        _side.Children.Add(Button("DELETE TRANSITION", (_, _) => DeleteTransition()));
        _side.Children.Add(Button("CHECK READINESS", (_, _) => CheckReadiness()));
        _side.Children.Add(Button("DETAILED SIMULATOR", (_, _) => OpenSimulator()));
        _side.Children.Add(Button("FIT TO VIEW", (_, _) => _canvas.Fit()));
        _side.Children.Add(Button("RESET ZOOM", (_, _) => _canvas.ResetView()));
        _side.Children.Add(_status);
        var content = new DockPanel(); root.Children.Add(content);
        var canvasHeader = new StackPanel(); DockPanel.SetDock(canvasHeader, Dock.Top); content.Children.Add(canvasHeader);
        var instructions = new TextBlock { Text = "Gold START badge: initial state · Wheel: zoom · Drag background: pan · Drag state: move · Drag lower-right corner: resize", Foreground = Brushes.LightGray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
        canvasHeader.Children.Add(instructions);
        var previewControls = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        _previewToggle.Click += (_, _) => TogglePreview(); _previewTrigger.Click += (_, _) => PreviewManualTrigger();
        _previewStop.Click += (_, _) => StopPreview(); _previewReset.Click += (_, _) => ResetPreview();
        previewControls.Children.Add(_previewToggle); previewControls.Children.Add(_previewTrigger); previewControls.Children.Add(_previewStop);
        previewControls.Children.Add(_previewReset);
        previewControls.Children.Add(_previewStatus); canvasHeader.Children.Add(previewControls);
        content.Children.Add(_canvas);
        Content = root;
        Loaded += (_, _) => { if (_editor.Show is not null) _canvas.Fit(); };
        _name.TextChanged += (_, _) => { if (!_updating && _editor.Show is not null) UpdateStatus(); };
        _previewTimer.Tick += (_, _) => PreviewTick();
        Closing += (_, e) => { if (!ConfirmDiscard()) e.Cancel = true; else StopPreview(); };
        TryAction(() => _editor.RefreshLibrary());
        UpdateStatus();
    }

    private static TextBlock Label(string text) => new() { Text = text, FontSize = 10, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 10, 0, 5) };
    private static Button Button(string text, RoutedEventHandler action)
    {
        var button = new Button { Content = text, Margin = new Thickness(0, 4, 4, 0), Padding = new Thickness(8, 5, 8, 5) };
        button.Click += action; return button;
    }
    private bool HasUnsaved => _editor.IsDirty || _editor.Show is not null && _name.Text.Trim() != _editor.Show.Name;
    private void UpdateStatus() => _status.Text = _editor.Show is null ? "Create or load a show. Editing is offline."
        : $"{_editor.Show.States.Count} states · {_editor.Show.Transitions.Count} transitions{(HasUnsaved ? " · unsaved" : "")}\nSave the show to play it from the player workspace.";
    private void RefreshTransitions()
    {
        _transitions.ItemsSource = null;
        _transitions.ItemsSource = _editor.Show?.Transitions;
        _transitions.SelectedItem = _canvas.SelectedTransition;
    }
    private void TryAction(Action action)
    {
        try { action(); UpdateStatus(); RefreshTransitions(); UpdatePreviewControls(); _canvas.Refresh(); }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        { MessageBox.Show(this, exception.Message, "Show editor", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }
    private bool ConfirmDiscard() => !HasUnsaved || MessageBox.Show(this, "Discard unsaved show changes?", "Show editor", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
    private void SetName(string name) { _updating = true; _name.Text = name; _updating = false; }
    private void SetDurationText() => _defaultDuration.Text = _editor.Show?.DefaultTransitionSeconds.ToString("G", System.Globalization.CultureInfo.CurrentCulture) ?? "";
    public void LoadShow(Guid id)
    {
        _editor.Load(id);
        SetName(_editor.Show!.Name); SetDurationText(); _canvas.Select(null); _canvas.Fit();
        UpdateStatus(); RefreshTransitions(); UpdatePreviewControls(); _canvas.Refresh();
    }

    public void OpenPreview(Guid id)
    {
        LoadShow(id);
        StartPreview();
    }

    private void NewClick(object sender, RoutedEventArgs e)
    {
        if (!ConfirmDiscard()) return;
        TryAction(() => { _editor.New(string.IsNullOrWhiteSpace(_name.Text) ? "New show" : _name.Text); SetName(_editor.Show!.Name); SetDurationText(); _canvas.Select(null); _canvas.ResetView(); });
    }
    private void SaveClick(object sender, RoutedEventArgs e) => TryAction(() => { _editor.Save(_name.Text); SetName(_editor.Show!.Name); _editor.RefreshLibrary(); });
    private void LoadClick(object sender, RoutedEventArgs e)
    {
        if (_shows.SelectedItem is not LightingShow selected) { MessageBox.Show(this, "Select a saved show first.", "Show editor"); return; }
        if (!ConfirmDiscard()) return;
        TryAction(() => { _editor.Load(selected.Id); SetName(_editor.Show!.Name); SetDurationText(); _canvas.Select(null); _canvas.Fit(); });
    }
    private void DeleteClick(object sender, RoutedEventArgs e)
    {
        if (_shows.SelectedItem is not LightingShow selected) { MessageBox.Show(this, "Select a saved show first.", "Show editor"); return; }
        if (MessageBox.Show(this, $"Delete show '{selected.Name}'?", "Delete show", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        if (_editor.Show?.Id == selected.Id && !ConfirmDiscard()) return;
        TryAction(() => { _editor.Delete(selected.Id); _editor.RefreshLibrary(); if (_editor.Show is null) { _canvas.Select(null); SetName(""); } });
    }
    private void AddClick(object sender, RoutedEventArgs e)
    {
        if (_scenes.SelectedItem is not LightingScene scene) { MessageBox.Show(this, "Select a scene first.", "Show editor"); return; }
        TryAction(() => { var point = _canvas.WorldPoint(new Point(_canvas.ActualWidth / 2, _canvas.ActualHeight / 2)); _canvas.Select(_editor.AddScene(scene, point.X, point.Y)); });
    }
    private void EditSelectedState()
    {
        var state = _canvas.SelectedState;
        if (state is null) { MessageBox.Show(this, "Select a state first.", "Show editor"); return; }
        TryAction(() =>
        {
            var draft = new ShowStateEditorViewModel(state, _console.Engine.Profiles, _console.Engine.Fixtures);
            var dialog = new ShowStateEditorWindow(draft) { Owner = this };
            if (dialog.ShowDialog() == true) _editor.ApplyStateEdit(state, draft.Draft);
        });
    }
    private void DuplicateClick(object sender, RoutedEventArgs e)
    {
        if (_canvas.SelectedState is null) { MessageBox.Show(this, "Select a state first.", "Show editor"); return; }
        TryAction(() => _canvas.Select(_editor.Duplicate(_canvas.SelectedState)));
    }
    private void DeleteStateClick(object sender, RoutedEventArgs e)
    {
        var state = _canvas.SelectedState;
        if (state is null) { MessageBox.Show(this, "Select a state first.", "Show editor"); return; }
        if (MessageBox.Show(this, $"Delete '{state.Name}' and its connected transitions?", "Delete state", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        TryAction(() => { _editor.DeleteState(state); _canvas.Select(null); });
    }
    private void SetDefaultClick(object sender, RoutedEventArgs e) => TryAction(() =>
    {
        if (!double.TryParse(_defaultDuration.Text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.CurrentCulture, out var seconds))
            throw new ArgumentException("Enter a valid default duration.");
        _editor.SetDefaultDuration(seconds);
        SetDurationText();
    });
    private void OpenTransition(ShowTransition? existing, bool reuse)
    {
        TryAction(() =>
        {
            var show = _editor.Show ?? throw new InvalidOperationException("Create or open a show first.");
            if (show.States.Count == 0) throw new InvalidOperationException("Add at least one state first.");
            var draft = existing is null ? null : ShowTransitionEditorViewModel.Copy(existing);
            if (reuse && draft is not null) { draft.Id = Guid.NewGuid(); draft.Title += " copy"; }
            var editor = new ShowTransitionEditorViewModel(show, draft, _console.Engine.Profiles);
            if (existing is null)
            {
                var source = _canvas.SelectedState ?? show.States[0];
                var destination = show.States.FirstOrDefault(state => state.Id != source.Id) ?? source;
                editor.Draft.SourceStateId = source.Id; editor.Draft.DestinationStateId = destination.Id;
                editor.Draft.Title = $"{source.Name} to {destination.Name}";
                editor.PopulateDifferences();
            }
            var dialog = new ShowTransitionEditorWindow(editor) { Owner = this };
            if (dialog.ShowDialog() == true && dialog.Result is { } result)
            {
                _editor.ApplyTransition(result, reuse ? null : existing?.Id);
                _canvas.SelectTransition(show.Transitions.Single(edge => edge.Id == result.Id));
            }
        });
    }
    private void CheckReadiness()
    {
        TryAction(() =>
        {
            var show = _editor.Show ?? throw new InvalidOperationException("Create or open a show first.");
            var issues = Pcio.Lighting.Engine.Services.ShowReadiness.Analyze(show, _console.Engine.Profiles, _console.Engine.Fixtures);
            var dialog = new ShowReadinessWindow(issues) { Owner = this };
            if (dialog.ShowDialog() != true || dialog.SelectedIssue is not { } issue) return;
            if (issue.TransitionId is Guid edgeId && show.Transitions.FirstOrDefault(edge => edge.Id == edgeId) is { } edge) _canvas.FocusTransition(edge);
            else if (issue.StateId is Guid stateId && show.States.FirstOrDefault(state => state.Id == stateId) is { } state) _canvas.FocusState(state);
        });
    }
    private void OpenSimulator()
    {
        TryAction(() =>
        {
            var show = _editor.Show ?? throw new InvalidOperationException("Create or open a show first.");
            var runner = new ShowRunner(show, _console.Engine.Profiles);
            new ShowSimulatorWindow(_editor, runner, _console.Engine.Profiles, _console.Engine.Fixtures) { Owner = this }.ShowDialog();
        });
    }

    private void TogglePreview()
    {
        if (_previewPlayer is null) { TryAction(StartPreview); return; }
        if (_previewPlayer.State == OfflinePlayerState.Playing)
        {
            PreviewTick();
            if (_previewPlayer?.State != OfflinePlayerState.Playing) return;
            _previewPlayer.Pause(); _previewTimer.Stop(); _previewClock.Stop(); _previewToggle.Content = "RESUME PREVIEW";
        }
        else if (_previewPlayer.State == OfflinePlayerState.Paused)
        {
            _previewPlayer.Resume(); _previewClock.Restart(); _previewTimer.Start(); _previewToggle.Content = "PAUSE PREVIEW";
        }
        RefreshPreview();
    }

    private void StartPreview()
    {
        var show = _editor.Show ?? throw new InvalidOperationException("Create or load a show first.");
        _previewPlayer = new OfflineShowPlayer(new ShowRunner(show, _console.Engine.Profiles));
        _previewPlayer.Start();
        _side.IsEnabled = false; _canvas.IsReadOnly = true; _previewStop.IsEnabled = true;
        _previewClock.Restart(); _previewTimer.Start(); _previewToggle.Content = "PAUSE PREVIEW";
        _previewStatus.Text = "PREVIEW · OFFLINE — NO DMX OUTPUT";
        RefreshPreview();
    }

    private void PreviewTick()
    {
        if (_previewPlayer?.State != OfflinePlayerState.Playing) return;
        var elapsed = _previewClock.Elapsed.TotalSeconds; _previewClock.Restart();
        try { _previewPlayer.Advance(elapsed); RefreshPreview(); }
        catch (Exception exception) when (exception is InvalidOperationException or OverflowException)
        {
            StopPreview();
            MessageBox.Show(this, exception.Message, "Preview stopped", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void PreviewManualTrigger()
    {
        if (_previewPlayer?.State != OfflinePlayerState.Playing) return;
        PreviewTick();
        if (_previewPlayer?.State == OfflinePlayerState.Playing)
        {
            try { _previewPlayer.TriggerManual(); RefreshPreview(); }
            catch (Exception exception) when (exception is InvalidOperationException or OverflowException)
            {
                StopPreview();
                MessageBox.Show(this, exception.Message, "Preview stopped", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }

    private void ResetPreview()
    {
        if (_previewPlayer is null) return;
        _previewPlayer.Stop(); _previewPlayer.Start();
        _previewClock.Restart(); _previewTimer.Start(); _previewToggle.Content = "PAUSE PREVIEW";
        RefreshPreview();
    }

    private void StopPreview()
    {
        _previewTimer.Stop(); _previewClock.Stop();
        _previewPlayer?.Stop(); _previewPlayer = null;
        _side.IsEnabled = true; _canvas.IsReadOnly = false;
        _canvas.ActiveStateId = null; _canvas.ActiveTransitionId = null;
        _previewToggle.Content = "PREVIEW SHOW"; _previewTrigger.IsEnabled = false; _previewStop.IsEnabled = false;
        _previewStatus.Text = ""; UpdatePreviewControls(); _canvas.Refresh();
    }

    private void UpdatePreviewControls()
    {
        _previewToggle.IsEnabled = _editor.Show?.StartStateId is not null;
        _previewReset.IsEnabled = _previewPlayer is not null;
    }

    private void RefreshPreview()
    {
        if (_previewPlayer is null) return;
        var runner = _previewPlayer.Runner;
        _canvas.ActiveStateId = runner.CurrentStateId; _canvas.ActiveTransitionId = runner.ActiveTransitionId;
        _previewTrigger.IsEnabled = _previewPlayer.State == OfflinePlayerState.Playing && runner.AvailableTrigger == ShowTrigger.Manual;
        _previewStatus.Text = $"PREVIEW · OFFLINE — NO DMX OUTPUT · {_previewPlayer.State} · {runner.CurrentStateName} · {runner.Status}";
        UpdatePreviewControls(); _canvas.Refresh();
    }
    private void EditSelectedTransition()
    {
        if (_canvas.SelectedTransition is not { } edge) { MessageBox.Show(this, "Select a transition first.", "Show editor"); return; }
        OpenTransition(edge, false);
    }
    private void ReuseTransition()
    {
        if (_canvas.SelectedTransition is not { } edge) { MessageBox.Show(this, "Select a transition first.", "Show editor"); return; }
        OpenTransition(edge, true);
    }
    private void DeleteTransition()
    {
        if (_canvas.SelectedTransition is not { } edge) { MessageBox.Show(this, "Select a transition first.", "Show editor"); return; }
        if (MessageBox.Show(this, $"Delete transition '{edge.Title}'?", "Delete transition", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        TryAction(() => { _editor.DeleteTransition(edge); _canvas.SelectTransition(null); });
    }
    private void SceneDrag(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _scenes.SelectedItem is not LightingScene scene) return;
        var delta = e.GetPosition(_scenes) - _sceneDragStart;
        if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        if (_editor.Show is null) { MessageBox.Show(this, "Create or load a show first.", "Show editor"); return; }
        DragDrop.DoDragDrop(_scenes, scene, DragDropEffects.Copy);
        UpdateStatus();
    }
}
