using System.Windows.Input;
using DuoListen.Audio;

namespace DuoListen.ViewModels;

public enum DeviceStatus { Idle, Playing, Error, Offline, Busy }

public sealed class DeviceViewModel : ObservableObject
{
    private AudioDeviceInfo _info;
    private bool _isEnabled;
    private int _volume = 100;
    private int _delayMs;
    private double _level;
    private string _statusText = "Ready";
    private DeviceStatus _status = DeviceStatus.Idle;
    private string _formatText = "";

    public DeviceViewModel(AudioDeviceInfo info, DeviceSettings settings)
    {
        _info = info;
        _isEnabled = settings.Enabled;
        _volume = settings.Volume;
        _delayMs = settings.DelayMs;
        if (!info.IsConnected) SetOffline();
    }

    public string Id => _info.Id;
    public string Name => _info.Name;
    public string EndpointName => _info.EndpointName;
    public bool IsBluetooth => _info.IsBluetooth;
    public bool IsHandsFree => _info.IsHandsFree;
    public bool IsConnected => _info.IsConnected;
    public bool IsDefault => _info.IsDefault;

    /// <summary>Set by MainViewModel; the live output pipeline for this device, if any.</summary>
    public OutputChannel? Channel { get; set; }

    public event Action<DeviceViewModel>? EnabledChanged;
    public event Action<DeviceViewModel>? SettingsChanged;

    public bool IsEnabled
    {
        get => _isEnabled;
        set { if (Set(ref _isEnabled, value)) { EnabledChanged?.Invoke(this); SettingsChanged?.Invoke(this); } }
    }

    public int Volume
    {
        get => _volume;
        set
        {
            if (!Set(ref _volume, Math.Clamp(value, 0, 150))) return;
            if (Channel is not null) Channel.Volume = value / 100f;
            SettingsChanged?.Invoke(this);
        }
    }

    public int DelayMs
    {
        get => _delayMs;
        set
        {
            if (!Set(ref _delayMs, Math.Clamp(value, 0, 800))) return;
            if (Channel is not null) Channel.DelayMs = value;
            SettingsChanged?.Invoke(this);
        }
    }

    public double Level { get => _level; set => Set(ref _level, value); }
    public string StatusText { get => _statusText; private set => Set(ref _statusText, value); }
    public DeviceStatus Status { get => _status; private set => Set(ref _status, value); }
    public string FormatText { get => _formatText; private set => Set(ref _formatText, value); }

    public ICommand? ConnectCommand { get; set; }
    public ICommand? DisconnectCommand { get; set; }
    public ICommand? TestCommand { get; set; }
    public ICommand? NudgeDelayCommand { get; set; }

    public void Update(AudioDeviceInfo info)
    {
        var old = _info;
        _info = info;
        if (old == info) return;
        Raise(nameof(Name)); Raise(nameof(EndpointName)); Raise(nameof(IsBluetooth));
        Raise(nameof(IsHandsFree)); Raise(nameof(IsConnected)); Raise(nameof(IsDefault));
        if (!info.IsConnected) SetOffline();
        else if (Status == DeviceStatus.Offline) SetIdle();
    }

    public void SetIdle(string text = "Ready")
    {
        Status = DeviceStatus.Idle; StatusText = text; FormatText = ""; Level = 0;
    }

    public void SetPlaying(string format)
    {
        Status = DeviceStatus.Playing; StatusText = "Listening"; FormatText = format;
    }

    public void SetError(string text) { Status = DeviceStatus.Error; StatusText = text; Level = 0; }
    public void SetBusy(string text) { Status = DeviceStatus.Busy; StatusText = text; }
    public void SetOffline() { Status = DeviceStatus.Offline; StatusText = "Not connected to this PC"; FormatText = ""; Level = 0; }

    public DeviceSettings ToSettings() => new() { Enabled = IsEnabled, Volume = Volume, DelayMs = DelayMs };
}
