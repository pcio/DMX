using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Pcio.Lighting.App.Controls;
using Pcio.Lighting.App.ViewModels;
using Pcio.Lighting.App.Views;
using Pcio.Lighting.Core.Domain;
using Pcio.Lighting.Engine.Services;
using Pcio.Lighting.Infrastructure.Persistence;

internal static class ShowEditorChecks
{
    public static void Run(LightingConsoleWindow owner, LightingConsoleViewModel console, Action pump)
    {
        var directory = Path.Combine(Path.GetTempPath(), "PcioShowEditor-" + Guid.NewGuid().ToString("N"));
        var repository = new ShowRepository(directory);
        var editor = new ShowEditorViewModel(repository);
        var original = console.Engine.SnapshotUniverse();
        var master = console.MasterDimmer;
        try
        {
            editor.New("Example");
            var scene = console.Engine.CreateScene("Scene");
            var first = editor.AddScene(scene, -200, 300);
            var second = editor.Duplicate(first);
            editor.SetGeometry(first, -400, 180, 300, 180);
            Check(editor.IsDirty && first.Width == 300 && second.Id != first.Id, "state add duplicate and resize");
            editor.Save("Renamed");
            editor.RefreshLibrary();
            Check(!editor.IsDirty && editor.Library.Count == 1, "show save and library");
            var playerProfiles = new FixtureProfileRepository(Path.Combine(directory, "profiles"));
            var playerConsole = new LightingConsoleViewModel(new DmxOutputCoordinator(), new SettingsRepository(Path.Combine(directory, "settings", "player.json")), playerProfiles,
                (rig, settings, save) => new OutputConnectionViewModel(rig, _ => new SimulatedDmxOutput(), settings, () => { }, () => []));
            var initialize = playerConsole.Output.InitializeAsync();
            while (!initialize.IsCompleted) pump();
            initialize.GetAwaiter().GetResult();
            playerConsole.Output.SelectedDevice = new Pcio.Lighting.Enttec.FtdiDeviceInfo("fake", "fake", 0x04036001, false);
            playerConsole.Output.ConfirmedAdapter = true;
            var connect = playerConsole.Output.ConnectAsync();
            while (!connect.IsCompleted || !playerConsole.Output.IsHardwareActive) pump();
            connect.GetAwaiter().GetResult();
            var playerWindow = new ShowPlayerWindow(repository, playerProfiles, playerConsole) { Owner = owner };
            owner.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                var selector = Find<System.Windows.Controls.ComboBox>(playerWindow).Single();
                Check(selector.Items.Count == 1, "workspace lists saved shows in a dropdown");
                selector.SelectedIndex = 0;
                Check(Find<ShowCanvas>(playerWindow).Single().IsReadOnly, "workspace shows the selected show as a read-only diagram");
                owner.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
                {
                    var preview = Application.Current.Windows.OfType<ShowEditorWindow>().Single();
                    var canvas = Find<ShowCanvas>(preview).Single();
                    Check(preview.Owner == playerWindow && canvas.IsReadOnly && canvas.ActiveStateId == first.Id && Find<System.Windows.Controls.TextBlock>(preview).Any(text => text.Text.Contains("NO DMX OUTPUT")), "offline preview runs on the editor canvas without DMX output");
                    preview.Close();
                }));
                Find<System.Windows.Controls.Button>(playerWindow).Single(button => Equals(button.Content, "PREVIEW SELECTED SHOW")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                Check(console.Engine.SnapshotUniverse().SequenceEqual(original) && console.MasterDimmer == master, "player preview cannot alter live output");
                playerWindow.Close();
            }));
            playerWindow.ShowDialog();
            var id = editor.Show!.Id;
            editor.Load(id);
            Check(editor.Show!.Name == "Renamed" && editor.Show.States[0].X == -400 && editor.Show.States[0].Width == 300, "canvas geometry persisted");
            var state = editor.Show.States[0];
            var initial = state.Scene.Fixtures[0].Values[0];
            var draft = new ShowStateEditorViewModel(state, console.Engine.Profiles, console.Engine.Fixtures);
            Check(draft.Fixtures.Count == state.Scene.Fixtures.Count && draft.Fixtures.All(fixture => fixture.Channels.Count > 0), "state editor populates all fixture channels");
            draft.Fixtures[0].Channels[0].Value = 87;
            Check(state.Scene.Fixtures[0].Values[0] == initial && scene.Fixtures[0].Values[0] == initial && !editor.IsDirty, "draft changes do not touch state or scene before save");
            editor.ApplyStateEdit(state, draft.Draft);
            Check(state.Scene.Fixtures[0].Values[0] == 87 && editor.IsDirty, "state edit commits to selected show and marks dirty");
            editor.Save("Renamed");
            editor.Load(id);
            Check(editor.Show!.States[0].Scene.Fixtures[0].Values[0] == 87 && editor.Show.States[1].Scene.Fixtures[0].Values[0] == initial, "edited values persist independently of duplicate state");
            var source = editor.Show.States[0]; var destination = editor.Show.States[1];
            editor.SetDefaultDuration(7);
            var transitionDraft = new ShowTransitionEditorViewModel(editor.Show, null, console.Engine.Profiles);
            transitionDraft.Draft.SourceStateId = source.Id; transitionDraft.Draft.DestinationStateId = destination.Id; transitionDraft.Draft.Title = "First fade";
            transitionDraft.PopulateDifferences();
            Check(transitionDraft.Draft.DurationSeconds == 7 && transitionDraft.Channels.Count == 1 && transitionDraft.Channels[0].From == 87 && transitionDraft.Channels[0].To == initial, "default duration and exact state differences");
            var channelsBefore = transitionDraft.Channels.Count;
            var extra = transitionDraft.AvailableChannels().First(); transitionDraft.Channels.Add(extra);
            Check(transitionDraft.AvailableChannels().Count == source.Scene.Fixtures.Sum(fixture => fixture.Values.Length) - channelsBefore - 1, "add channel excludes existing rows");
            transitionDraft.Channels.Remove(extra);
            editor.ApplyTransition(transitionDraft.ValidateAndBuild());
            var savedEdge = editor.Show.Transitions.Single();
            var staged = new ShowTransitionEditorViewModel(editor.Show, savedEdge, console.Engine.Profiles);
            staged.Channels[0].To = 88;
            Check(savedEdge.Channels[0].To == initial && staged.HasStaleEndpoints(), "transition edits are isolated and stale endpoints detected");
            staged.Channels.Clear();
            Check(staged.HasStaleEndpoints(), "missing state differences are flagged");
            staged.PopulateDifferences(); staged.Draft.MinimumVisit = 1; staged.Draft.MaximumVisit = 2;
            editor.ApplyTransition(staged.ValidateAndBuild(), savedEdge.Id);
            savedEdge = editor.Show.Transitions.Single();
            var copy = ShowTransitionEditorViewModel.Copy(savedEdge); copy.Id = Guid.NewGuid(); copy.Title = "Exit"; copy.MinimumVisit = 2; copy.MaximumVisit = null;
            var branch = new ShowTransitionEditorViewModel(editor.Show, copy, console.Engine.Profiles);
            Reject(() => branch.ValidateAndBuild());
            Check(editor.Show.Transitions.Count == 1 && editor.Show.Transitions[0].MaximumVisit == 2, "overlap rejected without modifying show");
            branch.Draft.MinimumVisit = 3;
            editor.ApplyTransition(branch.ValidateAndBuild());
            Check(editor.Show.Transitions.Count == 2, "disjoint visit branch accepted");
            editor.Save("Renamed"); editor.Load(id);
            Check(editor.Show!.DefaultTransitionSeconds == 7 && editor.Show.Transitions.Count == 2 && editor.Show.Transitions[1].MinimumVisit == 3, "transition and default duration persist");
            editor.DeleteTransition(editor.Show.Transitions[1]);
            Check(editor.IsDirty && editor.Show.Transitions.Count == 1, "delete transition marks show dirty");
            var badDestination = ShowState.CopyScene(destination.Scene);
            badDestination.Scene.Fixtures[0].ProfileId = "missing-profile";
            Reject(() => ShowTransitionBuilder.Create(source, badDestination, 5, console.Engine.Profiles));
            badDestination = ShowState.CopyScene(destination.Scene); badDestination.Scene.Fixtures.RemoveAt(0);
            Reject(() => ShowTransitionBuilder.Create(source, badDestination, 5, console.Engine.Profiles));
            var empty = ShowState.CopyScene(new LightingScene { Name = "empty" });
            Check(ShowTransitionBuilder.Create(empty, empty, 5, console.Engine.Profiles).Channels.Count == 0, "empty rigs produce an empty transition");
            CheckCanvasEdges(console, repository);
            var monitor = new Rect(-1920, -100, 1920, 1040);
            Check(PointerMonitorPlacement.CalculateBounds(monitor, new Size(800, 700), false) == new Rect(-1360, 70, 800, 700), "dialog centers on negative-coordinate monitor");
            Check(PointerMonitorPlacement.CalculateBounds(monitor, new Size(4000, 3000), false) == monitor && PointerMonitorPlacement.CalculateBounds(monitor, new Size(800, 700), true) == monitor, "placement fits or fills monitor work area");
            foreach (var profile in console.Engine.Profiles)
                for (var offset = 0; offset < profile.ChannelCount; offset++)
                    if (profile.Channels[offset].FineOffset.HasValue || profile.Channels.Any(channel => channel.FineOffset == offset))
                        Check(ShowTransitionBuilder.DefaultInterpolation(profile, offset) == ShowInterpolation.StepAtEnd, "fine and coarse channels are not automatically interpolated");
            var unsafeChannel = transitionDraft.AvailableChannels().First(channel => ShowTransitionBuilder.DefaultInterpolation(console.Engine.Profiles.First(profile => profile.Id == channel.ProfileId), channel.Offset) == ShowInterpolation.StepAtEnd);
            unsafeChannel.Interpolation = ShowInterpolation.Linear; transitionDraft.Channels.Add(unsafeChannel);
            Reject(() => transitionDraft.ValidateAndBuild());
            var missing = editor.Show.States[0];
            missing.Scene.Fixtures[0].ProfileId = "missing-profile";
            var unavailable = new ShowStateEditorViewModel(missing, console.Engine.Profiles, console.Engine.Fixtures);
            Check(unavailable.Fixtures[0].Warning.Contains("unavailable") && unavailable.Fixtures[0].Channels.Count == 0 && missing.Scene.Fixtures[0].Values[0] == 87, "unknown profile explicitly warns and preserves values");
            editor.Load(id);
            editor.DeleteState(editor.Show!.States[0]);
            Check(editor.Show.StartStateId == editor.Show.States[0].Id && editor.Show.Transitions.Count == 0 && editor.IsDirty, "delete state removes transitions and updates starting state");
            editor.Save("Renamed");
            editor.Delete(id);
            Check(repository.LoadAll().Count == 0 && editor.Show is null, "show delete removes saved file");
            Check(console.Engine.SnapshotUniverse().SequenceEqual(original) && console.MasterDimmer == master, "editing shows leaves live universe and master unchanged");
            var dialogDraft = new ShowStateEditorViewModel(first, console.Engine.Profiles, console.Engine.Fixtures);
            var stateDialog = new ShowStateEditorWindow(dialogDraft) { Owner = owner };
            owner.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                var slider = Find<System.Windows.Controls.Slider>(stateDialog).First();
                slider.SetCurrentValue(System.Windows.Controls.Slider.ValueProperty, 76d);
                var half = new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, 60) { RoutedEvent = Mouse.PreviewMouseWheelEvent };
                slider.RaiseEvent(half);
                Check(half.Handled && slider.Value == 76, "partial wheel delta is accumulated");
                var remainder = new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, 60) { RoutedEvent = Mouse.PreviewMouseWheelEvent };
                slider.RaiseEvent(remainder);
                pump();
                Check(remainder.Handled && dialogDraft.Draft.Scene.Fixtures[0].Values[0] == 77 && first.Scene.Fixtures[0].Values[0] != 77, "wheel adjusts only the staged state");
                var scroll = Find<System.Windows.Controls.ScrollViewer>(stateDialog).Single(viewer => viewer.ScrollableHeight > 0);
                var scrollWheel = new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, -120) { RoutedEvent = Mouse.PreviewMouseWheelEvent };
                ControlWheelScrolling.Handle(scroll, scrollWheel, ModifierKeys.Control);
                if (!scrollWheel.Handled) slider.RaiseEvent(scrollWheel);
                pump();
                Check(scrollWheel.Handled && slider.Value == 77 && (SystemParameters.WheelScrollLines == 0 || scroll.VerticalOffset > 0), "Ctrl+wheel scrolls without changing slider");
                var down = new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, -120) { RoutedEvent = Mouse.PreviewMouseWheelEvent };
                slider.RaiseEvent(down); pump();
                Check(down.Handled && slider.Value == 76, "wheel down decrements slider");
                Check(console.Engine.SnapshotUniverse().SequenceEqual(original) && console.MasterDimmer == master, "state dialog slider never changes live output");
                Find<System.Windows.Controls.Button>(stateDialog).Single(button => Equals(button.Content, "SAVE STATE")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            }));
            Check(stateDialog.ShowDialog() == true, "state dialog saves staged draft");
            console.Scenes.Add(scene);
            var window = new ShowEditorWindow(console, repository) { Owner = owner };
            owner.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                var canvas = Find<ShowCanvas>(window).Single();
                var wheel = new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, 120) { RoutedEvent = Mouse.MouseWheelEvent };
                canvas.RaiseEvent(wheel);
                Check(wheel.Handled, "canvas mouse wheel zoom consumes event");
                var buttons = Find<System.Windows.Controls.Button>(window).ToArray();
                var previewToggle = buttons.Single(button => Equals(button.Content, "PREVIEW SHOW"));
                var previewReset = buttons.Single(button => Equals(button.Content, "RESET PREVIEW"));
                var previewStop = buttons.Single(button => Equals(button.Content, "STOP PREVIEW"));
                Check(!previewToggle.IsEnabled && !previewReset.IsEnabled && !previewStop.IsEnabled, "preview controls disabled with no show");
                buttons.Single(button => Equals(button.Content, "NEW")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                var scenes = Find<System.Windows.Controls.ListBox>(window).Single(list => ReferenceEquals(list.ItemsSource, console.Scenes));
                scenes.SelectedItem = scene;
                buttons.Single(button => Equals(button.Content, "ADD SELECTED SCENE")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                var expectedState = canvas.SelectedState;
                canvas.Select(null);
                owner.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
                {
                    var report = Application.Current.Windows.OfType<ShowReadinessWindow>().Single();
                    var list = Find<System.Windows.Controls.ListBox>(report).Single();
                    Check(IsDark(list.Background) && list.Items.Count > 0, "readiness report uses readable list and shows fixture warnings");
                    var issue = list.Items.Cast<ShowReadinessIssue>().First(item => item.StateId == expectedState!.Id);
                    list.SelectedItem = issue; pump();
                    var navigate = Find<System.Windows.Controls.Button>(report).Single(button => Equals(button.Content, "SHOW ON DIAGRAM"));
                    Check(navigate.IsEnabled, "state issue can be navigated");
                    navigate.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                }));
                buttons.Single(button => Equals(button.Content, "CHECK READINESS")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                Check(canvas.SelectedState == expectedState, "readiness navigation selects the affected state");
                Check(console.Engine.SnapshotUniverse().SequenceEqual(original) && console.MasterDimmer == master, "readiness check does not alter live output");
                Check(previewToggle.IsEnabled && !previewReset.IsEnabled && !previewStop.IsEnabled, "preview available for a show but reset and stop require an active preview");
                previewToggle.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                Check(canvas.IsReadOnly && canvas.ActiveStateId == expectedState!.Id && previewReset.IsEnabled && previewStop.IsEnabled && Find<System.Windows.Controls.TextBlock>(window).Any(text => text.Text.Contains("NO DMX OUTPUT")), "editor preview highlights the state in offline mode");
                previewToggle.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                Check(Equals(previewToggle.Content, "RESUME PREVIEW"), "preview can pause");
                previewReset.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                Check(Equals(previewToggle.Content, "PAUSE PREVIEW") && previewReset.IsEnabled, "reset resumes a paused preview");
                previewStop.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                Check(!canvas.IsReadOnly && !previewReset.IsEnabled && !previewStop.IsEnabled && console.Engine.SnapshotUniverse().SequenceEqual(original) && console.MasterDimmer == master, "stopping editor preview returns to edit mode without changing output");
                owner.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
                {
                    var opened = Application.Current.Windows.OfType<ShowSimulatorWindow>().Single();
                    Check(opened.Owner == window && Find<ShowCanvas>(opened).Single().ActiveStateId is not null, "show editor opens simulator on the unsaved draft");
                    opened.Close();
                }));
                buttons.Single(button => Equals(button.Content, "DETAILED SIMULATOR")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                buttons.Single(button => Equals(button.Content, "SAVE")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                window.Close();
            }));
            window.ShowDialog();
            console.Scenes.Remove(scene);
            pump();
            var show = new LightingShow { Name = "Dialog", States = [first, second], StartStateId = first.Id };
            var dialogEditor = new ShowTransitionEditorViewModel(show, null, console.Engine.Profiles);
            dialogEditor.Draft.SourceStateId = first.Id; dialogEditor.Draft.DestinationStateId = second.Id; dialogEditor.Draft.Title = "Dialog transition";
            dialogEditor.PopulateDifferences();
            if (dialogEditor.Channels.Count == 0) dialogEditor.Channels.Add(dialogEditor.AvailableChannels().First());
            var transitionWindow = new ShowTransitionEditorWindow(dialogEditor) { Owner = owner };
            owner.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                var list = Find<System.Windows.Controls.ListBox>(transitionWindow).Single();
                list.ScrollIntoView(list.Items[0]); pump();
                var item = (System.Windows.Controls.ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(0);
                Check(IsDark(list.Background) && IsLight(item.Foreground), "unselected transition list contrast");
                list.SelectedIndex = 0; pump(); item.ApplyTemplate();
                var border = (System.Windows.Controls.Border)item.Template.FindName("ItemBorder", item);
                Check(IsDark(border.Background) && IsLight(item.Foreground), "selected transition list contrast");
                var combos = Find<System.Windows.Controls.ComboBox>(transitionWindow).ToArray();
                Check(combos.All(combo => IsDark(combo.Background) && IsLight(combo.Foreground)), "transition combo contrast");
                Check(Find<System.Windows.Controls.TextBlock>(combos[0]).Any(text => text.Text == first.Name), "state combo displays the selected state name");
                combos[0].IsDropDownOpen = true; pump();
                var choice = (System.Windows.Controls.ComboBoxItem)combos[0].ItemContainerGenerator.ContainerFromIndex(0);
                choice.ApplyTemplate();
                var choiceBorder = (System.Windows.Controls.Border)choice.Template.FindName("ItemBorder", choice);
                Check(IsDark(choiceBorder.Background) && IsLight(choice.Foreground), "selected dropdown item contrast");
                combos[0].IsDropDownOpen = false;
                Find<System.Windows.Controls.Button>(transitionWindow).Single(button => Equals(button.Content, "SAVE TRANSITION")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            }));
            Check(transitionWindow.ShowDialog() == true && transitionWindow.Result is not null, "transition dialog saves staged draft");
            Check(console.Engine.SnapshotUniverse().SequenceEqual(original) && console.MasterDimmer == master, "transition dialog leaves live output unchanged");
            var simulatorEditor = new ShowEditorViewModel(repository); simulatorEditor.New("Simulation");
            var simulatorState = simulatorEditor.AddScene(scene, 0, 0);
            var manualLoop = ShowTransitionBuilder.Create(simulatorState, simulatorState, 1, console.Engine.Profiles);
            manualLoop.Trigger = ShowTrigger.Manual; simulatorEditor.ApplyTransition(manualLoop);
            simulatorEditor.Save("Simulation");
            var simulatorRunner = new ShowRunner(simulatorEditor.Show!, console.Engine.Profiles);
            var simulator = new ShowSimulatorWindow(simulatorEditor, simulatorRunner, console.Engine.Profiles, console.Engine.Fixtures) { Owner = owner };
            owner.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                var canvas = Find<ShowCanvas>(simulator).Single();
                Check(canvas.IsReadOnly && canvas.ActiveStateId == simulatorState.Id && simulatorRunner.CurrentVisit == 1, "simulator starts paused with highlighted state and read-only diagram");
                Check(Find<System.Windows.Controls.TextBlock>(simulator).Any(text => text.Text.Contains("Pan ") && text.Text.Contains("Tilt ")) &&
                    Find<System.Windows.Controls.TextBlock>(simulator).Any(text => text.Text.Contains("Colour wheel:")), "simulator renders movement and named wheel indicators");
                var buttons = Find<System.Windows.Controls.Button>(simulator).ToArray();
                var play = buttons.Single(button => Equals(button.Content, "PLAY"));
                var manual = buttons.Single(button => Equals(button.Content, "MANUAL TRIGGER"));
                Check(!manual.IsEnabled, "manual trigger disabled while paused");
                play.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent)); pump();
                Check(Equals(play.Content, "PAUSE") && manual.IsEnabled, "play enables waiting manual trigger");
                manual.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent)); pump();
                Check(simulatorRunner.ActiveTransitionId == manualLoop.Id && canvas.ActiveTransitionId == manualLoop.Id && simulatorRunner.TransitionProgress > 0, "manual trigger animates and highlights the transition");
                play.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                var pausedProgress = simulatorRunner.TransitionProgress; pump();
                Check(Equals(play.Content, "PLAY") && !manual.IsEnabled && simulatorRunner.TransitionProgress == pausedProgress, "pause freezes progress and disables manual trigger");
                buttons.Single(button => Equals(button.Content, "RESET")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                Check(simulatorRunner.CurrentVisit == 1 && simulatorRunner.ActiveTransitionId is null && !simulatorEditor.IsDirty, "reset preserves show draft");
                Check(console.Engine.SnapshotUniverse().SequenceEqual(original) && console.MasterDimmer == master, "simulator never changes live output");
                simulator.Close();
            }));
            simulator.ShowDialog();
            var edgeIssue = new ShowReadinessIssue(ShowIssueSeverity.Warning, "Transition warning", TransitionId: manualLoop.Id);
            var reportWindow = new ShowReadinessWindow([edgeIssue]) { Owner = owner };
            owner.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                var list = Find<System.Windows.Controls.ListBox>(reportWindow).Single(); list.SelectedItem = edgeIssue; pump();
                var item = (System.Windows.Controls.ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(0); item.ApplyTemplate();
                var border = (System.Windows.Controls.Border)item.Template.FindName("ItemBorder", item);
                Check(IsDark(border.Background) && IsLight(item.Foreground), "readiness selected row contrast");
                Find<System.Windows.Controls.Button>(reportWindow).Single(button => Equals(button.Content, "SHOW ON DIAGRAM")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            }));
            Check(reportWindow.ShowDialog() == true && reportWindow.SelectedIssue?.TransitionId == manualLoop.Id, "report returns selected transition target");
            var edgeCanvas = new ShowCanvas(simulatorEditor, console.Engine.Profiles, console.Engine.Fixtures);
            var selectedEdge = simulatorEditor.Show!.Transitions.Single(); edgeCanvas.FocusTransition(selectedEdge);
            Check(edgeCanvas.SelectedTransition == selectedEdge, "transition navigation selects affected edge");
            Console.WriteLine("PASS: offline show and transition editing, readiness navigation, simulator controls, persistence, contrast and live-output isolation.");
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                foreach (var file in Directory.EnumerateFiles(directory)) File.Delete(file);
                Directory.Delete(directory);
            }
        }
    }
    private static IEnumerable<T> Find<T>(DependencyObject root) where T : DependencyObject
    {
        for (var index = 0; index < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, index);
            if (child is T match) yield return match;
            foreach (var nested in Find<T>(child)) yield return nested;
        }
    }
    private static void CheckCanvasEdges(LightingConsoleViewModel console, ShowRepository repository)
    {
        var editor = new ShowEditorViewModel(repository); editor.New("Graph");
        var scene = new LightingScene { Name = "empty" };
        var a = editor.AddScene(scene, 0, 0); var b = editor.AddScene(scene, 400, 0);
        var upper = new ShowTransition { SourceStateId = a.Id, DestinationStateId = b.Id, Title = "Branch A", MinimumVisit = 1, MaximumVisit = 2 };
        var lower = new ShowTransition { SourceStateId = a.Id, DestinationStateId = b.Id, Title = "Branch B", MinimumVisit = 3 };
        var loop = new ShowTransition { SourceStateId = b.Id, DestinationStateId = b.Id, Title = "Loop" };
        editor.ApplyTransition(upper); editor.ApplyTransition(lower); editor.ApplyTransition(loop);
        var canvas = new ShowCanvas(editor, console.Engine.Profiles, console.Engine.Fixtures);
        var one = canvas.TransitionAt(new Point(350, 94.375)); var two = canvas.TransitionAt(new Point(350, 135.625));
        Check(one is not null && two is not null && one.Id != two.Id, "parallel branch curves are individually hit-testable");
        Check(canvas.TransitionAt(new Point(550, 0))?.Id == loop.Id, "self-loop is individually hit-testable");
        canvas.SelectTransition(one); Check(one is not null && canvas.SelectedTransition?.Id == one.Id && canvas.SelectedState is null, "edge selection is independent of state selection");
    }
    private static bool IsDark(System.Windows.Media.Brush brush) => brush is System.Windows.Media.SolidColorBrush solid && solid.Color.R < 100 && solid.Color.G < 100 && solid.Color.B < 100;
    private static bool IsLight(System.Windows.Media.Brush brush) => brush is System.Windows.Media.SolidColorBrush solid && solid.Color.R > 180 && solid.Color.G > 180 && solid.Color.B > 180;
    private static void Reject(Action action)
    {
        try { action(); } catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Invalid transition accepted.");
    }
    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
