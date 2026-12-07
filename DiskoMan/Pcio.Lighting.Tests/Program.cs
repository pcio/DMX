using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Media;
using Pcio.Lighting.App.ViewModels;
using Pcio.Lighting.App.Views;
using Pcio.Lighting.Engine.Services;
using Pcio.Lighting.Enttec;
using Pcio.Lighting.Core.Domain;
using Pcio.Lighting.Infrastructure.Persistence;
using System.IO;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        FixtureProfileChecks.Run();
        ShowChecks.Run();
        ShowRunnerChecks.Run();
        ShowReadinessChecks.Run();
        OfflinePlayerChecks.Run();
        ShowFrameChecks.Run();
        ShowPlaybackChecks.Run();
        CheckTransport();
        CheckWorker();
        CheckSceneRecall();
        CheckWindow();
        Console.WriteLine("PASS: transport, WPF, patch/settings persistence, exact-device startup reconnect, missing/busy device handling, and blackout. No physical adapter was opened.");
    }

    private static void CheckSceneRecall()
    {
        var engine = new DmxOutputCoordinator();
        engine.Fixtures[0].Channels[0].Value = 255;
        engine.Fixtures[0].Channels[3].Value = 255;
        engine.SetMasterDimmer(128);
        var saved = System.Text.Json.JsonSerializer.Serialize(engine.CreateScene("look"));
        var scene = System.Text.Json.JsonSerializer.Deserialize<LightingScene>(saved)!;
        engine.Blackout();
        engine.Fixtures[0].Channels[0].Value = 0;
        Check(engine.TryRecallScene(scene, out _) && engine.MasterDimmer == 0, "unchecked scene recall preserves blackout");
        Check(engine.SnapshotUniverse()[0] == 255 && engine.SnapshotUniverse()[3] == 0, "scene channels restored without releasing blackout");
        engine.SetMasterDimmer(80);
        scene.MasterDimmer = 255;
        Check(engine.TryRecallScene(scene, out _) && engine.MasterDimmer == 80 && engine.SnapshotUniverse()[3] == 80, "full-master saved scene preserves live level");
        scene.MasterDimmer = 300;
        Check(!engine.TryRecallScene(scene, out _) && engine.MasterDimmer == 80, "invalid scene master rejected without mutation");
        scene.MasterDimmer = null;
        engine.Blackout();
        Check(engine.TryRecallScene(scene, out _) && engine.MasterDimmer == 0, "legacy scene does not unexpectedly release blackout");
    }

    private static void CheckTransport()
    {
        var connection = new FakeConnection();
        using (var output = new EnttecOpenDmx("test-adapter", connection))
        {
            var frame = Enumerable.Range(0, 512).Select(index => (byte)(index % 256)).ToArray();
            output.SendFrame(frame);
            Check(connection.Serial == "test-adapter", "explicit serial selection");
            Check(connection.Calls.Take(4).SequenceEqual(new[] { "open", "break-on", "break-off", "write" }), "break ordering");
            Check(connection.Frame is { Length: 513 } && connection.Frame[0] == 0, "513-byte frame and zero start code");
            Check(connection.Frame!.Skip(1).SequenceEqual(frame), "channel ordering");
            output.SendFrame(frame);
            Check(connection.Calls.Count(call => call == "open") == 1, "connection reopened every frame");
            Throws<ArgumentException>(() => output.SendFrame(new byte[511]));
        }
        Check(connection.Closed, "transport close");
        var partial = new FakeConnection { PartialWrite = true };
        using (var output = new EnttecOpenDmx("test", partial)) Throws<InvalidOperationException>(() => output.SendFrame(new byte[512]));
        var stuck = new FakeConnection { PendingForever = true };
        using (var output = new EnttecOpenDmx("test", stuck)) Throws<TimeoutException>(() => output.SendFrame(new byte[512]));
    }

    private static void CheckWorker()
    {
        var connection = new FakeConnection();
        var output = new EnttecOpenDmx("test", connection);
        var service = new DmxFrameService(output, new byte[512]);
        Check(SpinWait.SpinUntil(() => service.FrameCount >= 2, 3000), "continuous frames");
        var frame = Enumerable.Repeat((byte)42, 512).ToArray();
        service.PublishFrame(frame);
        Array.Fill(frame, (byte)99);
        Check(SpinWait.SpinUntil(() => connection.Frame?[1] == 42, 3000), "immutable published snapshot");
        var final = Enumerable.Repeat((byte)7, 512).ToArray();
        service.StopWithFrame(final);
        Check(connection.Frames.TakeLast(3).All(frame => frame.Skip(1).All(value => value == 7)), "three final blackout frames");
        Check(connection.Frame!.Skip(1).All(value => value == 7), "final shutdown frame");
        Check(connection.Closed && connection.Threads.Distinct().Count() == 1 && connection.Threads[0] != Environment.CurrentManagedThreadId, "serialized worker ownership");
        var failed = new FakeConnection { PartialWrite = true };
        using var failedService = new DmxFrameService(new EnttecOpenDmx("test", failed), new byte[512]);
        Check(SpinWait.SpinUntil(() => failedService.Error is not null && failed.Closed, 3000), "fault surfaced and connection closed");
        Check(!failedService.IsRunning, "fault state");
        var initFailure = new FakeConnection { FailOpen = true, FailClose = true };
        using var initService = new DmxFrameService(new EnttecOpenDmx("test", initFailure), new byte[512]);
        Check(SpinWait.SpinUntil(() => initFailure.Closed, 3000), "initialization failure cleanup");
        initService.Dispose();
        Check(initService.Error is AggregateException combined && combined.InnerExceptions.Count == 2, "initialization and close faults retained");
    }

    private static void CheckWindow()
    {
        var app = new Pcio.Lighting.App.App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.InitializeComponent();
        var settingsDirectory = Path.Combine(Path.GetTempPath(), "PcioLighting-check-" + Guid.NewGuid());
        var repository = new SettingsRepository(Path.Combine(settingsDirectory, "settings.json"));
        var window = new LightingConsoleWindow(new LightingConsoleViewModel(settingsRepository: repository));
        window.Show();
        Pump();
        var vm = (LightingConsoleViewModel)window.DataContext;
        Check(vm.Output.Status == "SIMULATOR ONLINE" && !vm.Output.CanConnect, "safe simulation startup");
        vm.Output.SelectedDevice = new FtdiDeviceInfo("generic", "fake", 0x04036001, false);
        Check(!vm.Output.CanConnect, "confirmation required");
        vm.Output.ConfirmedAdapter = true;
        Check(vm.Output.CanConnect, "explicit adapter selection");
        vm.Output.SelectedDevice = new FtdiDeviceInfo("other device", "fake", 0x04036010, false);
        vm.Output.ConfirmedAdapter = true;
        Check(!vm.Output.CanConnect, "unsupported device rejected");
        vm.Output.SelectedDevice = new FtdiDeviceInfo("in use", "fake", 0x04036001, true);
        vm.Output.ConfirmedAdapter = true;
        Check(!vm.Output.CanConnect, "in-use device rejected");
        var tabs = Descendants<TabControl>(window).Single();
        for (int index = 0; index < tabs.Items.Count; index++) { tabs.SelectedIndex = index; Pump(); }
        Check(vm.Engine.UniverseChannels.Count == 512, "universe monitor");
        var profileSelector = Descendants<ComboBox>(window).Single(selector => selector.Name == "ProfileSelector");
        GraphicalControlChecks.Run(window, vm, Pump);
        ChannelFunctionChecks.Run(window, vm, Pump);
        ShowEditorChecks.Run(window, vm, Pump);
        ShowPlayerWindowChecks.Run(window, Pump);
        vm.SelectedFixture = vm.Engine.Fixtures[1];
        Pump();
        CheckProfileDisplay(profileSelector, vm);
        profileSelector.SelectedItem = vm.ProfileOptions.Single(profile => profile.Mode == "3-channel");
        Pump();
        CheckProfileDisplay(profileSelector, vm);
        Check(repository.Load().Fixtures.Single(fixture => fixture.Id == "par-right").ProfileId == vm.SelectedProfile!.Id, "UI mode selection saved");
        vm.SelectedFixture = vm.Engine.Fixtures[2]; Pump(); CheckProfileDisplay(profileSelector, vm);
        vm.SelectedFixture = vm.Engine.Fixtures[1]; Pump(); CheckProfileDisplay(profileSelector, vm);
        vm.SelectedScene = vm.Engine.CreateScene("selection check");
        profileSelector.SelectedItem = vm.ProfileOptions.Single(profile => profile.Mode == "7-channel");
        vm.RecallScene(); Pump(); CheckProfileDisplay(profileSelector, vm);
        vm.Engine.Fixtures[0].Channels[0].Value = 255;
        vm.Engine.Fixtures[0].Channels[3].Value = 255;
        vm.MasterDimmer = 128;
        vm.SelectedScene = vm.Engine.CreateScene("master restore");
        vm.Blackout();
        vm.RecallScene(); Pump();
        Check(vm.MasterDimmer == 0 && vm.Engine.UniverseChannels[3].Value == 0, "unchecked view model recall retains blackout");
        vm.SelectedScene.MasterDimmer = null;
        vm.Blackout(); vm.RecallScene();
        Check(vm.MasterDimmer == 0 && vm.StatusMessage.Contains("master unchanged"), "recall master explanation visible");
        tabs.SelectedIndex = 2; Pump();
        var fullMaster = Descendants<CheckBox>(window).Single(box => Equals(box.Content, "Set master to 100% on recall"));
        Check(fullMaster.IsChecked == false, "master override unchecked by default");
        fullMaster.IsChecked = true;
        vm.RecallScene(); Pump();
        Check(vm.RecallAtFullMaster && vm.MasterDimmer == 255 && vm.Engine.UniverseChannels[3].Value == 255, "checkbox forces full DMX master for legacy scene");
        Check(vm.SelectedScene.MasterDimmer is null, "override does not mutate legacy saved scene");
        vm.SelectedScene.MasterDimmer = 64;
        vm.Blackout(); vm.RecallScene();
        Check(vm.MasterDimmer == 255 && vm.SelectedScene.MasterDimmer == 64, "override respects scene immutability");
        fullMaster.IsChecked = false;
        vm.MasterDimmer = 90;
        vm.SelectedScene.MasterDimmer = 255;
        vm.RecallScene();
        Check(vm.MasterDimmer == 90 && vm.Engine.UniverseChannels[3].Value == 90, "unchecked full-master scene preserves current level");
        vm.Blackout(); vm.RecallScene();
        Check(vm.MasterDimmer == 0, "unchecked full-master scene preserves blackout");
        fullMaster.IsChecked = true;
        vm.SelectedScene.MasterDimmer = 300;
        vm.Blackout(); vm.RecallScene();
        Check(vm.MasterDimmer == 0, "invalid recall does not release blackout with override");
        var restartedVm = new LightingConsoleViewModel(settingsRepository: repository);
        Check(!restartedVm.RecallAtFullMaster, "restart clears optional master override");
        var restarted = new LightingConsoleWindow(restartedVm);
        restarted.Show(); Pump();
        restartedVm.SelectedFixture = restartedVm.Engine.Fixtures[1]; Pump();
        CheckProfileDisplay(Descendants<ComboBox>(restarted).Single(selector => selector.Name == "ProfileSelector"), restartedVm);
        Check(restartedVm.SelectedProfile!.Mode == "3-channel", "restored mode displayed");
        restarted.Close(); Pump(); Pump();
        var lifecycle = window.Dispatcher.InvokeAsync(CheckConnectionLifecycleAsync).Task.Unwrap();
        while (!lifecycle.IsCompleted) Pump();
        lifecycle.GetAwaiter().GetResult();
        var settingsCheck = window.Dispatcher.InvokeAsync(() => CheckSettingsAsync(repository)).Task.Unwrap();
        while (!settingsCheck.IsCompleted) Pump();
        settingsCheck.GetAwaiter().GetResult();
        var startupCheck = window.Dispatcher.InvokeAsync(CheckAutomaticConnectionAsync).Task.Unwrap();
        while (!startupCheck.IsCompleted) Pump();
        startupCheck.GetAwaiter().GetResult();
        var shutdown = window.Dispatcher.InvokeAsync(() => vm.Output.ShutdownAsync()).Task.Unwrap();
        while (!shutdown.IsCompleted) Pump();
        Check(shutdown.GetAwaiter().GetResult() is null, "simulator shutdown");
        window.Close(); Pump(); app.Shutdown();
        File.Delete(repository.FilePath);
        Directory.Delete(settingsDirectory);
    }

    private static void CheckProfileDisplay(ComboBox selector, LightingConsoleViewModel viewModel)
    {
        Check(ReferenceEquals(selector.SelectedItem, viewModel.SelectedFixture!.Profile), "dropdown selected profile matches fixture");
        Check(Descendants<TextBlock>(selector).Any(text => text.Text == viewModel.SelectedFixture.Profile.DisplayName),
            $"dropdown mode label rendered (expected '{viewModel.SelectedFixture.Profile.DisplayName}', actual '{string.Join(" | ", Descendants<TextBlock>(selector).Select(text => text.Text))}')");
    }

    private static async Task CheckSettingsAsync(SettingsRepository repository)
    {
        var first = new LightingConsoleViewModel(settingsRepository: repository);
        first.SelectedFixture = first.Engine.Fixtures[2];
        first.CommitAddress("40");
        first.SelectedFixture = first.Engine.Fixtures[1];
        first.CommitAddress("17");
        first.SelectedProfile = first.Engine.Profiles.Single(profile => profile.Family == "QTX PAR-100" && profile.Mode == "3-channel");
        var second = new LightingConsoleViewModel(settingsRepository: repository);
        Check(second.Engine.Fixtures[2].StartAddress == 40 && second.Engine.Fixtures[1].StartAddress == 17, "patch persisted across restart");
        Check(second.Engine.Fixtures[1].Profile.Mode == "3-channel", "profile persisted across restart");
        second.SelectedFixture = second.Engine.Fixtures[1];
        second.CommitAddress("1");
        Check(repository.Load().Fixtures.Single(fixture => fixture.Id == "par-right").StartAddress == 17, "invalid edit not persisted");
        var rememberedSettings = repository.Load();
        rememberedSettings.AdapterSerialNumber = "persisted-adapter";
        rememberedSettings.AdapterDeviceId = 0x04036001;
        rememberedSettings.ReconnectOnStartup = true;
        repository.Save(rememberedSettings);
        Check(repository.Load().AdapterSerialNumber == "persisted-adapter" && repository.Load().ReconnectOnStartup, "adapter preference persisted");
        var saved = File.ReadAllText(repository.FilePath);
        File.WriteAllText(repository.FilePath, "{broken");
        var invalid = new LightingConsoleViewModel(settingsRepository: repository);
        Check(invalid.StatusMessage.Contains("Could not load configuration") && !invalid.Output.ReconnectOnStartup, "corrupt settings visible and reconnect disabled");
        rememberedSettings.Fixtures[1].StartAddress = 1;
        repository.Save(rememberedSettings);
        var overlapping = new LightingConsoleViewModel(settingsRepository: repository);
        Check(overlapping.StatusMessage.Contains("Could not load configuration") && !overlapping.Output.ReconnectOnStartup, "overlapping saved patch disables reconnect");
        File.WriteAllText(repository.FilePath, saved);
        var unwritable = new LightingConsoleViewModel(settingsRepository: new SettingsRepository(Path.GetDirectoryName(repository.FilePath)!));
        unwritable.CommitAddress("50");
        Check(unwritable.StatusMessage.Contains("Could not save configuration"), "save failure visible");
        Check(await first.Output.ShutdownAsync() is null && await second.Output.ShutdownAsync() is null && await invalid.Output.ShutdownAsync() is null
            && await overlapping.Output.ShutdownAsync() is null && await unwritable.Output.ShutdownAsync() is null, "settings test cleanup");
    }

    private static async Task CheckAutomaticConnectionAsync()
    {
        var settings = new LightingSettings { AdapterSerialNumber = "remembered", AdapterDeviceId = 0x04036001, ReconnectOnStartup = true };
        var connection = new FakeConnection();
        var saves = 0;
        var output = new OutputConnectionViewModel(new DmxOutputCoordinator(), serial => new EnttecOpenDmx(serial, connection),
            settings, () => saves++, () => new[] { new FtdiDeviceInfo("adapter", "remembered", 0x04036001, false) });
        await output.InitializeAsync();
        for (var index = 0; index < 40 && output.Status != "USB OUTPUT ACTIVE"; index++) { await Task.Delay(20); output.RefreshStatus(); }
        Check(output.Status == "USB OUTPUT ACTIVE" && connection.Serial == "remembered" && saves > 0, "automatic exact adapter reconnect");
        Check(connection.Frame![4] == 0, "automatic connection in blackout");
        await output.ShutdownAsync();
        Check(settings.ReconnectOnStartup, "normal shutdown preserves reconnect preference");
        foreach (var devices in new IReadOnlyList<FtdiDeviceInfo>[]
        {
            new[] { new FtdiDeviceInfo("other", "different", 0x04036001, false) },
            new[] { new FtdiDeviceInfo("busy", "remembered", 0x04036001, true) },
            Array.Empty<FtdiDeviceInfo>()
        })
        {
            var opened = false;
            var unavailable = new OutputConnectionViewModel(new DmxOutputCoordinator(), serial => { opened = true; return new EnttecOpenDmx(serial, new FakeConnection()); },
                settings, discover: () => devices);
            await unavailable.InitializeAsync();
            Check(!opened && unavailable.Message.Contains("Automatic connection unavailable"), "missing/busy/different adapter never opened");
            await unavailable.ShutdownAsync();
        }
        settings.ReconnectOnStartup = false;
        var manualOpened = false;
        var manual = new OutputConnectionViewModel(new DmxOutputCoordinator(), serial => { manualOpened = true; return new EnttecOpenDmx(serial, new FakeConnection()); },
            settings, discover: () => new[] { new FtdiDeviceInfo("adapter", "remembered", 0x04036001, false) });
        await manual.InitializeAsync();
        Check(!manualOpened && manual.CanConnect, "manual preference preselects without opening");
        await manual.ShutdownAsync();
    }

    private static async Task CheckConnectionLifecycleAsync()
    {
        var engine = new DmxOutputCoordinator();
        engine.Fixtures[0].Channels[0].Value = 255;
        engine.Fixtures[0].Channels[3].Value = 255;
        var connections = new List<FakeConnection>();
        var output = new OutputConnectionViewModel(engine, serial =>
        {
            var connection = new FakeConnection { PartialWrite = connections.Count == 1 };
            connections.Add(connection);
            return new EnttecOpenDmx(serial, connection);
        });
        output.SelectedDevice = new FtdiDeviceInfo("fake", "selected-serial", 0x04036001, false);
        output.ConfirmedAdapter = true;
        await output.ConnectAsync();
        Check(!output.CanEditPatch && output.CanDisconnect, "connected availability");
        for (var index = 0; index < 40 && output.Status != "USB OUTPUT ACTIVE"; index++)
        {
            await Task.Delay(20); output.RefreshStatus();
        }
        Check(output.Status == "USB OUTPUT ACTIVE", "hardware active state");
        Check(connections[0].Frame![4] == 0, "connect in fixture-defined blackout");
        Check(connections[0].Serial == "selected-serial", "selected connection identity");
        await output.DisconnectAsync();
        Check(output.Status == "SIMULATOR ONLINE" && connections[0].Closed && !output.CanConnect && !output.ReconnectOnStartup, "explicit disconnect to simulation disables startup reconnect");
        output.ConfirmedAdapter = true;
        await output.ConnectAsync();
        for (var index = 0; index < 40 && output.Status != "USB OUTPUT FAILED"; index++)
        {
            await Task.Delay(20); output.RefreshStatus();
        }
        Check(output.Status == "USB OUTPUT FAILED" && output.CanDisconnect, "failure state without silent fallback");
        await output.DisconnectAsync();
        Check(output.Message.Contains("shutdown error", StringComparison.OrdinalIgnoreCase), "shutdown fault notification");
        Check(await output.ShutdownAsync() is null, "lifecycle final shutdown");
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            if (child is T value) yield return value;
            foreach (var nested in Descendants<T>(child)) yield return nested;
        }
    }

    private static void Pump()
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start(); Dispatcher.PushFrame(frame);
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException($"Failed check: {message}");
    }

    private static void Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }

    private sealed class FakeConnection : IFtdiConnection
    {
        private byte[]? _frame;
        public byte[]? Frame => Volatile.Read(ref _frame);
        public string? Serial { get; private set; }
        public List<string> Calls { get; } = [];
        public List<int> Threads { get; } = [];
        public List<byte[]> Frames { get; } = [];
        public bool PartialWrite { get; init; }
        public bool PendingForever { get; init; }
        public bool FailOpen { get; init; }
        public bool FailClose { get; init; }
        private int _closed;
        public bool Closed => Volatile.Read(ref _closed) != 0;
        private void Record(string call) { Calls.Add(call); Threads.Add(Environment.CurrentManagedThreadId); }
        public void Open(string serialNumber) { Serial = serialNumber; Record("open"); if (FailOpen) throw new InvalidOperationException("Fake initialization failure."); }
        public void SetBreak(bool enabled) => Record(enabled ? "break-on" : "break-off");
        public int Write(byte[] frame) { Record("write"); var copy = (byte[])frame.Clone(); Frames.Add(copy); Volatile.Write(ref _frame, copy); return PartialWrite ? 512 : frame.Length; }
        public uint GetPendingTransmitBytes() { Record("drain"); return PendingForever ? 513u : 0; }
        public void Dispose() { Record("close"); Volatile.Write(ref _closed, 1); if (FailClose) throw new InvalidOperationException("Fake close failure."); }
    }
}
