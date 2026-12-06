using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Pcio.Lighting.App.ViewModels;

namespace Pcio.Lighting.App.Controls;

public partial class FixtureControls : UserControl
{
    public FixtureControls() => InitializeComponent();

    private void ColourPreset_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is FixtureControlsViewModel viewModel && sender is Button { DataContext: Color colour })
            viewModel.Colour = colour;
    }

    private void CentrePosition_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is FixtureControlsViewModel viewModel) viewModel.Position = new Point(0.5, 0.5);
    }
}
