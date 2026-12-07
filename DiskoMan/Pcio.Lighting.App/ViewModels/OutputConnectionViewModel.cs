using System.Collections.ObjectModel;
using Pcio.Lighting.Core.Abstractions;
using Pcio.Lighting.Core.Domain;
using Pcio.Lighting.Engine.Services;
using Pcio.Lighting.Enttec;

namespace Pcio.Lighting.App.ViewModels;

public sealed class OutputConnectionViewModel : ObservableModel
{
    private readonly DmxOutputCoordinator _engine;
    private readonly Func<string, IDmxOutput> _createHardware;
    private readonly LightingSettings _settings;
    private readonly Action _saveSettings;
    private readonly Func<IReadOnlyList<FtdiDeviceInfo>> _discover;
    private bool _initialized;
    private bool _rememberOnSuccess;
    private bool _connectionRemembered;
    private DmxFrameService _service;
    private FtdiDeviceInfo? _selectedDevice;
    private bool _confirmedAdapter;
    private bool _busy;
    private bool _hardwareSelected;
    private bool _stopped;
    private string _status = "SIMULATOR ONLINE";
    private string _message = "Simulation is active. No USB device is open.";
    private long _frameCount;

    public OutputConnectionViewModel(DmxOutputCoordinator engine, Func<string, IDmxOutput>? createHardware = null,
        LightingSettings? settings = null, Action? saveSettings = null, Func<IReadOnlyList<FtdiDeviceInfo>>? discover = null)
    {
        _engine = engine;
        _settings = settings ?? new LightingSettings();
        _saveSettings = saveSettings ?? (() => { });
        _discover = discover ?? FtdiDeviceDiscovery.GetDevices;
        _createHardware = createHardware ?? (serial => new EnttecOpenDmx(serial));
        _service = new DmxFrameService(new SimulatedDmxOutput(), engine.SnapshotUniverse());
    }

    public bool ReconnectOnStartup
    {
        get => _settings.ReconnectOnStartup;
        set
        {
            if (value && (string.IsNullOrWhiteSpace(_settings.AdapterSerialNumber) || _settings.AdapterDeviceId != 0x04036001))
            {
                Message = "Connect a verified adapter successfully before enabling automatic reconnection.";
                OnPropertyChanged();
                return;
            }
            if (_settings.ReconnectOnStartup == value) return;
            _settings.ReconnectOnStartup = value;
            _rememberOnSuccess = false;
            OnPropertyChanged();
            _saveSettings();
        }
    }

    public async Task InitializeAsync()
    {
        if (_initialized || _stopped) return;
        _initialized = true;
        await RefreshDevicesAsync();
        if (_settings.ReconnectOnStartup && !_stopped)
        {
            if (CanConnect)
            {
                await ConnectAsync();
                _rememberOnSuccess = false;
            }
            else
            {
                Message = $"Automatic connection unavailable for saved adapter '{_settings.AdapterSerialNumber}'. {Message} Simulation is active; no other device will be opened.";
            }
        }
    }

    public ObservableCollection<FtdiDeviceInfo> Devices { get; } = [];
    public FtdiDeviceInfo? SelectedDevice
    {
        get => _selectedDevice;
        set
        {
            if (SetProperty(ref _selectedDevice, value))
            {
                ConfirmedAdapter = false;
                NotifyAvailability();
            }
        }
    }
    public bool ConfirmedAdapter
    {
        get => _confirmedAdapter;
        set { if (SetProperty(ref _confirmedAdapter, value)) NotifyAvailability(); }
    }
    public string Status
    {
        get => _status;
        private set
        {
            if (SetProperty(ref _status, value)) OnPropertyChanged(nameof(StatusColor));
        }
    }
    public string StatusColor => Status is "USB OUTPUT FAILED" or "SIMULATOR STOPPED" ? "#FF9292"
        : Status == "USB CONNECTING" ? "#F2CD78" : "#78D9C3";
    public string Message { get => _message; private set => SetProperty(ref _message, value); }
    public string FrameStatus => $"{(_hardwareSelected ? "USB DMX" : "SIMULATED DMX")} · {_frameCount} FRAMES";
    public bool CanRefresh => !_busy && !_hardwareSelected && !_stopped;
    public bool CanConnect => CanRefresh && ConfirmedAdapter && SelectedDevice is { IsOpen: false, DeviceId: 0x04036001 }
        && !string.IsNullOrWhiteSpace(SelectedDevice.SerialNumber);
    public bool CanDisconnect => !_busy && _hardwareSelected && !_stopped;
    public bool CanEditPatch => !_hardwareSelected && !_busy && !_stopped;
    public bool IsHardwareActive => !_busy && !_stopped && _hardwareSelected && _service.IsRunning && _service.FrameCount > 0;
    public bool IsHardwareConnecting => !_busy && !_stopped && _hardwareSelected && _service.Error is null && _service.FrameCount == 0 && _service.IsRunning;
    public Exception? OutputError => _service.Error;

