using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using Pcio.Lighting.App.ViewModels;
using Pcio.Lighting.Engine.Services;

namespace Pcio.Lighting.App.Views;

public partial class LightingConsoleWindow : Window
{
    private readonly DispatcherTimer _outputTimer;
    private readonly DmxFrameService _frameService;
    private readonly ConditionalWeakTable<Slider, WheelAccumulator> _wheelAccumulators = new();

    public LightingConsoleWindow()
    {
        InitializeComponent();
        ViewModel = new LightingConsoleViewModel();
        DataContext = ViewModel;

        _frameService = new DmxFrameService(new SimulatedDmxOutput(), ViewModel.Engine.SnapshotUniverse());
        _outputTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        _outputTimer.Tick += (_, _) =>
        {
            _frameService.PublishFrame(ViewModel.Engine.SnapshotUniverse());
            ViewModel.UpdateFrameStatus(_frameService.FrameCount, _frameService.Error);
        };
        _outputTimer.Start();
        Closed += (_, _) =>
        {
            _outputTimer.Stop();
            _frameService.Dispose();
        };
    }

    private LightingConsoleViewModel ViewModel { get; }

    private void Slider_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is not Slider slider || !slider.IsEnabled || e.Delta == 0)
        {
            return;
        }

        const int wheelDeltaPerStep = 120;
        var accumulator = _wheelAccumulators.GetValue(slider, static _ => new WheelAccumulator());
        accumulator.Delta += e.Delta;
        var steps = accumulator.Delta / wheelDeltaPerStep;
        accumulator.Delta %= wheelDeltaPerStep;
        if (steps != 0)
        {
            slider.SetCurrentValue(RangeBase.ValueProperty, Math.Clamp(slider.Value + steps, slider.Minimum, slider.Maximum));
        }

        e.Handled = true;
    }

    private sealed class WheelAccumulator
    {
        public int Delta { get; set; }
    }

    private void AddressBox_LostFocus(object sender, RoutedEventArgs e) =>
        ViewModel.CommitAddress(ViewModel.AddressText);

    private void Blackout_Click(object sender, RoutedEventArgs e) => ViewModel.Blackout();

    private void CopySummary_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(ViewModel.LightingSummary);
            ViewModel.CopySummarySucceeded();
        }
        catch (ExternalException exception)
        {
            ViewModel.CopySummaryFailed(exception.Message);
        }
    }

    private void SaveScene_Click(object sender, RoutedEventArgs e) => ViewModel.SaveScene();

    private void RecallScene_Click(object sender, RoutedEventArgs e) => ViewModel.RecallScene();

    private async void RefreshDevices_Click(object sender, RoutedEventArgs e) => await ViewModel.RefreshDevicesAsync();
}
