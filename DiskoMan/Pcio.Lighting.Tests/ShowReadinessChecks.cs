using Pcio.Lighting.Core.Domain;
using Pcio.Lighting.Engine.Services;

internal static class ShowReadinessChecks
{
    public static void Run()
    {
        var profile = new FixtureProfile("profile", "family", "maker", "lamp", "mode",
            [new DmxChannelDefinition(0, "Red", ""), new DmxChannelDefinition(1, "Effect", "") { Maximum = 200 }], redOffset: 0);
        var live = new FixtureInstance("lamp", "Lamp", profile, 1);
        ShowState MakeState(string name, int red, int effect) => ShowState.CopyScene(new LightingScene
        {
            Name = name, Fixtures = [new FixtureSceneState { Id = "lamp", ProfileId = profile.Id, StartAddress = 1, Values = [red, effect] }]
        });
        var a = MakeState("A", 0, 0); var b = MakeState("B", 100, 100);
        var edge = ShowTransitionBuilder.Create(a, b, 1, [profile]);
        var show = new LightingShow { Name = "Show", StartStateId = a.Id, States = [a, b], Transitions = [edge] };
        var result = ShowReadiness.Analyze(show, [profile], [live]);
        Check(result.All(issue => issue.Severity == ShowIssueSeverity.Warning) && result.Any(issue => issue.StateId == a.Id && issue.Message.Contains("physical behavior")), "normal rig has physical behavior warning only");
        var redOnly = new FixtureProfile("rgb", "family", "maker", "lamp", "mode", [new DmxChannelDefinition(0, "Red", "")], redOffset: 0);
        var cleanState = ShowState.CopyScene(new LightingScene { Name = "clean", Fixtures = [new FixtureSceneState { Id = "one", ProfileId = "rgb", StartAddress = 2, Values = [0] }] });
        var clean = new LightingShow { Name = "clean", StartStateId = cleanState.Id, States = [cleanState] };
        Check(ShowReadiness.Analyze(clean, [redOnly], [new FixtureInstance("one", "one", redOnly, 2)]).Count == 0, "clean report");
        result = ShowReadiness.Analyze(show, [], []);
        Check(result.Any(issue => issue.StateId == a.Id && issue.Message.Contains("missing from the current rig")) && result.Any(issue => issue.StateId == b.Id && issue.Message.Contains("unavailable")), "missing fixtures and profiles reported independently");
        var alternate = new FixtureProfile("other", "family", "maker", "lamp", "mode", [new DmxChannelDefinition(0, "Other", "")]);
        result = ShowReadiness.Analyze(show, [profile, alternate], [new FixtureInstance("lamp", "Lamp", alternate, 5), new FixtureInstance("extra", "Extra", alternate, 30)]);
        Check(result.Any(issue => issue.Message.Contains("differs from live profile")) && result.Any(issue => issue.Message.Contains("differs from live address")) && result.Any(issue => issue.Message.Contains("does not include live fixture")), "profile, address and extra fixture diagnostics");
        a.Scene.Fixtures[0].Values[1] = 201;
        result = ShowReadiness.Analyze(show, [profile], [live]);
        Check(result.Any(issue => issue.StateId == a.Id && issue.Message.Contains("outside profile limits")), "invalid values identified by state");
        a.Scene.Fixtures[0].Values[1] = 0;
        edge.Channels[0].To = 90; edge.Channels.RemoveAt(1);
        edge.MinimumVisit = 2; edge.MaximumVisit = 5;
        result = ShowReadiness.Analyze(show, [profile], [live]);
        Check(result.Any(issue => issue.TransitionId == edge.Id && issue.Message.Contains("uses 0 → 90")) && result.Any(issue => issue.TransitionId == edge.Id && issue.Message.Contains("not in the transition")) && result.Any(issue => issue.StateId == a.Id && issue.Message.Contains("uncovered visit")), "stale and missing endpoints and branch gaps identified");
        edge.Channels[0].Interpolation = ShowInterpolation.Curve;
        Check(ShowReadiness.Analyze(show, [profile], [live]).Any(issue => issue.TransitionId == edge.Id && issue.Message.Contains("unsupported curve")), "curve rejected");
        edge.Channels[0].Interpolation = ShowInterpolation.Linear;
        edge.DurationSeconds = 0; edge.HoldSeconds = 0;
        var back = ShowTransitionBuilder.Create(b, a, 0, [profile]);
        show.Transitions.Add(back);
        result = ShowReadiness.Analyze(show, [profile], [live]);
        Check(result.Count(issue => issue.Message.Contains("zero-time cycle")) == 2 && result.Any(issue => issue.TransitionId == back.Id), "all cycle transitions identified");
        var c = MakeState("C", 0, 0); show.States.Add(c);
        var outgoing = ShowTransitionBuilder.Create(b, c, 0, [profile]); outgoing.MinimumVisit = 2;
        back.MinimumVisit = 1; back.MaximumVisit = 1; show.Transitions.Add(outgoing);
        result = ShowReadiness.Analyze(show, [profile], [live]);
        Check(result.Count(issue => issue.Message.Contains("zero-time cycle")) == 2 && !result.Any(issue => issue.TransitionId == outgoing.Id && issue.Message.Contains("zero-time cycle")), "edges leading out of a cycle are not incorrectly marked");
        show.Transitions.Remove(outgoing); show.States.Remove(c); back.MinimumVisit = null; back.MaximumVisit = null;
        back.Trigger = ShowTrigger.Manual;
        Check(!ShowReadiness.Analyze(show, [profile], [live]).Any(issue => issue.Message.Contains("zero-time cycle")), "manual loop is not automatic cycle");
        show.StartStateId = null;
        Check(ShowReadiness.Analyze(show, [profile], [live]).Any(issue => issue.Message.Contains("No starting state")), "missing starting state reported");
        show.StartStateId = a.Id;
        var overlapping = ShowTransitionBuilder.Create(a, b, 1, [profile]); overlapping.MinimumVisit = 3;
        show.Transitions.Add(overlapping);
        Check(ShowReadiness.Analyze(show, [profile], [live]).Any(issue => issue.Severity == ShowIssueSeverity.Error && issue.Message.Contains("overlap")), "invalid branch structure reported");
        Console.WriteLine("PASS: show readiness profile, patch, transition, branch, cycle and safety diagnostics.");
    }
    private static void Check(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
}
