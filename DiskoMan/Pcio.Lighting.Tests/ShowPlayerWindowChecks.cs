using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Pcio.Lighting.App.Controls;
using Pcio.Lighting.App.ViewModels;
using Pcio.Lighting.App.Views;
using Pcio.Lighting.Core.Abstractions;
using Pcio.Lighting.Core.Domain;
using Pcio.Lighting.Engine.Services;
using Pcio.Lighting.Enttec;
using Pcio.Lighting.Infrastructure.Persistence;

internal static class ShowPlayerWindowChecks
{
    public static void Run(Window owner, Action pump)
    {
        var directory = Path.Combine(Path.GetTempPath(), "PcioPlayer-" + Guid.NewGuid().ToString("N"));
        var repository = new ShowRepository(Path.Combine(directory, "shows"));
        var profiles = new FixtureProfileRepository(Path.Combine(directory, "profiles"));
        var output = new FailingOutput();
        var engine = new DmxOutputCoordinator();
        var settingsRepository = new SettingsRepository(Path.Combine(directory, "settings.json"));
        settingsRepository.Save(new LightingSettings { AdapterSerialNumber = "fake", AdapterDeviceId = 0x04036001, ReconnectOnStartup = true });
        var console = new LightingConsoleViewModel(engine, settingsRepository, profiles,
            (rig, settings, save) => new OutputConnectionViewModel(rig, _ => output, settings, save, () => [new FtdiDeviceInfo("fake", "fake", 0x04036001, false)]));
        var first = ShowState.CopyScene(engine.CreateScene("start"));
        var second = ShowState.CopyScene(first.Scene); second.Name = "end";
        var offset = engine.Fixtures[0].Profile.DimmerOffset!.Value;
        first.Scene.Fixtures[0].Values[offset] = 100;
        second.Scene.Fixtures[0].Values[offset] = 200;
        var edge = ShowTransitionBuilder.Create(first, second, 0.1, engine.Profiles); edge.Trigger = ShowTrigger.Manual;
        repository.Save(new LightingShow { Name = "Show", StartStateId = first.Id, States = [first, second], Transitions = [edge] });
        var window = new ShowPlayerWindow(repository, profiles, console) { Owner = owner };
        try
        {
            window.Show();
            Wait(() => window.IsEnabled && console.Output.IsHardwareActive, pump);
            Check(engine.MasterDimmer == 0 && output.FirstFrame is { } firstFrame && firstFrame.SequenceEqual(engine.SnapshotUniverse()), "first hardware frame is the complete blackout universe");
            var list = Find<ComboBox>(window).Single();
            var detailsPane = Find<Expander>(window).Single();
            var buttons = Find<Button>(window).ToArray();
            Button Control(string label) => buttons.Single(button => Equals(button.Content, label));
            void Click(string label) => Control(label).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(!Control("PLAY / RESUME").IsEnabled && !Control("PAUSE").IsEnabled && !Control("STOP / BLACKOUT").IsEnabled && !Control("MANUAL TRIGGER").IsEnabled && !Control("PREVIEW SELECTED SHOW").IsEnabled, "transport and preview disabled before selecting a show");
            Check(!Find<Slider>(window).Any(), "workspace has no master dimmer slider");
            list.SelectedIndex = 0;
            var canvas = Find<ShowCanvas>(window).Single();
            var expandedCanvasWidth = canvas.ActualWidth;
            detailsPane.IsExpanded = false; window.UpdateLayout();
            Check(canvas.ActualWidth > expandedCanvasWidth, "collapsing show selection and status pane gives canvas more space");
            detailsPane.IsExpanded = true; window.UpdateLayout();
            Check(Control("PLAY / RESUME").IsEnabled && Control("PREVIEW SELECTED SHOW").IsEnabled, "selection enables play and preview");
            window.Dispatcher.BeginInvoke(new Action(() => Application.Current.Windows.OfType<LightingConsoleWindow>().Single(item => item.Owner == window).Close()));
            Click("MANUAL CONTROL");
            Check(console.Output.IsHardwareActive, "closing manual console preserves shared output connection");
            canvas = Find<ShowCanvas>(window).Single();
            Click("PLAY / RESUME"); pump();
            Check(!list.IsEnabled && console.Engine.MasterDimmer == 255 && Find<ShowCanvas>(window).Single().ActiveStateId == first.Id, "live play highlights the initial state and releases the show at full output");
            Check(!Control("PLAY / RESUME").IsEnabled && Control("PAUSE").IsEnabled && Control("STOP / BLACKOUT").IsEnabled && Control("MANUAL TRIGGER").IsEnabled && !Control("PREVIEW SELECTED SHOW").IsEnabled && !Control("EDIT / CREATE SHOW").IsEnabled && !Control("REFRESH SHOWS").IsEnabled, "playing enables valid transport controls and locks offline actions");
            var address = engine.Fixtures[0].StartAddress - 1 + offset;
            Wait(() => output.Frame[address] == 100, pump);
            Click("PAUSE");
            Check(Control("PLAY / RESUME").IsEnabled && !Control("PAUSE").IsEnabled && !Control("MANUAL TRIGGER").IsEnabled && output.Frame[address] == 100, "pausing a manual-wait state holds output and disables its trigger");
            Click("PLAY / RESUME");
            Check(Control("MANUAL TRIGGER").IsEnabled, "resuming restores the available manual trigger");
            Click("MANUAL TRIGGER");
            Check(Find<ShowCanvas>(window).Single().ActiveTransitionId == edge.Id && !Control("MANUAL TRIGGER").IsEnabled, "live manual trigger highlights its transition and becomes unavailable");
            Wait(() => output.Frame[address] == 200, pump);
            Click("PAUSE");
            Check(Find<TextBlock>(window).Any(text => text.Text.Contains("Paused ·")) && Control("PLAY / RESUME").IsEnabled && !Control("PAUSE").IsEnabled && Control("STOP / BLACKOUT").IsEnabled && !Control("MANUAL TRIGGER").IsEnabled, "pause freezes output and enables resume only");
            canvas.Select(first);
            Check(canvas.ActiveStateId == first.Id && console.Engine.Fixtures[0].Channels[offset].Value == 100 && Find<TextBlock>(window).Any(text => text.Text.Contains("Paused at 'start'")), "selecting a canvas state while paused applies it and makes it current");
            Click("PLAY / RESUME"); pump();
            Click("STOP / BLACKOUT");
            Wait(() => output.Frame[address] == 0, pump);
            Check(list.IsEnabled && engine.MasterDimmer == 0 && Control("PLAY / RESUME").IsEnabled && !Control("PAUSE").IsEnabled && !Control("STOP / BLACKOUT").IsEnabled && Control("PREVIEW SELECTED SHOW").IsEnabled, "stop releases selection, restores controls and publishes blackout");
            Click("PLAY / RESUME"); pump();
            window.Dispatcher.BeginInvoke(new Action(() => Application.Current.Windows.OfType<LightingConsoleWindow>().Single(item => item.Owner == window).Close()));
            Click("MANUAL CONTROL");
            Check(engine.MasterDimmer == 0 && list.IsEnabled && console.Output.IsHardwareActive, "opening manual console stops playback without disconnecting");
            Click("PLAY / RESUME"); pump();
            output.Fail = true;
            Wait(() => Find<TextBlock>(window).Any(text => text.Text.Contains("Playback stopped:") && text.Text.Contains("fake output failure")), pump);
            Check(engine.MasterDimmer == 0 && list.IsEnabled && !Control("PLAY / RESUME").IsEnabled && !Control("PAUSE").IsEnabled && !Control("MANUAL TRIGGER").IsEnabled, "output failure stops playback, applies blackout locally and disables live transport");
            var disconnect = console.Output.DisconnectAsync(); Wait(() => disconnect.IsCompleted, pump); disconnect.GetAwaiter().GetResult();
            window.Close(); Wait(() => !window.IsVisible, pump);
            CheckStartupRecovery(owner, pump, directory, profiles, false);
            CheckStartupRecovery(owner, pump, directory, profiles, true);
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
        Console.WriteLine("PASS: player startup reconnect, recovery console, live controls and fake output failure.");
    }

    private static void CheckStartupRecovery(Window owner, Action pump, string directory, FixtureProfileRepository profiles, bool failOutput)
    {
        var settings = new SettingsRepository(Path.Combine(directory, failOutput ? "failed.json" : "missing.json"));
        settings.Save(new LightingSettings { AdapterSerialNumber = "remembered", AdapterDeviceId = 0x04036001, ReconnectOnStartup = true });
        var fake = new FailingOutput { Fail = failOutput };
        var engine = new DmxOutputCoordinator();
        var console = new LightingConsoleViewModel(engine, settings, profiles,
            (rig, saved, save) => new OutputConnectionViewModel(rig, _ => fake, saved, save,
                () => failOutput ? [new FtdiDeviceInfo("fake", "remembered", 0x04036001, false)] : []));
        var player = new ShowPlayerWindow(new ShowRepository(Path.Combine(directory, "shows")), profiles, console) { Owner = owner };
        var opened = false;
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
        timer.Tick += (_, _) =>
        {
            var dialog = Application.Current.Windows.OfType<LightingConsoleWindow>().FirstOrDefault(item => item.Owner == player);
            if (dialog is null) return;
            opened = true;
            Check(Find<TabControl>(dialog).Single().SelectedIndex == 4, "startup failure opens USB tab");
            Check(engine.MasterDimmer == 0 && !console.Output.IsHardwareActive, "failed startup remains in blackout");
            Check(failOutput ? console.Output.Message.Contains("fake output failure") : console.Output.Message.Contains("Automatic connection unavailable"), "startup connection error is visible");
            timer.Stop(); dialog.Close();
        };
        timer.Start(); player.Show();
        Wait(() => opened, pump); timer.Stop();
        if (failOutput)
        {
            var disconnect = console.Output.DisconnectAsync(); Wait(() => disconnect.IsCompleted, pump); disconnect.GetAwaiter().GetResult();
        }
        player.Close(); Wait(() => !player.IsVisible, pump);
    }

    private static void Wait(Func<bool> condition, Action pump)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition() && DateTime.UtcNow < deadline) pump();
        Check(condition(), "timed out waiting for player operation");
    }
    private static IEnumerable<T> Find<T>(DependencyObject root) where T : DependencyObject
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            if (child is T value) yield return value;
            foreach (var nested in Find<T>(child)) yield return nested;
        }
    }
    private static void Check(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private sealed class FailingOutput : IDmxOutput
    {
        private byte[] _frame = new byte[512];
        private byte[]? _firstFrame;
        private int _fail;
        public byte[] Frame => Volatile.Read(ref _frame);
        public byte[]? FirstFrame => Volatile.Read(ref _firstFrame);
        public bool Fail { set => Volatile.Write(ref _fail, value ? 1 : 0); }
        public void SendFrame(ReadOnlyMemory<byte> channelValues)
        {
            if (Volatile.Read(ref _fail) != 0) throw new IOException("fake output failure");
            var frame = channelValues.ToArray();
            Interlocked.CompareExchange(ref _firstFrame, frame, null);
            Volatile.Write(ref _frame, frame);
        }
    }
}
