using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using Pcio.Lighting.Core.Domain;
using Pcio.Lighting.Engine.Services;
using Pcio.Lighting.Infrastructure.Persistence;
using Pcio.Lighting.App.ViewModels;

internal static class FixtureProfileChecks
{
    public static void Run()
    {
        var profiles = BuiltInFixtureProfiles.Create();
        Check(profiles.Count == 5, "built-in JSON profile count");
        foreach (var profile in profiles)
        {
            var json = FixtureProfileJson.Serialize(profile);
            Check(FixtureProfileJson.Serialize(FixtureProfileJson.Deserialize(json)) == json, "lossless JSON round trip");
        }
        var par = profiles.Single(profile => profile.Id == "qtx-par-100-seven-channel");
        var jsonNode = JsonNode.Parse(FixtureProfileJson.Serialize(par))!.AsObject();
        foreach (var mutation in new Action<JsonObject>[]
        {
            root => root["version"] = 2,
            root => root.Remove("id"),
            root => root["id"] = " ",
            root => root["channelCount"] = 513,
            root => root["channelCount"] = 0,
            root => root["channels"] = null,
            root => root["channels"]![0] = null,
            root => root["channels"]![1]!["offset"] = 0,
            root => root["channels"]![0]!["defaultValue"] = 256,
            root => root["channels"]![0]!["minimum"] = -1,
            root => root["channels"]![0]!["maximum"] = 256,
            root => root["channels"]![0]!["fineOffset"] = 5,
            root => root["channels"]![0]!["name"] = null,
            root => root["channels"]![4]!["ranges"] = null,
            root => root["channels"]![4]!["ranges"]![1]!["minimum"] = 0,
            root => root["channels"]![4]!["ranges"]![0]!["maximum"] = 300,
            root => root["redOffset"] = 400,
            root => root["blueOffset"] = null,
            root => root["redOffset"] = root["greenOffset"]!.DeepClone(),
            root => root["unexpected"] = true
        })
        {
            var copy = jsonNode.DeepClone().AsObject(); mutation(copy);
            Reject(() => FixtureProfileJson.Deserialize(copy.ToJsonString()));
        }
        Reject(() => FixtureProfileJson.Deserialize("{broken"));
        Reject(() => FixtureProfileJson.Deserialize("{\"version\":1,\"version\":2}"));
        var movingHead = profiles.Single(profile => profile.Mode == "11-channel" && profile.Family == "Eurolite TMH-13");
        Check(movingHead.Channels[0].FineOffset == 1 && movingHead.Channels[2].FineOffset == 3, "coarse/fine relationships");
        var engine = new DmxOutputCoordinator();
        engine.Fixtures[2].Channels[0].Value = 0x12;
        engine.Fixtures[2].Channels[1].Value = 0x34;
        Check(engine.SnapshotUniverse()[14] == 0x12 && engine.SnapshotUniverse()[15] == 0x34, "16-bit coarse/fine slot order");
        var left = engine.Fixtures[0];
        Check(engine.TrySetAddress(left, 506, out _) && left.EndAddress == 512, "last valid seven-channel address");
        Check(!engine.TrySetAddress(left, 507, out _) && !engine.TrySetAddress(left, 0, out _), "universe boundaries");
        Check(!engine.TrySetAddress(left, 8, out _), "overlap rejected");

        var directory = Path.Combine(Path.GetTempPath(), "PcioProfile-check-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        var repository = new FixtureProfileRepository(Path.Combine(directory, "Profiles"));
        var file = Path.Combine(directory, "custom.json");
        var custom = jsonNode.DeepClone().AsObject();
        custom["id"] = "verified-par-test-mode"; custom["mode"] = "Verified test mode";
        custom["channels"]![0]!["defaultValue"] = 12;
        custom["channels"]![0]!["maximum"] = 200;
        try
        {
            File.WriteAllText(file, custom.ToJsonString());
            var imported = repository.Import(file);
            Check(repository.LoadAll().Count == 6, "custom profile persisted");
            Reject(() => repository.Import(file));
            var export = Path.Combine(directory, "export.json");
            repository.Export(imported, export);
            Check(FixtureProfileJson.Serialize(FixtureProfileJson.Deserialize(File.ReadAllText(export))) == FixtureProfileJson.Serialize(imported), "import/export equivalence");
            var customEngine = new DmxOutputCoordinator(profiles: repository.LoadAll());
            Check(customEngine.TrySetProfile(customEngine.Fixtures[0], customEngine.Profiles.Single(profile => profile.Id == imported.Id), out _), "imported profile selection");
            Check(customEngine.Fixtures[0].Channels[0].Value == 12 && customEngine.SnapshotUniverse()[0] == 12, "profile defaults mapped");
            customEngine.Fixtures[0].Channels[0].Value = 255;
            Check(customEngine.Fixtures[0].Channels[0].Value == 200, "profile maximum honored");
            customEngine.Blackout();
            Check(customEngine.SnapshotUniverse()[3] == 0, "imported dimmer blackout");
            var settings = new SettingsRepository(Path.Combine(directory, "settings.json"));
            var configured = new LightingConsoleViewModel(settingsRepository: settings, profileRepository: repository);
            configured.SelectedProfile = configured.ProfileOptions.Single(profile => profile.Id == imported.Id);
            var restarted = new LightingConsoleViewModel(settingsRepository: settings, profileRepository: repository);
            Check(restarted.SelectedProfile!.Id == imported.Id && restarted.Engine.Fixtures[0].Channels[0].Value == 12, "custom mode restores with defaults on restart");
            var previousCount = configured.Engine.Profiles.Count;
            Check(!configured.ImportProfile(export), "duplicate import returns warning outcome");
            Check(configured.StatusMessage.Contains("Profile already found") && configured.StatusMessage.Contains("Nothing changed"), "duplicate exported profile notification");
            Check(configured.Engine.Profiles.Count == previousCount && repository.LoadAll().Count == previousCount
                && configured.SelectedProfile!.Id == imported.Id, "duplicate import preserves library and selection");
            Check(configured.ExportSelectedProfile(export), "export returns informational outcome");
            var another = custom.DeepClone().AsObject();
            another["id"] = "verified-par-popup-mode";
            another["mode"] = "Verified popup mode";
            File.WriteAllText(file, another.ToJsonString());
            Check(configured.ImportProfile(file), "new import returns informational outcome");
            File.WriteAllText(file, "{broken");
            Check(!configured.ImportProfile(file) && configured.StatusMessage.Contains("Could not import profile"), "invalid import returns warning outcome");
            Check(!configured.ExportSelectedProfile(directory) && configured.StatusMessage.Contains("Could not export profile"), "failed export returns warning outcome");
            configured.Output.ShutdownAsync().GetAwaiter().GetResult();
            restarted.Output.ShutdownAsync().GetAwaiter().GetResult();
            var broken = Path.Combine(repository.DirectoryPath, "broken.json");
            File.WriteAllText(broken, "{broken");
            Reject(() => repository.LoadAll());
            var vm = new LightingConsoleViewModel(settingsRepository: new SettingsRepository(Path.Combine(directory, "settings.json")), profileRepository: repository);
            Check(vm.StatusMessage.Contains("Could not load custom profiles") && !vm.Output.ReconnectOnStartup, "custom library error is visible and disables startup USB");
            vm.Output.ShutdownAsync().GetAwaiter().GetResult();
            File.Delete(broken);
        }
        finally
        {
            foreach (var path in Directory.EnumerateFiles(repository.DirectoryPath)) File.Delete(path);
            Directory.Delete(repository.DirectoryPath);
            foreach (var path in Directory.EnumerateFiles(directory)) File.Delete(path);
            Directory.Delete(directory);
        }
        Console.WriteLine("PASS: JSON profiles, validation, import/export, defaults, boundaries, coarse/fine mapping and profile failure notification.");
    }

    private static void Check(bool valid, string message)
    {
        if (!valid) throw new InvalidOperationException(message);
    }
    private static void Reject(Action action)
    {
        try { action(); }
        catch (JsonException) { return; }
        throw new InvalidOperationException("Invalid profile was accepted.");
    }
}
