using System.Windows;
using Pcio.Lighting.App.Controls;
using Pcio.Lighting.App.ViewModels;
using Pcio.Lighting.Core.Domain;

namespace Pcio.Lighting.App.Views;

public partial class ChannelFunctionWindow : Window
{
    public ChannelFunctionWindow(FixtureChannelState channel)
    {
        InitializeComponent();
        Title = $"Channel control - {channel.Name}";
        DataContext = new ChannelFunctionViewModel(channel);
        PointerMonitorPlacement.Configure(this, fillWorkArea: true);
        Loaded += (_, _) =>
        {
            UpdateLayout();
            DialogPanel.Width = Math.Min(820, Math.Max(1, ActualWidth - 32));
            if (channel.Definition.Ranges.Count == 0)
            {
                System.Windows.Controls.Grid.SetColumn(RotaryPanel, 0);
                System.Windows.Controls.Grid.SetColumnSpan(RotaryPanel, 2);
            }
            DialogPanel.Height = double.NaN;
            DialogPanel.Measure(new Size(DialogPanel.Width, double.PositiveInfinity));
            DialogPanel.Height = Math.Min(Math.Max(480, DialogPanel.DesiredSize.Height), Math.Max(1, ActualHeight - 32));
        };
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => Close();

    private void OutsideArea_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        e.Handled = true;
        Close();
    }
}
