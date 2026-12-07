using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using Pcio.Lighting.Core.Domain;
using Pcio.Lighting.Engine.Services;
using Pcio.Lighting.Infrastructure.Persistence;

namespace Pcio.Lighting.App.ViewModels;

public sealed class LightingConsoleViewModel : ObservableModel
{
    private FixtureInstance? _selectedFixture;
    private FixtureProfile? _selectedProfile;
    private LightingScene? _selectedScene;
    private IReadOnlyList<FixtureChannelState> _displayedChannels = [];
    private bool _recallAtFullMaster;
    private string _sceneName = string.Empty;
    private string _addressText = string.Empty;
    private string _statusMessage = "Ready · USB connection controls are in the USB tab.";

    private readonly SettingsRepository _settingsRepository;
    private readonly FixtureProfileRepository _profileRepository;
    private LightingSettings _settings = new();

    public LightingConsoleViewModel(DmxOutputCoordinator? engine = null, SettingsRepository? settingsRepository = null,
        FixtureProfileRepository? profileRepository = null,
        Func<DmxOutputCoordinator, LightingSettings, Action, OutputConnectionViewModel>? outputFactory = null)
    {
        _profileRepository = profileRepository ?? new FixtureProfileRepository();
        string? profileError = null;
        if (engine is null)
        {
            try
            {
                engine = new DmxOutputCoordinator(profiles: _profileRepository.LoadAll());
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
            {
                profileError = exception.Message;
                engine = new DmxOutputCoordinator();
            }
        }
        Engine = engine;
        Controls = new FixtureControlsViewModel(Engine);
        _settingsRepository = settingsRepository ?? new SettingsRepository();
        ProfileOptions = [];
        Scenes = [];
        LoadScenes();
        LoadSettings();
        if (profileError is not null)
        {
            _settings.ReconnectOnStartup = false;
            StatusMessage = $"Could not load custom profiles: {profileError}. Built-in profiles are active; automatic USB connection is disabled.";
        }
        Engine.StateChanged += Engine_StateChanged;
        Output = outputFactory is null ? new OutputConnectionViewModel(Engine, settings: _settings, saveSettings: PersistSettings)
            : outputFactory(Engine, _settings, PersistSettings);
        SelectedFixture = Engine.Fixtures[0];
    }

    private void LoadSettings()
    {
        try
        {
            var settings = _settingsRepository.Load();
            if (settings.Fixtures.Count > 0)
            {
                var patch = new LightingScene
                {
                    Fixtures = settings.Fixtures.Select(saved => new FixtureSceneState
                    {
                        Id = saved.Id,
                        ProfileId = saved.ProfileId,
                        StartAddress = saved.StartAddress,
                        Values = Engine.Profiles.FirstOrDefault(profile => profile.Id == saved.ProfileId)?.Channels.Select(channel => channel.DefaultValue).ToArray() ?? []
                    }).ToList()
                };
                if (!Engine.TryRecallScene(patch, out var error)) throw new InvalidDataException(error);
            }
            _settings = settings;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
        {
            StatusMessage = $"Could not load configuration: {exception.Message}. Default patch is active; automatic connection is disabled.";
            _settings = new LightingSettings();
        }
    }

    private void PersistSettings()
    {
        _settings.Fixtures = Engine.Fixtures.Select(fixture => new FixturePatchSettings
        {
            Id = fixture.Id, ProfileId = fixture.Profile.Id, StartAddress = fixture.StartAddress
        }).ToList();
        try
        {
            _settingsRepository.Save(_settings);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            StatusMessage = $"Could not save configuration: {exception.Message}. Changes will not survive restart.";
        }
    }

    public DmxOutputCoordinator Engine { get; }
    public ObservableCollection<FixtureProfile> ProfileOptions { get; }
    public ObservableCollection<LightingScene> Scenes { get; }
    public OutputConnectionViewModel Output { get; }
    public FixtureControlsViewModel Controls { get; }
    public IReadOnlyList<FixtureChannelState> ChannelControls => SelectedFixture?.Channels
        .OrderBy(channel => channel.Offset == SelectedFixture.Profile.DimmerOffset ? 0 : 1).ThenBy(channel => channel.Offset).ToArray() ?? [];
    public bool HasFixtureReset => SelectedFixture is not null && SelectedFixture.Profile.DimmerOffset is null;

    public bool ResetSelectedFixture()
    {
        if (SelectedFixture is null) return false;
        if (SelectedFixture.Channels.Any(channel => channel.Definition.Minimum > 0))
        {
            StatusMessage = "Cannot reset this fixture to zero: its profile requires nonzero minimum values.";
            return false;
        }
        Engine.SetChannelValues(SelectedFixture, SelectedFixture.Channels.ToDictionary(channel => channel.Offset, _ => 0));
        return true;
    }

    public FixtureInstance? SelectedFixture
    {
        get => _selectedFixture;
        set
        {
            if (SetProperty(ref _selectedFixture, value))
            {
                _selectedProfile = value?.Profile;
                AddressText = value?.StartAddress.ToString() ?? string.Empty;
                RefreshProfileOptions();
                OnPropertyChanged(nameof(SelectedProfile));
                _displayedChannels = ChannelControls;
                OnPropertyChanged(nameof(ChannelControls));
                OnPropertyChanged(nameof(HasFixtureReset));
                Controls.Refresh(value);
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

            if (!Output.CanEditPatch)
            {
                StatusMessage = "Disconnect USB output before changing fixture profiles.";
                OnPropertyChanged();
                return;
            }

            if (Engine.TrySetProfile(SelectedFixture, value, out var error))
            {
                _selectedProfile = value;
                OnPropertyChanged();
                StatusMessage = $"{SelectedFixture.Name} · {value.Mode} profile selected.";
                PersistSettings();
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
        get => Engine.MasterDimmer;
        set
        {
            var clamped = Math.Clamp(value, 0, 255);
            if (clamped != Engine.MasterDimmer)
            {
                Engine.SetMasterDimmer(clamped);
            }
        }
    }

    public string MasterDimmerPercent => $"{MasterDimmer / 255d:P0}";
    public string LightingSummary => "LIGHTING SCENE · LIVE\n\n" + string.Join("\n\n", Engine.Fixtures.Select(fixture => $"{fixture.Name}\n{fixture.Summary}"));
    public string PatchSummary => $"PARs {Engine.Fixtures[0].AddressRange} · {Engine.Fixtures[1].AddressRange}\nTMH {Engine.Fixtures[2].AddressRange} · Tetra {Engine.Fixtures[3].AddressRange}\n{Engine.Fixtures.Sum(fixture => fixture.ChannelCount)} slots in use";

    public void CommitAddress(string text)
    {
        if (!Output.CanEditPatch)
        {
            StatusMessage = "Disconnect USB output before changing the patch.";
            AddressText = SelectedFixture?.StartAddress.ToString() ?? string.Empty;
            return;
        }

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
            PersistSettings();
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

    public bool RecallAtFullMaster
    {
        get => _recallAtFullMaster;
        set => SetProperty(ref _recallAtFullMaster, value);
    }

    public void RecallScene()
    {
        if (SelectedScene is null)
        {
            StatusMessage = "Select a saved scene before recalling it.";
            return;
        }

        if (!Output.CanEditPatch && SelectedScene.Fixtures.Any(saved =>
            !Engine.Fixtures.Any(fixture => fixture.Id == saved.Id && fixture.Profile.Id == saved.ProfileId && fixture.StartAddress == saved.StartAddress)))
        {
            StatusMessage = "This scene changes the patch. Disconnect USB output before recalling it.";
            return;
        }

        if (!Engine.TryRecallScene(SelectedScene, out var error, RecallAtFullMaster))
        {
            StatusMessage = error;
            return;
        }

        _selectedProfile = SelectedFixture?.Profile;
        OnPropertyChanged(nameof(SelectedProfile));
        AddressText = SelectedFixture?.StartAddress.ToString() ?? string.Empty;
        StatusMessage = RecallAtFullMaster
            ? $"Scene '{SelectedScene.Name}' recalled · master set to 100%."
            : $"Scene '{SelectedScene.Name}' recalled · master unchanged at {MasterDimmerPercent}.";
        PersistSettings();
    }

    public bool ImportProfile(string filePath)
    {
        if (!Output.CanEditPatch)
        {
            StatusMessage = "Disconnect USB output before importing profiles.";
            return false;
        }
        try
        {
            var profile = _profileRepository.Import(filePath);
            Engine.Profiles.Add(profile);
            RefreshProfileOptions();
            OnPropertyChanged(nameof(SelectedProfile));
            StatusMessage = $"Imported {profile.DisplayName}. Select its mode only if it matches your physical fixture.";
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            StatusMessage = $"Could not import profile: {exception.Message}";
            return false;
        }
    }

    public bool ExportSelectedProfile(string filePath)
    {
        if (SelectedProfile is null)
        {
            StatusMessage = "Select a fixture profile before exporting.";
            return false;
        }
        try
        {
            _profileRepository.Export(SelectedProfile, filePath);
            StatusMessage = $"Exported {SelectedProfile.DisplayName}.";
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            StatusMessage = $"Could not export profile: {exception.Message}";
            return false;
        }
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
                ? "Ready · USB connection controls are in the USB tab."
                : $"Loaded {Scenes.Count} saved scene(s).";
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
        OnPropertyChanged(nameof(MasterDimmer));
        OnPropertyChanged(nameof(MasterDimmerPercent));
        OnPropertyChanged(nameof(LightingSummary));
        OnPropertyChanged(nameof(PatchSummary));
        if (SelectedFixture is not null && !ChannelControls.SequenceEqual(_displayedChannels))
        {
            _displayedChannels = ChannelControls;
            OnPropertyChanged(nameof(ChannelControls));
            OnPropertyChanged(nameof(HasFixtureReset));
        }
        Controls.Refresh(SelectedFixture);
    }
}
