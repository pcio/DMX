using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
using Pcio.Lighting.App.ViewModels;
using Pcio.Lighting.Core.Domain;
using Pcio.Lighting.Engine.Services;
using Pcio.Lighting.Infrastructure.Persistence;

namespace Pcio.Lighting.App.Views;

public sealed class ShowPlayerWindow : Window
{
    private readonly ShowRepository _repository;
    private readonly FixtureProfileRepository _profiles;
    private readonly ListBox _shows = new() { DisplayMemberPath = "Name", MinHeight = 180, MaxHeight = 420 };
    private readonly TextBlock _message = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.LightGray, Margin = new Thickness(0, 12, 0, 0) };
    private readonly TextBlock _outputStatus = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.LightGray, Margin = new Thickness(0, 10, 0, 0) };
    private readonly Slider _master = new() { Minimum = 0, Maximum = 255, Width = 200, IsEnabled = false, HorizontalAlignment = HorizontalAlignment.Left };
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
        Title = "PCIO Lighting - Show player"; Width = 900; Height = 680; MinWidth = 600; MinHeight = 480;
        Icon = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Pcio.Lighting.App;component/Resources/LightingConsole.ico"));
        Background = new SolidColorBrush(Color.FromRgb(13, 17, 25)); Foreground = Brushes.White;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var root = new DockPanel { Margin = new Thickness(24) }; Content = root;
        var header = new StackPanel(); DockPanel.SetDock(header, Dock.Top); root.Children.Add(header);
        header.Children.Add(new TextBlock { Text = "PCIO LIGHTING · SHOW PLAYER", FontSize = 23, FontWeight = FontWeights.Bold });
        header.Children.Add(new TextBlock { Text = "Connect output in Manual control, then select and play a show. Stop applies blackout.", Foreground = Brushes.Goldenrod, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 10) });
        var controls = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) }; DockPanel.SetDock(controls, Dock.Bottom); root.Children.Add(controls);
        controls.Children.Add(Button("PLAY / RESUME", (_, _) => Play()));
        controls.Children.Add(Button("PAUSE", (_, _) => Pause()));
        controls.Children.Add(Button("STOP / BLACKOUT", (_, _) => Stop()));
        controls.Children.Add(Button("MANUAL TRIGGER", (_, _) => Manual()));
        controls.Children.Add(Button("PREVIEW SELECTED SHOW", (_, _) => Preview()));
        controls.Children.Add(Button("REFRESH SHOWS", (_, _) => RefreshShows()));
        controls.Children.Add(Button("MANUAL CONTROL / SHOW EDITOR", (_, _) => OpenConsole()));
        var content = new StackPanel();
        root.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = content });
        content.Children.Add(new TextBlock { Text = "SAVED SHOWS", FontWeight = FontWeights.Bold, Margin = new Thickness(0, 8, 0, 8) });
        content.Children.Add(_shows); content.Children.Add(_message);
        content.Children.Add(new TextBlock { Text = "MASTER DIMMER", FontWeight = FontWeights.Bold, Margin = new Thickness(0, 10, 0, 0) });
        content.Children.Add(_master); content.Children.Add(_outputStatus);
        _outputStatus.Text = "Initializing output in blackout...";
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
    private static Button Button(string label, RoutedEventHandler action)
    {
        var button = new Button { Content = label, Margin = new Thickness(0, 0, 8, 8) }; button.Click += action; return button;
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
            _message.Text = shows.Count == 0 ? "No saved shows. Open Manual control / Show editor to create one." : "Select a saved show to play or preview. Preview does not change the current output.";
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
        {
            _shows.ItemsSource = null;
            _message.Text = $"Could not load shows: {exception.Message}";
        }
    }
    private void Preview()
    {
        if (_playback is not null) { _message.Text = "Stop playback before opening offline preview."; return; }
        if (_shows.SelectedItem is not LightingShow selected) { _message.Text = "Select a saved show first."; return; }
        try
        {
            var editor = new ShowEditorViewModel(_repository); editor.Load(selected.Id);
            var profiles = _profiles.LoadAll();
            var runner = new ShowRunner(editor.Show!, profiles);
            var profileMap = profiles.ToDictionary(profile => profile.Id);
            var fixtures = editor.Show!.States.SelectMany(state => state.Scene.Fixtures).GroupBy(fixture => fixture.Id)
                .Select(group => group.First()).Select(fixture => new FixtureInstance(fixture.Id, fixture.Id, profileMap[fixture.ProfileId], fixture.StartAddress)).ToArray();
            new ShowSimulatorWindow(editor, runner, profiles, fixtures) { Owner = this }.ShowDialog();
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or ArgumentException or InvalidOperationException)
        { MessageBox.Show(this, exception.Message, "Show preview", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }
    private async Task InitializeOutputAsync()
    {
        RefreshShows();
        _console ??= new LightingConsoleViewModel(profileRepository: _profiles);
        _console.Engine.Blackout();
        BindMaster();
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
        BindMaster();
        new LightingConsoleWindow(_console, ownsOutput: false, showUsb: showUsb) { Owner = this }.ShowDialog();
        RefreshShows();
        _timer.Start();
        UpdateOutputStatus();
    }

    private void BindMaster()
    {
        _master.SetBinding(Slider.ValueProperty, new Binding(nameof(LightingConsoleViewModel.MasterDimmer)) { Source = _console, Mode = BindingMode.TwoWay });
        _master.IsEnabled = true;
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
        _playback.Pause(); _clock.Stop(); UpdateOutputStatus();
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
        _outputStatus.Text = $"{showStatus}\n{_console.Output.Status} · {_console.Output.Message}\nMaster: {_console.MasterDimmer}/255";
    }
}
