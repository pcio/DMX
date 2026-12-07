using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace Pcio.Lighting.App.Controls;

public static class ControlWheelScrolling
{
    public static void Handle(ScrollViewer scroll, MouseWheelEventArgs e, ModifierKeys modifiers, bool preserveMovementFine = false)
    {
        if ((modifiers & ModifierKeys.Control) == 0 || e.Delta == 0 ||
            (preserveMovementFine && IsMovementSlider(e.OriginalSource as DependencyObject))) return;

        var lines = SystemParameters.WheelScrollLines;
        if (lines == -1)
            scroll.ScrollToVerticalOffset(scroll.VerticalOffset - e.Delta / 120d * scroll.ViewportHeight);
        else if (lines > 0)
            scroll.ScrollToVerticalOffset(scroll.VerticalOffset - e.Delta / 120d * lines * 16);
        e.Handled = true;
    }

    private static bool IsMovementSlider(DependencyObject? element)
    {
        while (element is not null)
        {
            if (element is MovementSlider) return true;
            element = element is Visual or Visual3D ? VisualTreeHelper.GetParent(element) :
                element is FrameworkContentElement content ? content.Parent : null;
        }
        return false;
    }
}
