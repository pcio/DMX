using System.Windows;
using Pcio.Lighting.App.ViewModels;
using Pcio.Lighting.Core.Domain;

namespace Pcio.Lighting.App.Views;

public partial class ChannelFunctionWindow : Window
{
    public ChannelFunctionWindow(FixtureChannelState channel)
    {
        InitializeComponent();
        DataContext = new ChannelFunctionViewModel(channel);
        var panelHeight = channel.Definition.Ranges.Count == 0 ? 480 : 620;
        Loaded += (_, _) =>
        {
            if (Owner is not null)
            {
                var bounds = Owner.RestoreBounds;
                Left = Owner.WindowState == WindowState.Maximized ? SystemParameters.WorkArea.Left : bounds.Left;
                Top = Owner.WindowState == WindowState.Maximized ? SystemParameters.WorkArea.Top : bounds.Top;
                Width = Owner.ActualWidth;
                Height = Owner.ActualHeight;
            }
            DialogPanel.Width = Math.Min(600, Math.Max(1, Width - 32));
            DialogPanel.Height = Math.Min(panelHeight, Math.Max(1, Height - 32));
        };
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => Close();

    private void OutsideArea_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        e.Handled = true;
        Close();
    }
}