    public void ReportStartupTimeout()
    {
        if (IsHardwareConnecting) Message = "The adapter did not send a frame within five seconds. Check the USB connection; output may still be starting.";
    }

    private void NotifyAvailability()
    {
        OnPropertyChanged(nameof(CanRefresh));
        OnPropertyChanged(nameof(CanConnect));
        OnPropertyChanged(nameof(CanDisconnect));
        OnPropertyChanged(nameof(CanEditPatch));
    }

    public void RefreshStatus()
    {
        if (_busy || _stopped) return;
        _service.PublishFrame(_engine.SnapshotUniverse());
        _frameCount = _service.FrameCount;
        OnPropertyChanged(nameof(FrameStatus));
        if (_service.Error is { } error)
        {
            Status = _hardwareSelected ? "USB OUTPUT FAILED" : "SIMULATOR STOPPED";
            Message = $"Output stopped: {error.Message}. Blackout delivery cannot be guaranteed. Disconnect, check the adapter, then reconnect explicitly.";
        }
        else if (_hardwareSelected && _frameCount > 0)
        {
            if (Status == "USB CONNECTING") Message = "USB output is active. Check fixture modes and addresses before raising the master.";
            Status = "USB OUTPUT ACTIVE";
            if (!_connectionRemembered && SelectedDevice is { } device)
            {
                _connectionRemembered = true;
                _settings.AdapterSerialNumber = device.SerialNumber;
                _settings.AdapterDeviceId = device.DeviceId;
                if (_rememberOnSuccess) _settings.ReconnectOnStartup = true;
                OnPropertyChanged(nameof(ReconnectOnStartup));
                _saveSettings();
            }
        }
    }

    public async Task RefreshDevicesAsync()
    {
        if (!CanRefresh) return;
        _busy = true;
        NotifyAvailability();
        SelectedDevice = null;
        Devices.Clear();
        Message = "Scanning FTDI devices...";
        try
        {
            var devices = await Task.Run(_discover);
            foreach (var device in devices) Devices.Add(device);
            var remembered = devices.Where(device => device.SerialNumber == _settings.AdapterSerialNumber
                && device.DeviceId == _settings.AdapterDeviceId).ToArray();
            if (remembered.Length == 1)
            {
                SelectedDevice = remembered[0];
                ConfirmedAdapter = true;
            }
            else if (devices.Count == 1)
            {
                SelectedDevice = devices[0];
            }
            Message = $"{devices.Count} FTDI device(s). Select and physically verify your Open DMX adapter; USB identity alone is not proof.";
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException or InvalidOperationException)
        {
            Message = $"FTDI discovery failed: {exception.Message}";
        }
        finally
        {
            _busy = false;
            NotifyAvailability();
        }
    }

    public async Task ConnectAsync()
    {
        if (!CanConnect || SelectedDevice is not { } device)
        {
            Message = "Select an available FT232 adapter with a serial number and confirm its identity first.";
            return;
        }

        _busy = true;
        NotifyAvailability();
        await Task.Run(_service.Dispose);
        _engine.Blackout();
        _hardwareSelected = true;
        _rememberOnSuccess = true;
        _connectionRemembered = false;
        _service = new DmxFrameService(_createHardware(device.SerialNumber), _engine.SnapshotUniverse());
        _frameCount = 0;
        Status = "USB CONNECTING";
        Message = $"Opening {device.Description} ({device.SerialNumber}) in blackout. Raise the master only after checking fixture modes, addresses and safe placement.";
        _busy = false;
        NotifyAvailability();
        OnPropertyChanged(nameof(FrameStatus));
    }

    public async Task DisconnectAsync()
    {
        if (!CanDisconnect) return;
        _busy = true;
        _settings.ReconnectOnStartup = false;
        OnPropertyChanged(nameof(ReconnectOnStartup));
        _saveSettings();
        NotifyAvailability();
        _engine.Blackout();
        var finalFrame = _engine.SnapshotUniverse();
        await Task.Run(() => _service.StopWithFrame(finalFrame));
        var error = _service.Error;
        _hardwareSelected = false;
        ConfirmedAdapter = false;
        _service = new DmxFrameService(new SimulatedDmxOutput(), finalFrame);
        _frameCount = 0;
        Status = "SIMULATOR ONLINE";
        Message = error is null
            ? "USB closed after three profile-defined blackout frames. Simulation is active; refresh devices before reconnecting."
            : $"USB shutdown error: {error.Message}. Blackout delivery is not guaranteed. Simulation is now active; check the adapter before reconnecting.";
        _busy = false;
        NotifyAvailability();
        OnPropertyChanged(nameof(FrameStatus));
    }

    public async Task<string?> ShutdownAsync()
    {
        if (_stopped) return null;
        while (_busy) await Task.Delay(20);
        RefreshStatus();
        _stopped = true;
        NotifyAvailability();
        _engine.Blackout();
        var finalFrame = _engine.SnapshotUniverse();
        await Task.Run(() => _service.StopWithFrame(finalFrame));
        return _service.Error?.Message;
    }
}
