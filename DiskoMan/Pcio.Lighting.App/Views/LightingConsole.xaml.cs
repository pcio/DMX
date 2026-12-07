using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Pcio.Lighting.App.Controls;
using Pcio.Lighting.App.ViewModels;

namespace Pcio.Lighting.App.Views;

public partial class LightingConsoleWindow : Window
{
    private readonly DispatcherTimer _outputTimer;
    private bool _closing;
    private bool _shutdownComplete;

    public LightingConsoleWindow() : this(new LightingConsoleViewModel()) { }

    public LightingConsoleWindow(LightingConsoleViewModel viewModel, bool ownsOutput = true, bool showUsb = false)
    {
        InitializeComponent();
        ViewModel = viewModel;
        DataContext = ViewModel;
        if (showUsb) ConsoleTabs.SelectedIndex = 4;

        _outputTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        _outputTimer.Tick += (_, _) => ViewModel.Output.RefreshStatus();
        _outputTimer.Start();
        Loaded += async (_, _) => await ViewModel.Output.InitializeAsync();
        Closing += async (_, e) =>
        {
            if (!ownsOutput) { _outputTimer.Stop(); return; }
            if (_shutdownComplete) return;
            e.Cancel = true;
            if (_closing) return;
            _closing = true;
            IsEnabled = false;
            _outputTimer.Stop();
            var error = await ViewModel.Output.ShutdownAsync();
            if (error is not null)
            {
                MessageBox.Show(this, $"Output shutdown failed. Blackout delivery is not guaranteed.\n\n{error}",
                    "DMX shutdown", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            _shutdownComplete = true;
            _ = Dispatcher.BeginInvoke(new Action(Close));
        };
    }

    private LightingConsoleViewModel ViewModel { get; }

    private void Slider_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is Slider slider) SliderWheelInput.Handle(slider, e);
    }

    private void FixtureControlsScroll_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is ScrollViewer scroll) ControlWheelScrolling.Handle(scroll, e, Keyboard.Modifiers, preserveMovementFine: true);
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

    private void OpenShowEditor_Click(object sender, RoutedEventArgs e) => new ShowEditorWindow(ViewModel) { Owner = this }.ShowDialog();

    private void ChannelFunction_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: Pcio.Lighting.Core.Domain.FixtureChannelState channel })
            new ChannelFunctionWindow(channel) { Owner = this }.ShowDialog();
    }

    private void ChannelSlider_RightClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (sender is Slider { DataContext: Pcio.Lighting.Core.Domain.FixtureChannelState channel })
            new ChannelFunctionWindow(channel) { Owner = this }.ShowDialog();
    }

    private void ClearChannel_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: Pcio.Lighting.Core.Domain.FixtureChannelState channel }) return;
        if (channel.Definition.Minimum > 0)
        {
            MessageBox.Show(this, "This profile does not allow zero for this channel.", "Clear channel", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        channel.Value = 0;
    }

    private void ResetFixture_Click(object sender, RoutedEventArgs e)
    {
        if (!ViewModel.ResetSelectedFixture())
            MessageBox.Show(this, ViewModel.StatusMessage, "Reset fixture", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private async void RefreshDevices_Click(object sender, RoutedEventArgs e) => await ViewModel.Output.RefreshDevicesAsync();

    private async void ConnectUsb_Click(object sender, RoutedEventArgs e) => await ViewModel.Output.ConnectAsync();

    private async void DisconnectUsb_Click(object sender, RoutedEventArgs e) => await ViewModel.Output.DisconnectAsync();

    private void ImportProfile_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Fixture profiles (*.json)|*.json" };
        if (dialog.ShowDialog(this) != true) return;

        var succeeded = ViewModel.ImportProfile(dialog.FileName);
        MessageBox.Show(this, ViewModel.StatusMessage, "Import fixture profile", MessageBoxButton.OK,
            succeeded ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }

    private void ExportProfile_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "Fixture profiles (*.json)|*.json", DefaultExt = ".json", FileName = ViewModel.SelectedProfile?.Id ?? "fixture-profile" };
        if (dialog.ShowDialog(this) != true) return;

        var succeeded = ViewModel.ExportSelectedProfile(dialog.FileName);
        MessageBox.Show(this, ViewModel.StatusMessage, "Export fixture profile", MessageBoxButton.OK,
            succeeded ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }
}
