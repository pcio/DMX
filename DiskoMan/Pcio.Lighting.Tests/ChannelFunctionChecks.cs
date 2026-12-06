using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Pcio.Lighting.App.Controls;
using Pcio.Lighting.App.ViewModels;
using Pcio.Lighting.App.Views;
using Pcio.Lighting.Core.Domain;

internal static class ChannelFunctionChecks
{
    public static void Run(LightingConsoleWindow owner, LightingConsoleViewModel console, Action pump)
    {
        console.SelectedFixture = console.Engine.Fixtures[0];
        console.MasterDimmer = 0;
        pump();
        var channel = console.SelectedFixture.Channels[4];
        channel.Value = 20;
        var staged = new ChannelFunctionViewModel(channel);
        Check(staged.SelectedFunction?.Minimum == 8 && staged.Value == 20, "current function and value selected");
        staged.SelectedFunction = staged.Functions.Single(range => range.Minimum == 100);
        Check(staged.Value == 100 && channel.Value == 100, "row selection immediately applies first value");
        staged.Value = 250;
        Check(staged.Value == 250 && staged.Minimum == 0 && staged.Maximum == 255 && staged.SelectedFunction?.Minimum == 246, "value crosses ranges and selects matching function");
        Check(channel.Value == 250 && console.MasterDimmer == 0, "live edit preserves blackout");
        channel.Value = 20;
        var applyDialog = new ChannelFunctionWindow(channel) { Owner = owner };
        owner.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
        {
            var table = (ListBox)applyDialog.FindName("FunctionTable");
            table.SelectedItem = channel.Definition.Ranges.Single(range => range.Minimum == 150);
            pump();
            var knob = (RotaryValueControl)applyDialog.FindName("ValueWheel");
            Check(knob.Minimum == 0 && knob.Maximum == 255 && knob.Value == 150 && channel.Value == 150, "modal row applies within full channel bounds");
            Check(knob.ToolTip is null && !ToolTipService.GetIsEnabled(applyDialog), "popup tooltips removed");
            knob.SetCurrentValue(RotaryValueControl.ValueProperty, 199);
            pump();
            var wheel = new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, 120) { RoutedEvent = Mouse.MouseWheelEvent };
            knob.RaiseEvent(wheel);
            pump();
            Check(wheel.Handled && knob.Value == 200 && channel.Value == 200 && ((DmxValueRange)table.SelectedItem).Minimum == 200 && BindingOperations.IsDataBound(knob, RotaryValueControl.ValueProperty), "rotary wheel crosses row and applies immediately");
            knob.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(applyDialog)!, 0, Key.End) { RoutedEvent = Keyboard.KeyDownEvent });
            pump();
            Check(knob.Value == 255 && channel.Value == 255, "rotary End uses channel maximum immediately");
            Check(applyDialog.FindName("ApplyButton") is null, "Apply button removed");
            ((Button)applyDialog.FindName("CancelButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }));
        Check(applyDialog.ShowDialog() != true && channel.Value == 255, "Cancel closes without reverting live changes");
        var cancelDialog = new ChannelFunctionWindow(channel) { Owner = owner };
        owner.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
        {
            ((ChannelFunctionViewModel)cancelDialog.DataContext).SelectedFunction = channel.Definition.Ranges[0];
            Check(channel.Value == 0, "row click applies before dismissal");
            var outside = (Border)cancelDialog.FindName("OutsideArea");
            var click = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent };
            outside.RaiseEvent(click);
            Check(click.Handled, "outside click consumed by modal backdrop");
        }));
        Check(cancelDialog.ShowDialog() != true && channel.Value == 0, "outside click closes without reverting live value");
        var rgb = console.SelectedFixture.Channels[0];
        var continuous = new ChannelFunctionViewModel(rgb);
        Check(!continuous.HasFunctions && continuous.Minimum == 0 && continuous.Maximum == 255, "continuous channel shows full rotary bounds");
        var rgbDialog = new ChannelFunctionWindow(rgb) { Owner = owner };
        owner.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
        {
            Check(!((ListBox)rgbDialog.FindName("FunctionTable")).IsVisible, "continuous dialog has no function table");
            var knob = (RotaryValueControl)rgbDialog.FindName("ValueWheel");
            knob.SetCurrentValue(RotaryValueControl.ValueProperty, 42);
            pump();
            Check(rgb.Value == 42 && console.Controls.Colour.R == 42, "continuous edit synchronizes colour immediately");
            rgbDialog.Close();
        }));
        Check(rgbDialog.ShowDialog() != true && rgb.Value == 42 && console.Controls.Colour.R == 42, "continuous close preserves live colour");
        Check(console.Engine.SnapshotUniverse()[3] == 0 && console.MasterDimmer == 0, "dialog edits cannot release blackout");
        var edits = Find<Button>(owner).Where(button => Equals(button.Content, "EDIT") && button.IsVisible).ToArray();
        Check(edits.Length == 7, "seven-channel PAR exposes all seven editors");
        owner.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
        {
            var opened = Application.Current.Windows.OfType<ChannelFunctionWindow>().Single();
            Check(opened.Owner == owner, "edit button opens owner-bound dialog");
            opened.Close();
        }));
        edits[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        console.SelectedFixture = console.Engine.Fixtures[2];
        pump();
        Check(!Find<Button>(owner).Any(button => Equals(button.Content, "EDIT") && button.IsVisible), "trial does not expose unrequested fixture editors");
        console.SelectedFixture = console.Engine.Fixtures[0];
        channel.Value = 0;
        pump();
        Console.WriteLine("PASS: PAR live modal function tables, cross-range rotary input, Cancel/outside dismissal, removed tooltips, colour synchronization and blackout preservation.");
    }

    private static IEnumerable<T> Find<T>(DependencyObject root) where T : DependencyObject
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            if (child is T match) yield return match;
            foreach (var descendant in Find<T>(child)) yield return descendant;
        }
    }

    private static void Check(bool valid, string message)
    {
        if (!valid) throw new InvalidOperationException(message);
    }
}
