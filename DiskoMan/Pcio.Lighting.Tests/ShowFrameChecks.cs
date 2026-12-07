using System.IO;
using Pcio.Lighting.Core.Domain;
using Pcio.Lighting.Engine.Services;

internal static class ShowFrameChecks
{
    public static void Run()
    {
        var profile = new FixtureProfile("rgb", "test", "test", "test", "mode", [new DmxChannelDefinition(0, "Red", "")], redOffset: 0);
        var rig = new[] { new FixtureInstance("first", "First", profile, 2), new FixtureInstance("last", "Last", profile, 512) };
        FixtureSceneState Fixture(string id, int address, int value) => new() { Id = id, ProfileId = profile.Id, StartAddress = address, Values = [value] };
        ShowState State(string name, int first, int last) => ShowState.CopyScene(new LightingScene { Name = name, Fixtures = [Fixture("first", 2, first), Fixture("last", 512, last)] });
        var start = State("start", 0, 10); var end = State("end", 100, 200);
        var transition = ShowTransitionBuilder.Create(start, end, 2, [profile]); transition.Trigger = ShowTrigger.Manual;
        var show = new LightingShow { Name = "test", StartStateId = start.Id, States = [start, end], Transitions = [transition] };
        var player = new OfflineShowPlayer(show, [profile]);
        var composer = new ShowFrameComposer(rig);
        var initial = composer.ComposeRawFrame(player.Runner.FixtureValues);
        Check(initial.Length == 512 && initial[0] == 0 && initial[1] == 0 && initial[511] == 10 && initial.Skip(2).Take(509).All(value => value == 0), "complete universe and address mapping");
        var output = new SimulatedDmxOutput();
        using (var worker = new DmxFrameService(output, initial))
        {
            Check(SpinWait.SpinUntil(() => output.LastFrame[511] == 10, 3000), "initial frame reaches simulated output");
            player.Start(); Check(player.TriggerManual(), "manual transition starts"); player.Advance(1);
            var frame = composer.ComposeRawFrame(player.Runner.FixtureValues);
            Check(frame[1] == 50 && frame[511] == 105, "interpolated values compose together");
            worker.PublishFrame(frame); Array.Fill(frame, (byte)255);
            Check(SpinWait.SpinUntil(() => output.LastFrame[1] == 50 && output.LastFrame[511] == 105, 3000), "simulated output receives immutable complete frame");
            player.Pause();
            Check(composer.ComposeRawFrame(player.Runner.FixtureValues)[1] == 50, "pause preserves frame values");
            player.Resume(); player.Advance(1);
            Check(composer.ComposeRawFrame(player.Runner.FixtureValues)[511] == 200, "transition destination frame");
            player.Stop();
            Check(composer.ComposeRawFrame(player.Runner.FixtureValues)[511] == 10, "stop resets preview values without publishing");
        }
        Reject(() => composer.ComposeRawFrame([Fixture("first", 2, 1)]));
        Reject(() => composer.ComposeRawFrame([Fixture("first", 3, 1), Fixture("last", 512, 1)]));
        Reject(() => composer.ComposeRawFrame([new FixtureSceneState { Id = "first", ProfileId = "other", StartAddress = 2, Values = [1] }, Fixture("last", 512, 1)]));
        Reject(() => composer.ComposeRawFrame([new FixtureSceneState { Id = "first", ProfileId = profile.Id, StartAddress = 2, Values = [] }, Fixture("last", 512, 1)]));
        Reject(() => composer.ComposeRawFrame([Fixture("first", 2, 1), Fixture("last", 512, 256)]));
        Reject(() => composer.ComposeRawFrame([Fixture("first", 2, 1), Fixture("first", 2, 1)]));
        Reject(() => composer.ComposeRawFrame([Fixture("unknown", 2, 1), Fixture("last", 512, 1)]));
        Reject(() => new ShowFrameComposer([rig[0], new FixtureInstance("overlap", "Overlap", profile, 2)]));
        Reject(() => new ShowFrameComposer([rig[0], new FixtureInstance("first", "Duplicate", profile, 3)]));
        Reject(() => new ShowFrameComposer([new FixtureInstance("outside", "Outside", profile, 513)]));
        Console.WriteLine("PASS: strict show frame composition and simulated output publication.");
    }

    private static void Reject(Action action) { try { action(); } catch (InvalidDataException) { return; } throw new InvalidOperationException("Invalid frame data accepted."); }
    private static void Check(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
}
