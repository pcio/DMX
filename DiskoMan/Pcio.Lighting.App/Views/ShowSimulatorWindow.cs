using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Pcio.Lighting.App.Controls;
using Pcio.Lighting.App.ViewModels;
using Pcio.Lighting.Core.Domain;
using Pcio.Lighting.Engine.Services;

namespace Pcio.Lighting.App.Views;

public sealed class ShowSimulatorWindow : Window
{
    private readonly ShowRunner _runner;
    private readonly OfflineShowPlayer _player;
    private readonly IReadOnlyDictionary<string, FixtureProfile> _profiles;
    private readonly IReadOnlyDictionary<string, string> _names;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly Stopwatch _clock = new();
    private readonly ShowCanvas _canvas;
    private readonly StackPanel _fixtures = new();
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.White, Margin = new Thickness(0, 6, 0, 6) };
    private readonly TextBlock _warnings = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Goldenrod, Margin = new Thickness(0, 6, 0, 6) };
    private readonly Button _play = new() { Content = "PLAY" };
    private readonly Button _manual = new() { Content = "MANUAL TRIGGER", Margin = new Thickness(8, 0, 0, 0) };
    private bool IsRunning => _player.State == OfflinePlayerState.Playing;

    public ShowSimulatorWindow(ShowEditorViewModel editor, ShowRunner runner, IEnumerable<FixtureProfile> profiles, IEnumerable<FixtureInstance> fixtures)
    {
        _runner = runner;
        _player = new OfflineShowPlayer(runner);
        _profiles = profiles.ToDictionary(profile => profile.Id);
        _names = fixtures.ToDictionary(fixture => fixture.Id, fixture => fixture.Name);
        Title = "Show simulator - offline"; Width = 1200; Height = 800; MinWidth = 750; MinHeight = 500;
        Background = new SolidColorBrush(Color.FromRgb(13, 17, 25)); Foreground = Brushes.White;
        PointerMonitorPlacement.Configure(this);
        _canvas = new ShowCanvas(editor, profiles, fixtures) { IsReadOnly = true };
        var root = new DockPanel { Margin = new Thickness(16) }; Content = root;
        var header = new StackPanel(); DockPanel.SetDock(header, Dock.Top); root.Children.Add(header);
        header.Children.Add(new TextBlock { Text = "SHOW SIMULATOR · OFFLINE — NO DMX OUTPUT", FontSize = 18, FontWeight = FontWeights.SemiBold });
        header.Children.Add(new TextBlock { Text = "Approximate DMX preview: RGB, dimmer, pan/tilt and named colour wheel where defined. Master, physical beams, effects, shutter and laser behavior are not simulated.", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.LightGray, Margin = new Thickness(0, 5, 0, 5) });
        var actions = new WrapPanel { Margin = new Thickness(0, 4, 0, 4) }; header.Children.Add(actions);
        _play.Click += (_, _) => Toggle(); actions.Children.Add(_play);
        var reset = new Button { Content = "RESET", Margin = new Thickness(8, 0, 0, 0) }; reset.Click += (_, _) => Reset(); actions.Children.Add(reset);
        _manual.Click += (_, _) => Manual(); actions.Children.Add(_manual);
        var fit = new Button { Content = "FIT DIAGRAM", Margin = new Thickness(8, 0, 0, 0) }; fit.Click += (_, _) => _canvas.Fit(); actions.Children.Add(fit);
        var close = new Button { Content = "CLOSE", Margin = new Thickness(8, 0, 0, 0) }; close.Click += (_, _) => Close(); actions.Children.Add(close);
        header.Children.Add(_status);
        header.Children.Add(new ScrollViewer { MaxHeight = 100, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _warnings });
        var grid = new Grid(); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); root.Children.Add(grid);
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Margin = new Thickness(0, 0, 8, 0), Content = _fixtures };
        grid.Children.Add(scroll);
        Grid.SetColumn(_canvas, 1); grid.Children.Add(_canvas);
        _timer.Tick += (_, _) => Tick();
        Loaded += (_, _) => _canvas.Fit();
        Closed += (_, _) => { _timer.Stop(); _clock.Stop(); };
        Refresh();
    }

    private void Toggle()
    {
        if (IsRunning)
        {
            Tick();
            if (IsRunning) _player.Pause();
            _timer.Stop(); _clock.Stop();
        }
        else
        {
            Run(() => { if (_player.State == OfflinePlayerState.Paused) _player.Resume(); else _player.Start(); });
            if (IsRunning) { _clock.Restart(); _timer.Start(); }
        }
        Refresh();
    }
    private void Stop() { _timer.Stop(); _clock.Stop(); _player.Stop(); }
    private void Reset() { Stop(); Refresh(); }
    private void Tick()
    {
        if (!IsRunning) return;
        var seconds = _clock.Elapsed.TotalSeconds; _clock.Restart();
        Run(() => _player.Advance(seconds)); Refresh();
    }
    private void Manual()
    {
        if (!IsRunning) return;
        Tick();
        if (!IsRunning) return;
        Run(() => _player.TriggerManual()); Refresh();
    }
    private void Run(Action action)
    {
        try { action(); }
        catch (Exception exception) when (exception is InvalidOperationException or OverflowException)
        {
            Stop();
            MessageBox.Show(this, exception.Message, "Simulation stopped", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
    private void Refresh()
    {
        _play.Content = IsRunning ? "PAUSE" : "PLAY";
        _manual.IsEnabled = IsRunning && _runner.AvailableTrigger == ShowTrigger.Manual;
        var progress = _runner.ActiveTransitionId.HasValue ? $" · {_runner.TransitionProgress:P0}" : $" · held {_runner.ElapsedSeconds:F1}s";
        _status.Text = $"{(IsRunning ? "Running" : "Paused")} · {_runner.CurrentStateName} · visit {_runner.CurrentVisit} · {_runner.Status}{progress}";
        _warnings.Text = string.Join("\n", _runner.Warnings);
        _canvas.ActiveStateId = _runner.CurrentStateId; _canvas.ActiveTransitionId = _runner.ActiveTransitionId; _canvas.Refresh();
        _fixtures.Children.Clear();
        foreach (var fixture in _runner.FixtureValues)
        {
            var profile = _profiles[fixture.ProfileId];
            var panel = new StackPanel();
            var border = new Border { Background = new SolidColorBrush(Color.FromRgb(26, 33, 45)), CornerRadius = new CornerRadius(8), Padding = new Thickness(12), Margin = new Thickness(0, 0, 0, 8), Child = panel };
            _fixtures.Children.Add(border);
            panel.Children.Add(new TextBlock { Text = $"{(_names.TryGetValue(fixture.Id, out var name) ? name : fixture.Id)} · {profile.DisplayName}", FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            var rgb = profile.RedOffset is int red && profile.GreenOffset is int green && profile.BlueOffset is int blue;
            if (rgb)
            {
                var dimmer = profile.DimmerOffset is int dim ? fixture.Values[dim] / 255d : 1;
                var color = Color.FromRgb((byte)(fixture.Values[profile.RedOffset!.Value] * dimmer), (byte)(fixture.Values[profile.GreenOffset!.Value] * dimmer), (byte)(fixture.Values[profile.BlueOffset!.Value] * dimmer));
                panel.Children.Add(new Border { Background = new SolidColorBrush(color), BorderBrush = Brushes.SlateGray, BorderThickness = new Thickness(1), Height = 35, Margin = new Thickness(0, 6, 0, 6) });
            }
            else panel.Children.Add(new TextBlock { Text = "Beam appearance not simulated", Foreground = Brushes.LightGray, Margin = new Thickness(0, 5, 0, 5) });
            if (profile.DimmerOffset is int dimmerOffset)
                panel.Children.Add(new TextBlock { Text = $"Fixture dimmer: {fixture.Values[dimmerOffset] / 255d:P0}", Foreground = Brushes.LightGray });
            if (profile.ColourWheelOffset is int wheel)
                panel.Children.Add(new TextBlock { Text = $"Colour wheel: {profile.Channels[wheel].Describe(fixture.Values[wheel])}", Foreground = Brushes.LightGray });
            if (profile.PanOffset is int pan && profile.TiltOffset is int tilt)
            {
                var x = AxisPosition(profile, fixture.Values, pan); var y = AxisPosition(profile, fixture.Values, tilt);
                panel.Children.Add(new TextBlock { Text = $"Pan {x:P0} · Tilt {y:P0} (DMX position, not physical aiming)", Foreground = Brushes.LightGray, Margin = new Thickness(0, 5, 0, 3) });
                var position = new Canvas { Width = 180, Height = 90, HorizontalAlignment = HorizontalAlignment.Left, Background = new SolidColorBrush(Color.FromRgb(17, 23, 34)), ClipToBounds = true };
                var marker = new System.Windows.Shapes.Ellipse { Width = 10, Height = 10, Fill = Brushes.MediumAquamarine };
                Canvas.SetLeft(marker, x * 170); Canvas.SetTop(marker, y * 80); position.Children.Add(marker); panel.Children.Add(position);
            }
            panel.Children.Add(new TextBlock { Text = string.Join("  ·  ", profile.Channels.Select((channel, index) => $"{channel.Name}: {fixture.Values[index]}")), TextWrapping = TextWrapping.Wrap, Foreground = Brushes.LightGray });
        }
    }
    private static double AxisPosition(FixtureProfile profile, int[] values, int offset)
    {
        var fine = profile.Channels[offset].FineOffset;
        return fine.HasValue ? (values[offset] * 256 + values[fine.Value]) / 65535d : values[offset] / 255d;
    }
}
