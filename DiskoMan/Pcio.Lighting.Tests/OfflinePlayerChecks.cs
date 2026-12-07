using Pcio.Lighting.Core.Domain;
using Pcio.Lighting.Engine.Services;

internal static class OfflinePlayerChecks
{
    public static void Run()
    {
        var profile = new FixtureProfile("rgb", "test", "test", "test", "mode", [new DmxChannelDefinition(0, "Red", "")], redOffset: 0);
        ShowState MakeState(string name, int value) => ShowState.CopyScene(new LightingScene { Name = name, Fixtures = [new FixtureSceneState { Id = "lamp", ProfileId = "rgb", StartAddress = 1, Values = [value] }] });
        var a = MakeState("a", 0); var b = MakeState("b", 100);
        var edge = ShowTransitionBuilder.Create(a, b, 2, [profile]); edge.Trigger = ShowTrigger.Manual;
        var show = new LightingShow { Name = "test", StartStateId = a.Id, States = [a, b], Transitions = [edge] };
        var player = new OfflineShowPlayer(show, [profile]);
        Check(player.State == OfflinePlayerState.Stopped && player.Runner.CurrentVisit == 1, "starts stopped");
        Reject(() => player.Advance(1)); Reject(() => player.Resume()); Reject(() => player.TriggerManual());
        player.Start(); Check(player.State == OfflinePlayerState.Playing && player.TriggerManual(), "manual trigger on start");
        player.Advance(1); Check(player.Runner.FixtureValues[0].Values[0] == 50, "elapsed time advances snapshot");
        player.Pause(); Reject(() => player.Advance(1)); Reject(() => player.TriggerManual());
        Check(player.Runner.FixtureValues[0].Values[0] == 50, "pause freezes values");
        player.Resume(); player.Advance(1);
        Check(player.Runner.CurrentStateId == b.Id && player.Runner.FixtureValues[0].Values[0] == 100, "resume finishes transition");
        player.Stop(); Check(player.State == OfflinePlayerState.Stopped && player.Runner.CurrentStateId == a.Id && player.Runner.CurrentVisit == 1, "stop resets state and visits");
        player.Start(); Check(player.Runner.CurrentStateId == a.Id, "restart begins at starting state");
        player.Stop();
        Console.WriteLine("PASS: offline player lifecycle, manual trigger, pause, resume and reset.");
    }
    private static void Reject(Action action) { try { action(); } catch (InvalidOperationException) { return; } throw new InvalidOperationException("Invalid player command accepted."); }
    private static void Check(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
}
