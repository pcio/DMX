using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Pcio.Lighting.App.Controls;
using Pcio.Lighting.App.ViewModels;
using Pcio.Lighting.Core.Domain;
using Pcio.Lighting.Engine.Services;
using Pcio.Lighting.Infrastructure.Persistence;

namespace Pcio.Lighting.App.Views;

public sealed class ShowPlayerWindow : Window
{
    private readonly ShowRepository _repository;
    private readonly FixtureProfileRepository _profiles;
    private readonly ComboBox _shows = new() { DisplayMemberPath = "Name", MinWidth = 180, MaxWidth = 240 };
    private readonly Grid _canvasHost = new();
    private ShowEditorViewModel? _displayEditor;
    private ShowCanvas? _canvas;
    private readonly TextBlock _message = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.LightGray, Margin = new Thickness(0, 12, 0, 0) };
    private readonly TextBlock _outputStatus = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.LightGray, Margin = new Thickness(0, 10, 0, 0) };
    private readonly Button _play = Button("PLAY / RESUME", null);
    private readonly Button _pause = Button("PAUSE", null);
    private readonly Button _stop = Button("STOP / BLACKOUT", null);
    private readonly Button _manualTrigger = Button("MANUAL TRIGGER", null);
    private readonly Button _edit = Button("EDIT / CREATE SHOW", null);
    private readonly Button _preview = Button("PREVIEW SELECTED SHOW", null);
    private readonly Button _refresh = Button("REFRESH SHOWS", null);
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly Stopwatch _clock = new();
    private LightingConsoleViewModel? _console;
    private ShowPlayback? _playback;
    private bool _closing;
    private bool _shutdownComplete;

    public ShowPlayerWindow() : this(new ShowRepository(), new FixtureProfileRepository()) { }
    public ShowPlayerWindow(ShowRepository repository, FixtureProfileRepository profiles, LightingConsoleViewModel? console = null)
    {
        _repository = repository; _profiles = profiles; _console = console;
        Title = "PCIO Lighting - Lighting workspace"; Width = 1200; Height = 800; MinWidth = 800; MinHeight = 550;
        Icon = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Pcio.Lighting.App;component/Resources/LightingConsole.ico"));
        Background = new SolidColorBrush(Color.FromRgb(13, 17, 25)); Foreground = Brushes.White;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var root = new DockPanel { Margin = new Thickness(24) }; Content = root;
        var header = new StackPanel(); DockPanel.SetDock(header, Dock.Top); root.Children.Add(header);
        header.Children.Add(new TextBlock { Text = "PCIO LIGHTING · SHOW WORKSPACE", FontSize = 23, FontWeight = FontWeights.Bold });
        header.Children.Add(new TextBlock { Text = "PLAY sends the show at full output; Preview is offline. Pause, then click a scene to make it current. Stop applies blackout. Manual control stops a running show.", Foreground = Brushes.Goldenrod, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 10) });
        var controls = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) }; DockPanel.SetDock(controls, Dock.Bottom); root.Children.Add(controls);
        _play.Click += (_, _) => Play(); _pause.Click += (_, _) => Pause(); _stop.Click += (_, _) => Stop();
        _manualTrigger.Click += (_, _) => Manual(); _edit.Click += (_, _) => EditSelectedShow();
        _preview.Click += (_, _) => Preview(); _refresh.Click += (_, _) => RefreshShows();
        controls.Children.Add(_play); controls.Children.Add(_pause); controls.Children.Add(_stop); controls.Children.Add(_manualTrigger);
        controls.Children.Add(_edit); controls.Children.Add(_preview); controls.Children.Add(_refresh);
        controls.Children.Add(Button("MANUAL CONTROL", (_, _) => OpenConsole()));
        var workspace = new Grid();
        workspace.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        workspace.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        root.Children.Add(workspace);
        var details = new StackPanel { Width = 250, Margin = new Thickness(0, 0, 12, 0) };
        details.Children.Add(new TextBlock { Text = "SELECT SHOW", FontWeight = FontWeights.Bold, Margin = new Thickness(0, 8, 0, 8) });
        details.Children.Add(_shows); _shows.SelectionChanged += (_, _) => { ShowSelectedOnCanvas(); UpdateControls(); };
        details.Children.Add(_message); details.Children.Add(_outputStatus);
        var detailsPane = new Expander { Header = "SHOWS / STATUS", ExpandDirection = ExpandDirection.Right, IsExpanded = true, Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = details } };
        Grid.SetColumn(detailsPane, 0); workspace.Children.Add(detailsPane);
        Grid.SetColumn(_canvasHost, 1); workspace.Children.Add(_canvasHost);
        _outputStatus.Text = "Initializing output in blackout...";
        UpdateControls();
        _timer.Tick += (_, _) => Tick();
        Loaded += async (_, _) => await InitializeOutputAsync();
        Closing += async (_, e) =>
        {
            if (_shutdownComplete || _console is null) return;
            e.Cancel = true;
            if (_closing) return;
            _closing = true; IsEnabled = false; _timer.Stop(); _clock.Stop();
            _playback?.Stop();
            var error = await _console.Output.ShutdownAsync();
            if (error is not null) MessageBox.Show(this, $"Output shutdown failed. Blackout delivery is not guaranteed.\n\n{error}", "DMX shutdown", MessageBoxButton.OK, MessageBoxImage.Warning);
            _shutdownComplete = true;
            _ = Dispatcher.BeginInvoke(new Action(Close));
        };
    }
    private static Button Button(string label, RoutedEventHandler? action)
    {
        var button = new Button { Content = label, Margin = new Thickness(0, 0, 8, 8) };
        if (action is not null) button.Click += action;
        return button;
    }
    private void RefreshShows()
    {
        if (_playback is not null) { _message.Text = "Stop playback before refreshing the show list."; return; }
        try
        {
            var selected = (_shows.SelectedItem as LightingShow)?.Id;
            var shows = _repository.LoadAll();
            _shows.ItemsSource = shows;
            _shows.SelectedItem = shows.FirstOrDefault(show => show.Id == selected);
            ShowSelectedOnCanvas();
            _message.Text = shows.Count == 0 ? "No saved shows. Open Manual control / Show editor to create one." : "Select a show, then edit, preview offline, or run it live.";
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
        {
            _shows.ItemsSource = null;
            _canvasHost.Children.Clear(); _canvas = null; _displayEditor = null;
            _message.Text = $"Could not load shows: {exception.Message}";
        }
    }
    private void Preview()
    {
        if (_playback is not null) { _message.Text = "Stop playback before opening offline preview."; return; }
        if (_shows.SelectedItem is not LightingShow selected) { _message.Text = "Select a saved show first."; return; }
        try
        {
            var editor = new ShowEditorWindow(_console!, _repository) { Owner = this };
            editor.OpenPreview(selected.Id);
            editor.ShowDialog();
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or ArgumentException or InvalidOperationException)
        { MessageBox.Show(this, exception.Message, "Show preview", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }
    private void EditSelectedShow()
    {
        if (_playback is not null) { _message.Text = "Stop live playback before editing a show."; return; }
        try
        {
            var editor = new ShowEditorWindow(_console!, _repository) { Owner = this };
            if (_shows.SelectedItem is LightingShow selected) editor.LoadShow(selected.Id);
            editor.ShowDialog();
            RefreshShows();
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or ArgumentException or InvalidOperationException)
        { MessageBox.Show(this, exception.Message, "Show editor", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private void ShowSelectedOnCanvas()
    {
        if (_shows.SelectedItem is not LightingShow selected || _console is null) { _canvasHost.Children.Clear(); _canvas = null; _displayEditor = null; return; }
        try
        {
            _displayEditor = new ShowEditorViewModel(_repository);
            _displayEditor.Load(selected.Id);
            _canvas = new ShowCanvas(_displayEditor, _console.Engine.Profiles, _console.Engine.Fixtures) { IsReadOnly = true };
            _canvas.SelectionChanged += (_, _) => SelectPausedCanvasState();
            _canvasHost.Children.Clear(); _canvasHost.Children.Add(_canvas);
            _canvas.Loaded += (_, _) => _canvas.Fit();
            UpdateCanvasPlayback();
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            _canvasHost.Children.Clear(); _canvas = null; _displayEditor = null;
            _message.Text = $"Could not display show: {exception.Message}";
        }
    }

    private void UpdateCanvasPlayback()
    {
        if (_canvas is null) return;
        _canvas.CanSelectStates = _playback?.State == OfflinePlayerState.Paused;
        _canvas.ActiveStateId = _playback?.Runner.CurrentStateId;
        _canvas.ActiveTransitionId = _playback?.Runner.ActiveTransitionId;
        _canvas.Refresh();
    }

    private void SelectPausedCanvasState()
    {
        if (_playback?.State != OfflinePlayerState.Paused || _canvas?.SelectedState is not { } state) return;
        try
        {
            _playback.SelectState(state.Id);
            _clock.Stop();
            _message.Text = $"Paused at '{state.Name}'. Resume continues from this scene.";
            _console?.Output.RefreshStatus();
            UpdateOutputStatus();
        }
        catch (Exception exception) when (exception is InvalidDataException or InvalidOperationException or ArgumentException or OverflowException)
        {
            _message.Text = $"Could not select scene: {exception.Message}";
        }
    }

    private async Task InitializeOutputAsync()
    {
        _console ??= new LightingConsoleViewModel(profileRepository: _profiles);
        RefreshShows();
        _console.Engine.Blackout();
        IsEnabled = false;
        await _console.Output.InitializeAsync();
        var wait = Stopwatch.StartNew();
        while (!_closing && _console.Output.IsHardwareConnecting && wait.Elapsed < TimeSpan.FromSeconds(5))
            await Task.Delay(50);
        if (_closing) return;
        _console.Output.RefreshStatus();
        IsEnabled = true;
        UpdateOutputStatus();
        if (!_console.Output.IsHardwareActive)
        {
            _console.Output.ReportStartupTimeout();
            _message.Text = "No active USB output. Check the USB connection in the manual console.";
            OpenConsole(showUsb: true);
        }
        else _timer.Start();
    }

    private void OpenConsole(bool showUsb = false)
    {
        if (_playback is not null) Stop();
        _timer.Stop();
        _console ??= new LightingConsoleViewModel(profileRepository: _profiles);
        new LightingConsoleWindow(_console, ownsOutput: false, showUsb: showUsb) { Owner = this }.ShowDialog();
        RefreshShows();
        _timer.Start();
        UpdateOutputStatus();
    }

    private void Play()
    {
        if (_console is null || !_console.Output.IsHardwareActive)
        {
            _message.Text = "Connect a working USB output in Manual control before starting live playback.";
            return;
        }
        try
        {
            if (_playback is null)
            {
                if (_shows.SelectedItem is not LightingShow selected) { _message.Text = "Select a saved show first."; return; }
                var editor = new ShowEditorViewModel(_repository); editor.Load(selected.Id);
                var candidate = new ShowPlayback(editor.Show!, _console.Engine);
                candidate.Start();
                _playback = candidate;
                _shows.IsEnabled = false;
                _message.Text = candidate.Runner.Warnings.Count == 0 ? $"Playing '{selected.Name}'." : $"Playing '{selected.Name}'.\n{string.Join("\n", candidate.Runner.Warnings)}";
            }
            else if (_playback.State == OfflinePlayerState.Paused) _playback.Resume();
            else return;
            _clock.Restart();
            _console.Output.RefreshStatus();
            UpdateOutputStatus();
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or ArgumentException or InvalidOperationException or OverflowException)
        {
            FailPlayback(exception.Message);
        }
    }

    private void Pause()
    {
        if (_playback?.State != OfflinePlayerState.Playing) return;
        Tick();
        if (_playback?.State != OfflinePlayerState.Playing) return;
        _playback.Pause(); _clock.Stop();
        _message.Text = "Paused. Click a scene on the canvas to make it current, or resume playback.";
        UpdateOutputStatus();
    }

    private void Manual()
    {
        if (_playback?.State != OfflinePlayerState.Playing) return;
        Tick();
        if (_playback?.State != OfflinePlayerState.Playing) return;
        try { _playback.TriggerManual(); _console!.Output.RefreshStatus(); UpdateOutputStatus(); }
        catch (Exception exception) when (exception is InvalidDataException or InvalidOperationException or OverflowException) { FailPlayback(exception.Message); }
    }

    private void Stop()
    {
        _clock.Stop();
        if (_playback is not null) { _playback.Stop(); _playback = null; }
        else _console?.Engine.Blackout();
        _shows.IsEnabled = true;
        _console?.Output.RefreshStatus();
        UpdateOutputStatus();
    }

    private void Tick()
    {
        if (_console is null) return;
        _console.Output.RefreshStatus();
        if (_playback is not null && !_console.Output.IsHardwareActive)
        {
            FailPlayback(_console.Output.OutputError?.Message ?? "USB output is no longer active.");
            return;
        }
        if (_playback?.State == OfflinePlayerState.Playing)
        {
            var elapsed = _clock.Elapsed.TotalSeconds; _clock.Restart();
            try { _playback.Advance(elapsed); _console.Output.RefreshStatus(); }
            catch (Exception exception) when (exception is InvalidDataException or InvalidOperationException or OverflowException) { FailPlayback(exception.Message); return; }
        }
        UpdateOutputStatus();
        UpdateCanvasPlayback();
    }

    private void FailPlayback(string error)
    {
        Stop();
        _message.Text = $"Playback stopped: {error} Blackout delivery cannot be guaranteed if output has failed.";
    }

    private void UpdateOutputStatus()
    {
        if (_console is null) return;
        var showStatus = _playback is null ? "Stopped" : $"{_playback.State} · {_playback.Runner.CurrentStateName} · visit {_playback.Runner.CurrentVisit} · {_playback.Runner.Status}";
        _outputStatus.Text = $"{showStatus}\n{_console.Output.Status} · {_console.Output.Message}";
        UpdateCanvasPlayback();
        UpdateControls();
    }

    private void UpdateControls()
    {
        var selected = _shows.SelectedItem is LightingShow { StartStateId: not null };
        var playing = _playback?.State == OfflinePlayerState.Playing;
        var paused = _playback?.State == OfflinePlayerState.Paused;
        var idle = _playback is null;
        var connected = _console?.Output.IsHardwareActive == true;
        _play.IsEnabled = connected && (paused || idle && selected);
        _pause.IsEnabled = playing;
        _stop.IsEnabled = _console is not null && (!idle || _console.Engine.MasterDimmer != 0);
        _manualTrigger.IsEnabled = playing && _playback!.Runner.AvailableTrigger == ShowTrigger.Manual;
        _edit.IsEnabled = idle;
        _preview.IsEnabled = idle && selected;
        _refresh.IsEnabled = idle;
    }
}
