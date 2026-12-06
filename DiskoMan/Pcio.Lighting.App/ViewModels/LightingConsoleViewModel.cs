using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using Pcio.Lighting.Core.Domain;
using Pcio.Lighting.Engine.Services;
using Pcio.Lighting.Enttec;
using Pcio.Lighting.Infrastructure.Persistence;

namespace Pcio.Lighting.App.ViewModels;

public sealed class LightingConsoleViewModel : ObservableModel
{
    private FixtureInstance? _selectedFixture;
    private FixtureProfile? _selectedProfile;
    private LightingScene? _selectedScene;
    private string _sceneName = string.Empty;
    private string _addressText = string.Empty;
    private string _statusMessage = "Ready · simulated output only; no hardware connection is active.";
    private string _deviceStatus = "Select refresh to scan for FTDI devices.";
    private string _outputStatus = "SIMULATOR ONLINE";
    private bool _canRefreshDevices = true;
    private int _masterDimmer = 255;
    private long _frameCount;

    public LightingConsoleViewModel(DmxOutputCoordinator? engine = null)
    {
        Engine = engine ?? new DmxOutputCoordinator();
        Engine.StateChanged += Engine_StateChanged;
        ProfileOptions = [];
        Scenes = [];
        Devices = [];
        SelectedFixture = Engine.Fixtures[0];
        LoadScenes();
    }

    public DmxOutputCoordinator Engine { get; }
    public ObservableCollection<FixtureProfile> ProfileOptions { get; }
    public ObservableCollection<LightingScene> Scenes { get; }
    public ObservableCollection<FtdiDeviceInfo> Devices { get; }
    public string DeviceStatus { get => _deviceStatus; private set => SetProperty(ref _deviceStatus, value); }
    public string OutputStatus { get => _outputStatus; private set => SetProperty(ref _outputStatus, value); }
    public bool CanRefreshDevices { get => _canRefreshDevices; private set => SetProperty(ref _canRefreshDevices, value); }

    public FixtureInstance? SelectedFixture
    {
        get => _selectedFixture;
        set
        {
            if (SetProperty(ref _selectedFixture, value))
            {
                _selectedProfile = value?.Profile;
                OnPropertyChanged(nameof(SelectedProfile));
                AddressText = value?.StartAddress.ToString() ?? string.Empty;
                RefreshProfileOptions();
            }
        }
    }

    public FixtureProfile? SelectedProfile
    {
        get => _selectedProfile;
        set
        {
            if (value is null || SelectedFixture is null || value == SelectedFixture.Profile)
            {
                return;
            }

            if (Engine.TrySetProfile(SelectedFixture, value, out var error))
            {
                _selectedProfile = value;
                OnPropertyChanged();
                RefreshProfileOptions();
                StatusMessage = $"{SelectedFixture.Name} · {value.Mode} profile selected.";
            }
            else
            {
                _selectedProfile = SelectedFixture.Profile;
                OnPropertyChanged();
                StatusMessage = error;
            }
        }
    }

    public LightingScene? SelectedScene
    {
        get => _selectedScene;
        set
        {
            if (SetProperty(ref _selectedScene, value))
            {
                OnPropertyChanged(nameof(HasSelectedScene));
            }
        }
    }

    public bool HasSelectedScene => SelectedScene is not null;

    public string SceneName
    {
        get => _sceneName;
        set => SetProperty(ref _sceneName, value);
    }

