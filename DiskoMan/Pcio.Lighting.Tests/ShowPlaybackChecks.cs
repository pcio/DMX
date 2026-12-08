using System.IO;
using Pcio.Lighting.Core.Domain;
using Pcio.Lighting.Engine.Services;

internal static class ShowPlaybackChecks
{
    public static void Run()
    {
        var engine = new DmxOutputCoordinator();
        var scene = engine.CreateScene("start");
        var first = ShowState.CopyScene(scene);
        var second = ShowState.CopyScene(scene);
        var dimmer = engine.Fixtures[0].Profile.DimmerOffset!.Value;
        first.Scene.Fixtures[0].Values[dimmer] = 0;
        second.Scene.Fixtures[0].Values[dimmer] = 200;
        var edge = ShowTransitionBuilder.Create(first, second, 2, engine.Profiles); edge.Trigger = ShowTrigger.Manual;
        var show = new LightingShow { Name = "playback", StartStateId = first.Id, States = [first, second], Transitions = [edge] };
        var output = new SimulatedDmxOutput();
        using var worker = new DmxFrameService(output, engine.SnapshotUniverse());
        engine.StateChanged += (_, _) => worker.PublishFrame(engine.SnapshotUniverse());
        engine.Fixtures[0].Channels[dimmer].Value = 175;
        engine.SetMasterDimmer(128);
        var player = new ShowPlayback(show, engine);
        var address = engine.Fixtures[0].StartAddress - 1 + dimmer;
        var startFrames = new List<byte>();
        engine.StateChanged += (_, _) => startFrames.Add(engine.SnapshotUniverse()[address]);
        player.Start();
        Check(startFrames.SequenceEqual(new byte[] { 0, 0, 0 }) && engine.MasterDimmer == 255, "start blackouts the previous look before releasing the initial show look at full output");
        Check(player.TriggerManual(), "manual transition"); player.Advance(1);
        Check(engine.Fixtures[0].Channels[dimmer].Value == 100 && engine.SnapshotUniverse()[address] == 100, "show controls output without manual master scaling");
        Check(SpinWait.SpinUntil(() => output.LastFrame[address] == 100, 3000), "show frame reaches fake output");
        Reject<InvalidOperationException>(() => player.Start());
        Check(engine.SnapshotUniverse()[address] == 100, "invalid start does not blackout an active show");
        player.Pause();
        Reject<InvalidOperationException>(() => player.Advance(1));
        Check(engine.SnapshotUniverse()[address] == 100, "pause holds the current output");
        player.SelectState(second.Id);
        Check(engine.SnapshotUniverse()[address] == 200 && player.Runner.CurrentStateId == second.Id, "paused scene selection updates runner and live output");
        player.Resume();
        Reject<InvalidOperationException>(() => player.SelectState(first.Id));
        player.Advance(1);
        Check(engine.SnapshotUniverse()[address] == 200 && player.Runner.CurrentStateId == second.Id, "resume continues from selected scene");
        player.Stop();
        Check(engine.MasterDimmer == 0 && engine.SnapshotUniverse()[address] == 0, "stop applies blackout");
        Check(SpinWait.SpinUntil(() => output.LastFrame[address] == 0, 3000), "stop blackout reaches fake output");
        var previous = engine.SnapshotUniverse();
        second.Scene.Fixtures[0].StartAddress++;
        Reject<InvalidDataException>(() => new ShowPlayback(show, engine));
        Check(engine.SnapshotUniverse().SequenceEqual(previous), "all states validated before output changes");
        second.Scene.Fixtures[0].StartAddress--;
        second.Scene.Fixtures.RemoveAt(0);
        Reject<InvalidDataException>(() => new ShowPlayback(show, engine));
        Check(engine.SnapshotUniverse().SequenceEqual(previous), "missing fixture does not change output");
        Console.WriteLine("PASS: live playback patch preflight, simulated frames, master, pause, resume and stop blackout.");
    }

    private static void Reject<T>(Action action) where T : Exception { try { action(); } catch (T) { return; } throw new InvalidOperationException("Invalid playback operation accepted."); }
    private static void Check(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
}
