using System.IO;
using Pcio.Lighting.Core.Domain;
using Pcio.Lighting.Engine.Services;

internal static class ShowRunnerChecks
{
    public static void Run()
    {
        var profile = new FixtureProfile("test", "test", "test", "test", "mode",
            [new DmxChannelDefinition(0, "Red", ""), new DmxChannelDefinition(1, "Effect", "")], redOffset: 0);
        ShowState State(string name, int red, int effect) => ShowState.CopyScene(new LightingScene
        {
            Name = name, Fixtures = [new FixtureSceneState { Id = "lamp", ProfileId = profile.Id, StartAddress = 1, Values = [red, effect] }]
        });
        var a = State("A", 0, 0); var b = State("B", 100, 200);
        var edge = ShowTransitionBuilder.Create(a, b, 2, [profile]); edge.HoldSeconds = 1;
        var show = new LightingShow { Name = "sim", States = [a, b], StartStateId = a.Id, Transitions = [edge] };
        var runner = new ShowRunner(show, [profile]);
        Check(runner.CurrentStateId == a.Id && runner.CurrentVisit == 1 && runner.AvailableTrigger == ShowTrigger.Timer, "initial state and visit");
        a.Scene.Fixtures[0].Values[0] = 50; edge.DurationSeconds = 99;
        runner.Advance(.5); Check(runner.FixtureValues[0].Values[0] == 0 && runner.ActiveTransitionId is null, "snapshot isolated and timer hold");
        runner.Advance(1.5);
        var values = runner.FixtureValues[0].Values;
        Check(runner.ActiveTransitionId == edge.Id && runner.TransitionProgress == .5 && values[0] == 50 && values[1] == 0, "linear midpoint and discrete hold");
        values[0] = 255; Check(runner.FixtureValues[0].Values[0] == 50, "preview values isolated from caller");
        runner.Advance(1);
        Check(runner.CurrentStateId == b.Id && runner.ActiveTransitionId is null && runner.FixtureValues[0].Values.SequenceEqual(new[] { 100, 200 }), "exact destination and discrete endpoint");
        Check(runner.AvailableTrigger is null && runner.Status.Contains("No eligible"), "terminal state waits");
        runner.Reset(); Check(runner.CurrentStateId == a.Id && runner.CurrentVisit == 1, "reset returns to initial snapshot");
        runner.Advance(3.5); Check(runner.CurrentStateId == b.Id && Math.Abs(runner.ElapsedSeconds - .5) < 1e-9, "large elapsed time carries into destination");

        a.Scene.Fixtures[0].Values[0] = 0; edge.DurationSeconds = 2;
        var back = ShowTransitionBuilder.Create(b, a, 1, [profile]); back.Trigger = ShowTrigger.Manual;
        var loop = ShowTransitionBuilder.Create(a, a, 1, [profile]); loop.MinimumVisit = 1; loop.MaximumVisit = 2;
        edge.MinimumVisit = 3; edge.MaximumVisit = null; edge.HoldSeconds = 0;
        show.Transitions = [loop, edge, back];
        runner = new ShowRunner(show, [profile]);
        runner.Advance(2); Check(runner.CurrentStateId == a.Id && runner.CurrentVisit == 3 && runner.ActiveTransitionId == edge.Id, "visit conditions route third entry to exit");
        runner.Advance(2); Check(runner.CurrentStateId == b.Id && runner.AvailableTrigger == ShowTrigger.Manual, "manual branch waits");
        runner.Advance(20); Check(runner.CurrentStateId == b.Id && runner.TriggerManual(), "manual trigger starts only on request");
        Check(!runner.TriggerManual() && runner.ActiveTransitionId == back.Id, "manual trigger ignored during transition");
        runner.Advance(1); Check(runner.CurrentStateId == a.Id && runner.CurrentVisit == 4, "visits persist through manual transition");
        runner.Reset(); Check(runner.CurrentVisit == 1 && runner.Warnings.Count == 0, "reset clears visits and complete branches produce no warning");
        edge.MinimumVisit = 4;
        var incomplete = new ShowRunner(show, [profile]);
        Check(incomplete.Warnings.Any(warning => warning.Contains("uncovered visit counts")), "incomplete branch coverage is warned");
        incomplete.Advance(3); Check(incomplete.CurrentVisit == 3 && incomplete.AvailableTrigger is null, "uncovered visits wait without selecting an arbitrary branch");
        edge.MinimumVisit = 3;

        var custom = ShowTransitionBuilder.Create(a, b, 1, [profile]); custom.Channels.RemoveAt(0);
        show.Transitions = [custom]; runner = new ShowRunner(show, [profile]);
        Check(runner.Warnings.Count == 1, "missing differences explicitly warned");
        runner.Advance(.5); Check(runner.FixtureValues[0].Values[0] == 0, "unlisted values hold during transition");
        runner.Advance(.5); Check(runner.FixtureValues[0].Values[0] == 100, "unlisted values switch on entry");
        custom.Channels[0].Interpolation = ShowInterpolation.Curve;
        Reject(() => new ShowRunner(show, [profile]));
        custom.Channels[0].Interpolation = ShowInterpolation.StepAtEnd;
        show.StartStateId = null; Reject(() => new ShowRunner(show, [profile])); show.StartStateId = a.Id;
        Reject(() => new ShowRunner(show, []));
        var instant = ShowTransitionBuilder.Create(a, a, 0, [profile]); show.Transitions = [instant];
        Reject(() => new ShowRunner(show, [profile]));
        instant.Trigger = ShowTrigger.Manual; runner = new ShowRunner(show, [profile]);
        Check(runner.TriggerManual() && runner.CurrentVisit == 2, "zero-time manual loop advances exactly once per trigger");
        try { runner.Advance(double.NaN); throw new InvalidOperationException("Invalid elapsed time accepted"); } catch (ArgumentOutOfRangeException) { }
        Console.WriteLine("PASS: isolated show runner timing, counters, manual triggers, interpolation, warnings and zero-time cycle protection.");
    }
    private static void Reject(Action action) { try { action(); } catch (InvalidDataException) { return; } throw new InvalidOperationException("Invalid simulation accepted."); }
    private static void Check(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
}
