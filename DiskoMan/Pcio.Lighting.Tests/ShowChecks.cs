using System.IO;
using Pcio.Lighting.Core.Domain;
using Pcio.Lighting.Engine.Services;
using Pcio.Lighting.Infrastructure.Persistence;

internal static class ShowChecks
{
    public static void Run()
    {
        var engine = new DmxOutputCoordinator();
        engine.Fixtures[0].Channels[0].Value = 42;
        var original = engine.SnapshotUniverse();
        var master = engine.MasterDimmer;
        var scene = engine.CreateScene("Original");
        var a = ShowState.CopyScene(scene, 12, 34);
        var b = ShowState.CopyScene(scene, 200, 300);
        a.Name = "First";
        b.Name = "Second";
        a.Scene.Fixtures[0].Values[0] = 123;
        Check(scene.Fixtures[0].Values[0] == 42 && b.Scene.Fixtures[0].Values[0] == 42, "show states own independent scene copies");
        Check(engine.SnapshotUniverse().SequenceEqual(original) && engine.MasterDimmer == master, "editing snapshots does not alter live output");
        var show = new LightingShow { Name = "A / safe show", States = [a, b], StartStateId = a.Id };
        var edge = new ShowTransition { SourceStateId = a.Id, DestinationStateId = b.Id, Title = "Fade", DurationSeconds = 5,
            Channels = [new ShowChannelChange { FixtureId = a.Scene.Fixtures[0].Id, ProfileId = a.Scene.Fixtures[0].ProfileId, Offset = 0, From = 123, To = 42, Interpolation = ShowInterpolation.Linear }] };
        show.Transitions.Add(edge);
        var directory = Path.Combine(Path.GetTempPath(), "PcioShows-" + Guid.NewGuid().ToString("N"));
        var repository = new ShowRepository(directory);
        try
        {
            repository.Save(show);
            var loaded = repository.Load(show.Id);
            Check(loaded.Name == show.Name && loaded.States.Count == 2 && loaded.States[0].X == 12 && loaded.Transitions[0].Channels[0].Interpolation == ShowInterpolation.Linear, "show JSON round trip");
            Check(repository.LoadAll().Count == 1 && Directory.GetFiles(directory).Length == 1, "ID filename and atomic save cleanup");
            loaded.Name = "Renamed";
            repository.Save(loaded);
            Check(repository.Load(show.Id).Name == "Renamed", "rename persists under stable ID");
            loaded.Transitions.Add(new ShowTransition { SourceStateId = a.Id, DestinationStateId = b.Id, Title = "Other" });
            Reject(() => repository.Save(loaded));
            loaded.Transitions[0].MinimumVisit = 1; loaded.Transitions[0].MaximumVisit = 2;
            loaded.Transitions[1].MinimumVisit = 2;
            Reject(() => repository.Save(loaded));
            loaded.Transitions[1].MinimumVisit = 3;
            repository.Save(loaded);
            loaded.Transitions[1].DestinationStateId = Guid.NewGuid();
            Reject(() => repository.Save(loaded));
            Check(repository.Load(show.Id).Transitions[1].DestinationStateId == b.Id, "invalid save does not replace valid file");
            var path = Path.Combine(directory, show.Id + ".json");
            var validJson = File.ReadAllText(path);
            var missing = System.Text.Json.Nodes.JsonNode.Parse(validJson)!.AsObject();
            missing.Remove("Version");
            File.WriteAllText(path, missing.ToJsonString());
            Reject(() => repository.LoadAll());
            File.WriteAllText(path, validJson.Replace("\"Version\": 1,", "\"Version\": 1, \"Version\": 1,"));
            Reject(() => repository.LoadAll());
            File.WriteAllText(path, "{broken");
            Reject(() => repository.LoadAll());
            repository.Delete(show.Id);
            Check(repository.LoadAll().Count == 0, "show deletion");
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                foreach (var file in Directory.EnumerateFiles(directory)) File.Delete(file);
                Directory.Delete(directory);
            }
        }
        Console.WriteLine("PASS: show snapshot isolation, versioned JSON persistence, validation, conditional branches and failure handling.");
    }

    private static void Reject(Action action)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Invalid show was accepted.");
    }
    private static void Check(bool valid, string message)
    {
        if (!valid) throw new InvalidOperationException(message);
    }
}
