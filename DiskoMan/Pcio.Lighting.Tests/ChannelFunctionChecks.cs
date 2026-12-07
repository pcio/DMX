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
        var workArea = PointerMonitorPlacement.CursorWorkArea();
        var applyDialog = new ChannelFunctionWindow(channel) { Owner = owner };
        owner.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
        {
            var table = (ListBox)applyDialog.FindName("FunctionTable");
            var topLeft = applyDialog.PointToScreen(new Point(0, 0));
            var bottomRight = applyDialog.PointToScreen(new Point(applyDialog.ActualWidth, applyDialog.ActualHeight));
            Check(Math.Abs(topLeft.X - workArea.Left) < 2 && Math.Abs(topLeft.Y - workArea.Top) < 2 && Math.Abs(bottomRight.X - workArea.Right) < 2 && Math.Abs(bottomRight.Y - workArea.Bottom) < 2, "popup backdrop fills pointer monitor work area");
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
        foreach (var fixture in console.Engine.Fixtures.Skip(2))
        {
            console.SelectedFixture = fixture;
            pump();
            var fixtureEdits = Find<Button>(owner).Where(button => Equals(button.Content, "EDIT") && button.IsVisible).ToArray();
            Check(fixtureEdits.Length == fixture.ChannelCount, "all moving-head and Tetra channels expose editors");
            foreach (var edit in fixtureEdits)
            {
                var editedChannel = (FixtureChannelState)edit.DataContext;
                var oldValue = editedChannel.Value;
                owner.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
                {
                    var opened = Application.Current.Windows.OfType<ChannelFunctionWindow>().Single();
                    var editor = (ChannelFunctionViewModel)opened.DataContext;
                    Check(opened.Owner == owner && editor.Name == editedChannel.Name, "fixture editor opens correct channel");
                    Check(editor.Functions.SequenceEqual(editedChannel.Definition.Ranges), "fixture table uses exact profile ranges");
                    if (editor.HasFunctions)
                    {
                        var table = (ListBox)opened.FindName("FunctionTable");
                        var scroll = Find<ScrollViewer>(table).Single();
                        Check(scroll.ScrollableHeight < 1, $"all rows visible without scrolling for {fixture.Name} / {editor.Name}");
                        Check(table.ItemContainerGenerator.ContainerFromIndex(editor.Functions.Count - 1) is ListBoxItem last && last.IsVisible, "last function row realized and visible");
                    }
                    if (editor.HasFunctions)
                        ((ListBox)opened.FindName("FunctionTable")).SelectedItem = editor.Functions.Last();
                    else
                        ((RotaryValueControl)opened.FindName("ValueWheel")).SetCurrentValue(RotaryValueControl.ValueProperty, editor.Maximum);
                    pump();
                    Check(editedChannel.Value == editor.Value && console.MasterDimmer == 0, "fixture edits apply live without raising master");
                    Check(editor.SelectedFunction == editor.Functions.FirstOrDefault(range => editor.Value >= range.Minimum && editor.Value <= range.Maximum), "fixture selected range matches live value");
                    opened.Close();
                }));
                edit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                editedChannel.Value = oldValue;
            }
        }
        console.SelectedFixture = console.Engine.Fixtures[0];
        pump();
        Check(console.ChannelControls[0].Offset == console.SelectedFixture.Profile.DimmerOffset, "fixture dimmer is first displayed slider");
        Check(console.SelectedFixture.Channels[0].Offset == 0, "display order does not change DMX offsets");
        var clear = Find<Button>(owner).First(button => Equals(button.Content, "CLEAR") && button.IsVisible);
        var clearedChannel = (FixtureChannelState)clear.DataContext;
        clearedChannel.Value = 100;
        clear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(clearedChannel.Value == 0, "Clear button sets exact zero");
        var rawSlider = Find<Slider>(owner).First(slider => ReferenceEquals(slider.DataContext, clearedChannel));
        var fixtureScroll = (ScrollViewer)owner.FindName("FixtureControlsScroll");
        fixtureScroll.ScrollToTop(); pump();
        clearedChannel.Value = 20;
        MouseWheelEventHandler controlWheel = (_, e) => ControlWheelScrolling.Handle(fixtureScroll, e, ModifierKeys.Control, preserveMovementFine: true);
        fixtureScroll.PreviewMouseWheel += controlWheel;
        var scrollDown = new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, -120) { RoutedEvent = Mouse.PreviewMouseWheelEvent };
        rawSlider.RaiseEvent(scrollDown); pump();
        Check(scrollDown.Handled && clearedChannel.Value == 20 && (SystemParameters.WheelScrollLines == 0 || fixtureScroll.VerticalOffset > 0), "Ctrl wheel scrolls live fixture controls without changing the channel");
        var scrollUp = new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, 120) { RoutedEvent = Mouse.PreviewMouseWheelEvent };
        rawSlider.RaiseEvent(scrollUp); pump();
        Check(scrollUp.Handled && fixtureScroll.VerticalOffset == 0 && clearedChannel.Value == 20, "Ctrl wheel scrolls fixture controls back up");
        fixtureScroll.PreviewMouseWheel -= controlWheel;
        var normalWheel = new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, 120) { RoutedEvent = Mouse.PreviewMouseWheelEvent };
        rawSlider.RaiseEvent(normalWheel); pump();
        Check(normalWheel.Handled && clearedChannel.Value == 21, "ordinary wheel still changes raw channel value");
        owner.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
        {
            var opened = Application.Current.Windows.OfType<ChannelFunctionWindow>().Single();
            Check(((ChannelFunctionViewModel)opened.DataContext).Name == clearedChannel.Name, "right click opens matching channel editor");
            opened.Close();
        }));
        var rightClick = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Right) { RoutedEvent = UIElement.PreviewMouseRightButtonUpEvent };
        rawSlider.RaiseEvent(rightClick);
        Check(rightClick.Handled, "right click is consumed");
        console.SelectedProfile = console.ProfileOptions.Single(profile => profile.Mode == "3-channel");
        pump();
        Check(console.HasFixtureReset, "no dimmer exposes reset");
        foreach (var component in console.SelectedFixture.Channels) component.Value = 125;
        var reset = Find<Button>(owner).Single(button => Equals(button.Content, "RESET FIXTURE TO ZERO") && button.IsVisible);
        var otherValues = console.Engine.Fixtures[1].Channels.Select(item => item.Value).ToArray();
        reset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(console.SelectedFixture.Channels.All(item => item.Value == 0) && console.Engine.Fixtures[1].Channels.Select(item => item.Value).SequenceEqual(otherValues), "Reset clears only selected fixture");
        console.SelectedProfile = console.ProfileOptions.Single(profile => profile.Mode == "7-channel");
        channel = console.SelectedFixture.Channels[4];
        channel.Value = 0;
        pump();
        Check(!console.HasFixtureReset && console.ChannelControls[0].Offset == 3, "mode switch restores dimmer-first ordering without reset");
        Console.WriteLine("PASS: PAR/TMH/Tetra live modal channel editors, profile function tables, cross-range rotary input, Cancel/outside dismissal, colour synchronization and master preservation.");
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