    public string AddressText
    {
        get => _addressText;
        set => SetProperty(ref _addressText, value);
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public int MasterDimmer
    {
        get => _masterDimmer;
        set
        {
            var clamped = Math.Clamp(value, 0, 255);
            if (SetProperty(ref _masterDimmer, clamped))
            {
                OnPropertyChanged(nameof(MasterDimmerPercent));
                Engine.SetMasterDimmer(clamped);
            }
        }
    }

    public string MasterDimmerPercent => $"{MasterDimmer / 255d:P0}";
    public long FrameCount
    {
        get => _frameCount;
        private set
        {
            if (SetProperty(ref _frameCount, value))
            {
                OnPropertyChanged(nameof(FrameStatus));
            }
        }
    }

    public string FrameStatus => $"SIMULATED DMX · {FrameCount} FRAMES";
    public string LightingSummary => "LIGHTING SCENE · LIVE\n\n" + string.Join("\n\n", Engine.Fixtures.Select(fixture => $"{fixture.Name}\n{fixture.Summary}"));
    public string PatchSummary => $"PARs {Engine.Fixtures[0].AddressRange} · {Engine.Fixtures[1].AddressRange}\nTMH {Engine.Fixtures[2].AddressRange} · Tetra {Engine.Fixtures[3].AddressRange}\n{Engine.Fixtures.Sum(fixture => fixture.ChannelCount)} slots in use";

    public void UpdateFrameStatus(long frameCount, Exception? error)
    {
        FrameCount = frameCount;
        if (error is not null && OutputStatus != "SIMULATOR STOPPED")
        {
            OutputStatus = "SIMULATOR STOPPED";
            StatusMessage = $"Simulated output stopped: {error.Message}";
        }
    }

    public async Task RefreshDevicesAsync()
    {
        if (!CanRefreshDevices) return;
        CanRefreshDevices = false;
        DeviceStatus = "Scanning FTDI devices...";
        Devices.Clear();
        try
        {
            var devices = await Task.Run(FtdiDeviceDiscovery.GetDevices);
            foreach (var device in devices) Devices.Add(device);
            DeviceStatus = $"{devices.Count} FTDI device(s) found. Verify the adapter identity before using it.";
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException or InvalidOperationException)
        {
            DeviceStatus = $"FTDI discovery failed: {exception.Message}";
        }
        finally
        {
            CanRefreshDevices = true;
        }
    }

    public void CommitAddress(string text)
    {
        if (SelectedFixture is null)
        {
            return;
        }

        if (!int.TryParse(text, out var address))
        {
            AddressText = SelectedFixture.StartAddress.ToString();
            StatusMessage = "Enter a numeric DMX start address from 1 to 512.";
            return;
        }

        if (Engine.TrySetAddress(SelectedFixture, address, out var error))
        {
            AddressText = SelectedFixture.StartAddress.ToString();
            StatusMessage = $"{SelectedFixture.Name} patched at {SelectedFixture.AddressRange}.";
        }
        else
        {
            AddressText = SelectedFixture.StartAddress.ToString();
            StatusMessage = error;
        }
    }

    public void Blackout()
    {
        Engine.Blackout();
        MasterDimmer = 0;
        StatusMessage = "Blackout applied using each fixture profile's supported output controls.";
    }

    public void CopySummaryFailed(string message) => StatusMessage = $"Could not access the clipboard: {message}";
    public void CopySummarySucceeded() => StatusMessage = "Lighting summary copied to clipboard.";

    public void SaveScene()
    {
        var name = SceneName.Trim();
        if (name.Length == 0)
        {
            StatusMessage = "Enter a name before saving the scene.";
            return;
        }

        try
        {
            var scene = Engine.CreateScene(name);
            SceneRepository.Save(scene);
            var existing = Scenes.FirstOrDefault(item => string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase));
            if (existing is not null)
            {
                Scenes[Scenes.IndexOf(existing)] = scene;
            }
            else
            {
                Scenes.Add(scene);
            }

            SelectedScene = scene;
            StatusMessage = $"Scene '{name}' saved.";
        }
        catch (IOException exception)
        {
            StatusMessage = $"Could not save scene: {exception.Message}";
        }
        catch (UnauthorizedAccessException exception)
        {
            StatusMessage = $"Could not save scene: {exception.Message}";
        }
        catch (JsonException exception)
        {
            StatusMessage = $"Could not serialize scene: {exception.Message}";
        }
    }

    public void RecallScene()
    {
        if (SelectedScene is null)
        {
            return;
        }

        if (!Engine.TryRecallScene(SelectedScene, out var error))
        {
            StatusMessage = error;
            return;
        }

        _selectedProfile = SelectedFixture?.Profile;
        OnPropertyChanged(nameof(SelectedProfile));
        RefreshProfileOptions();
        AddressText = SelectedFixture?.StartAddress.ToString() ?? string.Empty;
        StatusMessage = $"Scene '{SelectedScene.Name}' recalled.";
    }

    private void RefreshProfileOptions()
    {
        ProfileOptions.Clear();
        if (SelectedFixture is null)
        {
            return;
        }

        foreach (var profile in Engine.Profiles.Where(profile => profile.Family == SelectedFixture.Profile.Family))
        {
            ProfileOptions.Add(profile);
        }
    }

    private void LoadScenes()
    {
        try
        {
            foreach (var scene in SceneRepository.LoadAll())
            {
                Scenes.Add(scene);
            }

            StatusMessage = Scenes.Count == 0
                ? "Ready · simulated output only; no hardware connection is active."
                : $"Loaded {Scenes.Count} saved scene(s) · simulated output only.";
        }
        catch (IOException exception)
        {
            StatusMessage = $"Could not load saved scenes: {exception.Message}";
        }
        catch (UnauthorizedAccessException exception)
        {
            StatusMessage = $"Could not load saved scenes: {exception.Message}";
        }
        catch (JsonException exception)
        {
            StatusMessage = $"A saved scene could not be read: {exception.Message}";
        }
    }

    private void Engine_StateChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(LightingSummary));
        OnPropertyChanged(nameof(PatchSummary));
    }
}
