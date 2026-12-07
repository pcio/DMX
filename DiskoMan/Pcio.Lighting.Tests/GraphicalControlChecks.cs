using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Text.Json;
using System.Text.Json.Nodes;
using Pcio.Lighting.App.Controls;
using Pcio.Lighting.App.ViewModels;
using Pcio.Lighting.App.Views;
using Pcio.Lighting.Core.Domain;
using Pcio.Lighting.Engine.Services;

internal static class GraphicalControlChecks
{
    public static void Run(LightingConsoleWindow window, LightingConsoleViewModel vm, Action pump)
    {
        foreach (var colour in new[] { Colors.Red, Colors.Lime, Colors.Blue, Colors.Cyan, Colors.Magenta, Colors.Yellow, Colors.White, Colors.Black, Color.FromRgb(17, 83, 219) })
        {
            var hsv = ColorManager.ToHsv(colour.R, colour.G, colour.B);
            var rgb = ColorManager.FromHsv(hsv.Hue, hsv.Saturation, hsv.Brightness);
            Check(rgb == (colour.R, colour.G, colour.B), "HSV round trip");
        }
        Check(ColorManager.FromHsv(360, 1, 1) == (255, 0, 0), "hue wraps to red");
        Check(ColorManager.FromHsv(-120, 1, 1) == (0, 0, 255), "negative hue wraps to blue");
        var invalidHsvRejected = false;
        try { ColorManager.FromHsv(double.NaN, 1, 1); }
        catch (ArgumentOutOfRangeException) { invalidHsvRejected = true; }
        Check(invalidHsvRejected, "nonfinite HSV rejected");

        var picker = Find<ColourPicker>(window).Single();
        var pad = Find<PositionPad>(window).Single();
        var wheel = Find<ComboBox>(window).Single(control => control.Name == "WheelSelector");
        var par = vm.Engine.Fixtures[0];
        vm.SelectedFixture = par;
        vm.MasterDimmer = 64;
        par.Channels[3].Value = 200;
        pump();
        Check(picker.IsVisible && !pad.IsVisible && !wheel.IsVisible, "RGB-only controls visible for PAR");
        var notifications = 0;
        EventHandler changed = (_, _) => notifications++;
        vm.Engine.StateChanged += changed;
        picker.SetCurrentValue(ColourPicker.ColourProperty, Color.FromRgb(11, 97, 203));
        pump();
        Check(par.Channels.Take(3).Select(channel => channel.Value).SequenceEqual(new[] { 11, 97, 203 }), "picker maps RGB bytes");
        Check(notifications == 1 && par.Channels[3].Value == 200 && vm.MasterDimmer == 64, "coherent RGB edit preserves dimmer and master");
        Check(vm.Engine.SnapshotUniverse()[3] == (200 * 64 + 127) / 255, "existing master scaling preserved");
        par.Channels[1].Value = 155;
        pump();
        Check(picker.Colour.G == 155 && vm.Controls.ColourLabel.Contains("155"), "raw slider synchronizes picker");
        vm.Blackout();
        picker.SetCurrentValue(ColourPicker.ColourProperty, Colors.White);
        pump();
        Check(vm.MasterDimmer == 0 && vm.Engine.SnapshotUniverse()[3] == 0, "colour edit cannot release blackout");
        var preset = Find<Button>(window).First(button => button.DataContext is Color colour && colour == Colors.Blue);
        preset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        pump();
        Check(vm.Controls.Colour == Colors.Blue, "colour preset button wired");
        CheckPickerRendering(picker);
        Press(picker, window, Key.Up);
        pump();
        Check(BindingOperations.IsDataBound(picker, ColourPicker.ColourProperty), "keyboard picker retains binding");
        vm.SelectedProfile = vm.ProfileOptions.Single(profile => profile.Mode == "3-channel");
        vm.MasterDimmer = 0;
        vm.Controls.Colour = Colors.Lime;
        pump();
        Check(vm.Controls.Dimmer is null && vm.Engine.SnapshotUniverse().Take(3).All(value => value == 0), "three-channel RGB remains blacked out");
        vm.SelectedProfile = vm.ProfileOptions.Single(profile => profile.Mode == "7-channel");

        var head = vm.Engine.Fixtures[2];
        vm.SelectedFixture = head;
        pump();
        Check(!picker.IsVisible && pad.IsVisible && wheel.IsVisible, "moving head shows position and wheel, not RGB");
        Check(!Find<TextBlock>(window).Any(text => text.Text == "FIXTURE DIMMER"), "duplicate graphical dimmer removed");
        var axisSliders = Find<MovementSlider>(window).ToArray();
        Check(axisSliders.Length == 2, "both movement sliders use wheel and fine input");
        var fixtureScroll = (ScrollViewer)window.FindName("FixtureControlsScroll");
        foreach (var axis in axisSliders)
        {
            var handledForScrolling = false;
            MouseWheelEventHandler testControl = (_, e) => { ControlWheelScrolling.Handle(fixtureScroll, e, ModifierKeys.Control, preserveMovementFine: true); handledForScrolling = e.Handled; };
            fixtureScroll.PreviewMouseWheel += testControl;
            var simulated = new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, 120) { RoutedEvent = Mouse.PreviewMouseWheelEvent };
            axis.RaiseEvent(simulated);
            fixtureScroll.PreviewMouseWheel -= testControl;
            Check(!handledForScrolling && simulated.Handled, "Ctrl wheel over pan or tilt remains available to movement slider");
        }
        foreach (var slider in axisSliders)
        {
            Check(Math.Abs(slider.FineStep - 1d / 65535) < 1e-12, "both sliders have sixteen-bit fine resolution");
            slider.SetCurrentValue(Slider.ValueProperty, 0d);
            var scroll = new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, 120) { RoutedEvent = Mouse.PreviewMouseWheelEvent };
            slider.RaiseEvent(scroll);
            pump();
            Check(scroll.Handled && Math.Abs(slider.Value - 257d / 65535) < 1e-12, "actual axis wheel increments coarse byte and consumes scroll");
            Check(BindingOperations.IsDataBound(slider, Slider.ValueProperty), "wheel retains axis binding");
            var fineWheel = new MovementWheel();
            var adjusted = fineWheel.Adjust(slider.Value, 120, true, slider.FineStep);
            slider.SetCurrentValue(Slider.ValueProperty, adjusted);
            pump();
            Check(Math.Abs(slider.Value - 258d / 65535) < 1e-12, "Ctrl wheel calculation increments one fine byte for either axis");
        }
        var accumulator = new MovementWheel();
        Check(accumulator.Adjust(0, 60, false, 1d / 65535) == 0, "partial wheel notch accumulates");
        Check(Math.Abs(accumulator.Adjust(0, 60, false, 1d / 65535) - 1d / 255) < 1e-12, "partial wheel notches combine");
        Check(accumulator.Adjust(1, 120, true, 1d / 65535) == 1 && accumulator.Adjust(0, -120, true, 1d / 65535) == 0, "fine wheel clamps endpoints");
        Check(Math.Abs(MovementInput.Drag(32768d / 65535, 3, pad.FineStep.X) - 32771d / 65535) < 1e-12, "Ctrl pad drag moves one fine byte per pixel");
        Check(MovementInput.Drag(0, -5, pad.FineStep.Y) == 0, "Ctrl tilt drag clamps endpoints");
        notifications = 0;
        pad.SetCurrentValue(PositionPad.PositionProperty, new Point(0x1234 / 65535d, 0xABCD / 65535d));
        pump();
        Check(head.Channels.Take(4).Select(channel => channel.Value).SequenceEqual(new[] { 0x12, 0x34, 0xAB, 0xCD }), "16-bit pad writes coarse/fine bytes exactly");
        Check(vm.Engine.SnapshotUniverse().Skip(14).Take(4).SequenceEqual(new byte[] { 0x12, 0x34, 0xAB, 0xCD }) && notifications == 1, "position publishes one coherent mapped state");
        head.Channels[1].Value = 0x56;
        pump();
        Check(Math.Abs(pad.Position.X - 0x1256 / 65535d) < 1e-10, "raw fine edit synchronizes position marker");
        Press(pad, window, Key.Right);
        pump();
        Check(pad.Position.X > 0x1256 / 65535d && BindingOperations.IsDataBound(pad, PositionPad.PositionProperty), "pad keyboard edit retains binding");
        vm.Controls.Position = new Point(-2, 4);
        pump();
        Check(head.Channels.Take(4).Select(channel => channel.Value).SequenceEqual(new[] { 0, 0, 255, 255 }), "position clamps to exact endpoints");
        Find<Button>(window).Single(button => Equals(button.Content, "CENTRE POSITION")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        pump();
        Check(head.Channels.Take(4).Select(channel => channel.Value).SequenceEqual(new[] { 128, 0, 128, 0 }), "centre button sets midpoint without altering master");
        wheel.SelectedItem = vm.Controls.WheelOptions.Single(range => range.Label == "Red");
        pump();
        Check(head.Channels[4].Value == 10 && vm.MasterDimmer == 0, "wheel selection uses profile range without releasing blackout");
        head.Channels[4].Value = 25;
        pump();
        Check(vm.Controls.SelectedWheelRange?.Label == "Green" && ((DmxValueRange)wheel.SelectedItem).Label == "Green", "raw wheel change synchronizes selection");
        var scene = vm.Engine.CreateScene("graphical look");
        vm.Controls.Position = new Point(1, 1);
        var recallNotifications = 0;
        EventHandler recalled = (_, _) =>
        {
            recallNotifications++;
            Check(vm.Engine.Fixtures.All(fixture => fixture.Channels.Count == fixture.Profile.ChannelCount), "recall never publishes partially rebuilt channels");
            Check(ReferenceEquals(vm.Controls.Dimmer, head.Channels[head.Profile.DimmerOffset!.Value]), "dimmer getter is safe during recall notification");
            _ = vm.Controls.Position;
            _ = vm.Controls.SelectedWheelRange;
        };
        vm.Engine.StateChanged += recalled;
        try
        {
            Check(vm.Engine.TryRecallScene(scene, out _), "graphical scene recall succeeds");
        }
        finally { vm.Engine.StateChanged -= recalled; }
        Check(recallNotifications == 1, "scene recall publishes one complete state");
        pump();
        Check(Math.Abs(pad.Position.X - 32768 / 65535d) < 1e-10 && ReferenceEquals(vm.Controls.Dimmer, head.Channels[head.Profile.DimmerOffset!.Value]), "recall refreshes pad and rebuilt dimmer channel");
        vm.SelectedProfile = vm.ProfileOptions.Single(profile => profile.Mode == "9-channel");
        pump();
        Check(axisSliders.All(slider => Math.Abs(slider.FineStep - 1d / 255) < 1e-12) && Math.Abs(pad.FineStep.X - 1d / 255) < 1e-12, "eight-bit mode uses smallest supported step on pad and both sliders");
        pad.SetCurrentValue(PositionPad.PositionProperty, new Point(0.25, 0.75));
        pump();
        Check(head.Channels[0].Value == 64 && head.Channels[1].Value == 191, "eight-bit movement mapping");
        Check(ReferenceEquals(wheel.ItemsSource, head.Profile.Channels[2].Ranges), "mode change replaces wheel range source");
        vm.SelectedProfile = vm.ProfileOptions.Single(profile => profile.Mode == "11-channel");
        vm.SelectedFixture = vm.Engine.Fixtures[3];
        pump();
        Check(!picker.IsVisible && !pad.IsVisible && !wheel.IsVisible, "no guessed RGB or movement controls for Tetra");
        var original = vm.Engine.SnapshotUniverse();
        vm.Controls.Colour = Colors.Red;
        vm.Controls.Position = new Point(1, 1);
        Check(vm.Engine.SnapshotUniverse().SequenceEqual(original), "unsupported controls cannot change fixture output");
        vm.Engine.StateChanged -= changed;
        vm.SelectedFixture = par;
        pump();

        var json = JsonNode.Parse(FixtureProfileJson.Serialize(head.Profile))!.AsObject();
        foreach (var mutate in new Action<JsonObject>[]
        {
            root => root["tiltOffset"] = null,
            root => root["panOffset"] = 500,
            root => root["tiltOffset"] = 0,
            root => root["panOffset"] = 1,
            root => root["channels"]![4]!["ranges"] = new JsonArray(),
            root => root["colourWheelOffset"] = 0
        })
        {
            var copy = json.DeepClone().AsObject();
            mutate(copy);
            var rejected = false;
            try { FixtureProfileJson.Deserialize(copy.ToJsonString()); }
            catch (JsonException) { rejected = true; }
            Check(rejected, "invalid graphical capability rejected");
        }
        json.Remove("panOffset"); json.Remove("tiltOffset"); json.Remove("colourWheelOffset");
        var legacy = FixtureProfileJson.Deserialize(json.ToJsonString());
        Check(legacy.PanOffset is null && legacy.ColourWheelOffset is null, "older JSON remains loadable without guessed capabilities");
        var customEngine = new DmxOutputCoordinator();
        var controls = new FixtureControlsViewModel(customEngine);
        var customJson = JsonNode.Parse(FixtureProfileJson.Serialize(par.Profile))!.AsObject();
        customJson["channels"]![0]!["minimum"] = 10;
        customJson["channels"]![0]!["defaultValue"] = 10;
        customJson["channels"]![0]!["maximum"] = 100;
        var bounded = FixtureProfileJson.Deserialize(customJson.ToJsonString());
        Check(customEngine.TrySetProfile(customEngine.Fixtures[0], bounded, out _), "bounded colour mode accepted");
        controls.Refresh(customEngine.Fixtures[0]);
        controls.Colour = Colors.White;
        controls.Refresh(customEngine.Fixtures[0]);
        Check(controls.Colour.R == 100, "graphical RGB respects profile maximum");
        controls.Colour = Colors.Black;
        controls.Refresh(customEngine.Fixtures[0]);
        Check(controls.Colour.R == 10, "graphical RGB respects profile minimum");
        Console.WriteLine("PASS: graphical RGB, presets, colour wheel, eight/sixteen-bit movement, keyboard bindings, scene/raw synchronization, profile validation and blackout preservation.");
    }

    private static void CheckPickerRendering(ColourPicker picker)
    {
        var width = (int)picker.ActualWidth;
        var height = (int)picker.ActualHeight;
        Check(width > 100 && height == 190, "picker has usable rendered dimensions");
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        var visual = new DrawingVisual();
        using (var drawing = visual.RenderOpen())
            drawing.DrawRectangle(new VisualBrush(picker), null, new Rect(0, 0, width, height));
        bitmap.Render(visual);
        var pixels = new byte[width * height * 4];
        bitmap.CopyPixels(pixels, width * 4, 0);
        Color Pixel(int x, int y)
        {
            var offset = (y * width + x) * 4;
            return Color.FromRgb(pixels[offset + 2], pixels[offset + 1], pixels[offset]);
        }
        var white = Pixel(20, 20);
        var blue = Pixel(width - 30, 30);
        var black = Pixel(width - 30, height - 52);
        var cyan = Pixel(width / 2, height - 19);
        Check(white.R > 180 && white.G > 180 && white.B > 180, "low saturation renders white");
        Check(blue.B > 180 && blue.R < 90 && blue.G < 90, "selected hue renders saturated blue");
        Check(black.R < 40 && black.G < 40 && black.B < 40, "low brightness renders black");
        Check(cyan.R < 40 && cyan.G > 200 && cyan.B > 200, "hue spectrum renders cyan midpoint");
    }

    private static void Press(UIElement target, Window window, Key key) => target.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window)!, 0, key) { RoutedEvent = Keyboard.KeyDownEvent });
    private static IEnumerable<T> Find<T>(DependencyObject root) where T : DependencyObject
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            if (child is T match) yield return match;
            foreach (var descendant in Find<T>(child)) yield return descendant;
        }
    }
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
