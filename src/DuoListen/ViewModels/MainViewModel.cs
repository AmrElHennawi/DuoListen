using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows.Input;
using System.Windows.Threading;
using DuoListen.Audio;
using NAudio.CoreAudioApi;

namespace DuoListen.ViewModels;

public sealed record SourceOption(string Id, string Name, string EndpointName, bool IsBluetooth, bool IsDefault)
{
    public string DisplayName => IsBluetooth ? Name : EndpointName;
    public string Hint => IsBluetooth ? "Bluetooth · you'll hear it directly" : IsDefault ? "Windows default · best for sync" : "Audio output";
}

public sealed class MainViewModel : ObservableObject, IDisposable
{
    private readonly Dispatcher _ui = Dispatcher.CurrentDispatcher;
    private readonly MMDeviceEnumerator _enumerator = new();
    private readonly DeviceNotifier _notifier = new();
    private readonly MirrorEngine _engine = new();
    private readonly PhoneLink _phoneLink = new();
    private readonly UsbPhoneLink _usb = new();
    private UsbState _usbState;
    private string _usbStatusText = "";
    private string _usbHint = "";
    private double _usbLevel;
    private readonly AppSettings _settings = AppSettings.Load();
    private readonly Dictionary<string, DeviceViewModel> _all = [];
    private readonly DispatcherTimer _meterTimer;
    private readonly DispatcherTimer _refreshDebounce;
    private readonly DispatcherTimer _saveDebounce;

    private SourceOption? _selectedSource;
    private bool _suppressSourceChange;
    private bool _isRunning;
    private bool _muteSource;
    private bool _makeSourceDefault;
    private bool _showHandsFree;
    private double _sourceLevel;
    private string _statusText = "";
    private string _heroTitle = "";
    private string _heroSubtitle = "";
    private int _activeCount;

    // State to restore when sharing stops.
    private SilencedDevice? _silenced;
    private string? _previousDefaultId;
    private DateTime _lastReassert;

    public MainViewModel()
    {
        _muteSource = _settings.MuteSource;
        _makeSourceDefault = _settings.MakeSourceDefault;
        _showHandsFree = _settings.ShowHandsFree;

        StartStopCommand = new RelayCommand(() => { if (IsRunning) Stop(); else Start(); });
        RefreshCommand = new RelayCommand(() => { Refresh(); StatusText = "Device list refreshed."; });
        OpenBluetoothSettingsCommand = new RelayCommand(() => OpenUri("ms-settings:bluetooth"));
        OpenSoundSettingsCommand = new RelayCommand(() => OpenUri("ms-settings:sound"));

        _meterTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(33), DispatcherPriority.Render, (_, _) => TickMeters(), _ui);
        _refreshDebounce = new DispatcherTimer(TimeSpan.FromMilliseconds(400), DispatcherPriority.Normal, (_, _) => { _refreshDebounce!.Stop(); Refresh(); }, _ui);
        _refreshDebounce.Stop();
        _saveDebounce = new DispatcherTimer(TimeSpan.FromMilliseconds(600), DispatcherPriority.Background, (_, _) => { _saveDebounce!.Stop(); _settings.Save(); }, _ui);
        _saveDebounce.Stop();

        _notifier.DevicesChanged += () => _ui.BeginInvoke(() => { _refreshDebounce.Stop(); _refreshDebounce.Start(); });
        _notifier.DefaultRenderChanged += id => _ui.BeginInvoke(() => OnDefaultChanged(id));
        _enumerator.RegisterEndpointNotificationCallback(_notifier);
        _engine.CaptureStopped += ex => _ui.BeginInvoke(() =>
        {
            if (!IsRunning) return;
            Stop();
            StatusText = "The audio source stopped (" + (ex?.Message ?? "device removed") + "). Pick a source and press Start again.";
        });

        _phoneLink.Changed += () => _ui.BeginInvoke(SyncPhones);
        _usb.Changed += () => _ui.BeginInvoke(SyncUsb);
        UsbToggleCommand = new RelayCommand(ToggleUsb);
        SyncUsb();
        _phoneLink.Start();
        // If DuoListen crashed while it held the speakers at volume 0, put them back now.
        if (_settings.Silenced is not null) UnsilenceSource();

        Refresh();
        UpdateHero();
        StatusText = Devices.Count == 0
            ? "Connect your Bluetooth headphones in Windows, they'll appear here automatically."
            : "Pick who's listening, then press Start.";
    }

    // ---------- Bindable state ----------

    public ObservableCollection<DeviceViewModel> Devices { get; } = [];
    public ObservableCollection<SourceOption> Sources { get; } = [];
    public ObservableCollection<PhoneViewModel> Phones { get; } = [];
    public bool HasPhones => Phones.Count > 0;
    public bool PhoneSupported => _phoneLink.IsSupported || UsbAvailable;
    public bool BluetoothPhoneSupported => _phoneLink.IsSupported;

    // ----- Phone over USB cable (scrcpy) -----
    public bool UsbAvailable => UsbPhoneLink.IsAvailable;
    public ICommand UsbToggleCommand { get; }
    public UsbState UsbState { get => _usbState; private set { if (Set(ref _usbState, value)) { Raise(nameof(UsbIsOn)); Raise(nameof(UsbIsPlaying)); } } }
    public bool UsbIsOn => UsbState is UsbState.Starting or UsbState.Playing;
    public bool UsbIsPlaying => UsbState == UsbState.Playing;
    public string UsbStatusText { get => _usbStatusText; private set => Set(ref _usbStatusText, value); }
    public string UsbHint { get => _usbHint; private set => Set(ref _usbHint, value); }
    public double UsbLevel { get => _usbLevel; private set => Set(ref _usbLevel, value); }

    public ICommand StartStopCommand { get; }
    public ICommand RefreshCommand { get; }
    public ICommand OpenBluetoothSettingsCommand { get; }
    public ICommand OpenSoundSettingsCommand { get; }

    public SourceOption? SelectedSource
    {
        get => _selectedSource;
        set
        {
            if (!Set(ref _selectedSource, value) || _suppressSourceChange || value is null) return;
            _settings.SourceId = value.Id;
            // Muting a Bluetooth source would silence the person wearing it, so default it off.
            MuteSource = !value.IsBluetooth;
            QueueSave();
            RebuildListenerList();
            if (IsRunning) { Stop(); Start(); }
            UpdateHero();
        }
    }

    public bool IsRunning { get => _isRunning; private set { if (Set(ref _isRunning, value)) UpdateHero(); } }

    public bool MuteSource
    {
        get => _muteSource;
        set
        {
            if (!Set(ref _muteSource, value)) return;
            _settings.MuteSource = value;
            QueueSave();
            if (IsRunning) ApplySourceMute();
        }
    }

    public bool MakeSourceDefault
    {
        get => _makeSourceDefault;
        set
        {
            if (!Set(ref _makeSourceDefault, value)) return;
            _settings.MakeSourceDefault = value;
            QueueSave();
            if (IsRunning && value) EnsureSourceIsDefault();
        }
    }

    public bool ShowHandsFree
    {
        get => _showHandsFree;
        set
        {
            if (!Set(ref _showHandsFree, value)) return;
            _settings.ShowHandsFree = value;
            QueueSave();
            RebuildListenerList();
            ReconcileOutputs();
        }
    }

    public double SourceLevel { get => _sourceLevel; private set => Set(ref _sourceLevel, value); }
    public string StatusText { get => _statusText; private set => Set(ref _statusText, value); }
    public string HeroTitle { get => _heroTitle; private set => Set(ref _heroTitle, value); }
    public string HeroSubtitle { get => _heroSubtitle; private set => Set(ref _heroSubtitle, value); }
    public int ActiveCount { get => _activeCount; private set => Set(ref _activeCount, value); }
    public bool HasDevices => Devices.Count > 0;

    // ---------- Start / stop ----------

    private void Start()
    {
        var src = SelectedSource;
        if (src is null) { StatusText = "Choose an audio source first."; return; }

        MMDevice device;
        try { device = _enumerator.GetDevice(src.Id); }
        catch { StatusText = "The selected source isn't available."; Refresh(); return; }

        if (MakeSourceDefault) EnsureSourceIsDefault();
        if (MuteSource) ApplySourceMute();

        try { _engine.Start(device); }
        catch (Exception ex)
        {
            RestoreSystemState();
            StatusText = "Couldn't capture from " + src.DisplayName + ": " + ex.Message;
            return;
        }

        IsRunning = true;
        _meterTimer.Start();
        ReconcileOutputs();

        StatusText = ActiveCount == 0
            ? "Sharing is on. " + NoListenerHint() + "; they'll join automatically."
            : $"Sharing on. Play your movie, YouTube, anything; it goes to {Plural(ActiveCount, "listener")}.";
    }

    private void Stop()
    {
        _engine.Stop();
        foreach (var vm in _all.Values)
        {
            vm.Channel = null;
            if (vm.IsConnected) vm.SetIdle(); else vm.SetOffline();
        }
        RestoreSystemState();
        IsRunning = false;
        _meterTimer.Stop();
        SourceLevel = 0;
        ActiveCount = 0;
        StatusText = "Sharing stopped.";
        UpdateHero();
    }

    private void EnsureSourceIsDefault()
    {
        var src = SelectedSource;
        if (src is null) return;
        try
        {
            string current = _enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia).ID;
            if (current == src.Id) return;
            _previousDefaultId ??= current;
            DefaultDevice.Set(src.Id);
        }
        catch (Exception ex)
        {
            StatusText = "Couldn't make the source the Windows default (" + ex.Message + "). Set it in Sound settings.";
        }
    }

    /// <summary>
    /// Silences the source by turning its volume to 0, never by muting it: a muted endpoint makes Windows
    /// stop playing a connected phone at all, while volume 0 keeps the stream (and the copy) flowing.
    /// </summary>
    private void ApplySourceMute()
    {
        var src = SelectedSource;
        if (src is null) return;
        try
        {
            if (MuteSource)
            {
                if (_silenced is not null && _silenced.Id != src.Id) UnsilenceSource();
                var vol = _enumerator.GetDevice(src.Id).AudioEndpointVolume;
                if (_silenced is null)
                {
                    _silenced = new SilencedDevice(src.Id, vol.MasterVolumeLevelScalar, vol.Mute);
                    _settings.Silenced = _silenced;
                    _settings.Save();
                }
                vol.MasterVolumeLevelScalar = 0f;
                vol.Mute = false;
            }
            else
            {
                UnsilenceSource();
            }
        }
        catch { }
    }

    /// <summary>Keeps the source silent but unmuted if the user hits the volume or mute keys.</summary>
    private void KeepSourceSilent()
    {
        if (_silenced is null || !IsRunning) return;
        try
        {
            var vol = _enumerator.GetDevice(_silenced.Id).AudioEndpointVolume;
            if (vol.MasterVolumeLevelScalar > 0.001f) vol.MasterVolumeLevelScalar = 0f;
            if (vol.Mute) vol.Mute = false;
        }
        catch { }
    }

    private void UnsilenceSource()
    {
        var s = _silenced ?? _settings.Silenced;
        _silenced = null;
        if (s is null) return;
        try
        {
            var vol = _enumerator.GetDevice(s.Id).AudioEndpointVolume;
            if (s.Mute) vol.Mute = true;
            vol.MasterVolumeLevelScalar = s.Volume;
            vol.Mute = s.Mute;
        }
        catch { }
        _settings.Silenced = null;
        _settings.Save();
    }

    /// <summary>Puts mute state and default device back the way the user had them.</summary>
    public void RestoreSystemState()
    {
        UnsilenceSource();
        if (_previousDefaultId is not null)
        {
            try
            {
                string current = _enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia).ID;
                if (current == SelectedSource?.Id) DefaultDevice.Set(_previousDefaultId);
            }
            catch { }
            _previousDefaultId = null;
        }
    }

    private void OnDefaultChanged(string newDefaultId)
    {
        Refresh();
        if (!IsRunning || !MakeSourceDefault || SelectedSource is null || newDefaultId == SelectedSource.Id) return;
        if (DateTime.UtcNow - _lastReassert < TimeSpan.FromSeconds(2)) return; // avoid fighting the user
        _lastReassert = DateTime.UtcNow;

        // Windows likes to switch to newly connected Bluetooth headphones; that would bypass us.
        string name = _all.TryGetValue(newDefaultId, out var vm) ? vm.Name : "another device";
        try
        {
            DefaultDevice.Set(SelectedSource.Id);
            StatusText = $"Windows switched audio to {name}. Switched it back so everyone keeps listening.";
        }
        catch { }
    }

    // ---------- Device list ----------

    private void Refresh()
    {
        List<AudioDeviceInfo> infos;
        try { infos = DeviceCatalog.Enumerate(_enumerator); }
        catch (Exception ex) { StatusText = "Couldn't list audio devices: " + ex.Message; return; }

        // Sources = every connected output.
        _suppressSourceChange = true;
        try
        {
            string? keepId = SelectedSource?.Id ?? _settings.SourceId;
            var sources = infos.Where(i => i.IsConnected && !i.IsHandsFree)
                .Select(i => new SourceOption(i.Id, i.Name, i.EndpointName, i.IsBluetooth, i.IsDefault))
                .OrderBy(s => s.IsBluetooth) // speakers / HDMI first: they make the best silent source
                .ToList();
            if (!sources.SequenceEqual(Sources))
            {
                Sources.Clear();
                foreach (var s in sources) Sources.Add(s);
            }
            var pick = sources.FirstOrDefault(s => s.Id == keepId)
                       ?? sources.FirstOrDefault(s => !s.IsBluetooth)
                       ?? sources.FirstOrDefault();
            _selectedSource = null; // force notify after the ItemsSource reset
            SelectedSource = pick;
            if (_settings.SourceId is null && pick is not null) { _settings.SourceId = pick.Id; MuteSource = !pick.IsBluetooth; }
        }
        finally { _suppressSourceChange = false; }

        // Listener view models.
        var seen = new HashSet<string>();
        foreach (var info in infos)
        {
            seen.Add(info.Id);
            if (_all.TryGetValue(info.Id, out var vm)) { vm.Update(info); continue; }

            var saved = _settings.Devices.TryGetValue(info.Id, out var s)
                ? s
                : new DeviceSettings { Enabled = info.IsBluetooth && !info.IsHandsFree };
            vm = new DeviceViewModel(info, saved);
            Wire(vm);
            _all[info.Id] = vm;
        }
        foreach (var gone in _all.Keys.Where(k => !seen.Contains(k)).ToList())
        {
            _engine.RemoveOutput(gone);
            _all.Remove(gone);
        }

        RebuildListenerList();
        ReconcileOutputs();
    }

    private void RebuildListenerList()
    {
        string? sourceId = SelectedSource?.Id;
        var desired = _all.Values
            .Where(v => v.Id != sourceId && (ShowHandsFree || !v.IsHandsFree))
            .OrderByDescending(v => v.IsConnected)
            .ThenByDescending(v => v.IsBluetooth)
            .ThenBy(v => v.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        // Sync in place so cards don't flicker or lose slider drags.
        for (int i = 0; i < desired.Count; i++)
        {
            int existing = Devices.IndexOf(desired[i]);
            if (existing == i) continue;
            if (existing >= 0) Devices.Move(existing, i); else Devices.Insert(i, desired[i]);
        }
        while (Devices.Count > desired.Count) Devices.RemoveAt(Devices.Count - 1);
        Raise(nameof(HasDevices));
    }

    private void ReconcileOutputs()
    {
        if (!IsRunning) return;
        string? sourceId = _engine.SourceId;
        foreach (var vm in _all.Values)
        {
            bool want = vm.IsEnabled && vm.IsConnected && vm.Id != sourceId && (ShowHandsFree || !vm.IsHandsFree);
            var ch = _engine.GetOutput(vm.Id);
            if (want && (ch is null || ch.State != OutputState.Playing)) StartOutput(vm);
            else if (want && vm.Status != DeviceStatus.Playing && vm.Status != DeviceStatus.Busy) vm.SetPlaying(ch!.FormatDescription);
            else if (!want && ch is not null)
            {
                _engine.RemoveOutput(vm.Id);
                vm.Channel = null;
                if (vm.IsConnected) vm.SetIdle(vm.IsEnabled ? "Ready" : "Off"); else vm.SetOffline();
            }
            else if (!want && vm.IsConnected && vm.Status != DeviceStatus.Busy) vm.SetIdle(vm.IsEnabled ? "Ready" : "Off");
        }
        ActiveCount = _all.Values.Count(v => v.Channel is { State: OutputState.Playing });
        UpdateHero();
    }

    /// <summary>Clears a "Connecting…" label and lets the card show what is really happening.</summary>
    private void ResetStatus(DeviceViewModel vm)
    {
        if (!vm.IsConnected) vm.SetOffline();
        else if (vm.Channel is { State: OutputState.Playing } ch) vm.SetPlaying(ch.FormatDescription);
        else vm.SetIdle(vm.IsEnabled ? "Ready" : "Off");
        ReconcileOutputs();
    }

    private void StartOutput(DeviceViewModel vm)
    {
        try
        {
            var device = _enumerator.GetDevice(vm.Id);
            var ch = _engine.AddOutput(device, vm.Volume / 100f, vm.DelayMs);
            ch.Faulted += c => _ui.BeginInvoke(() => OnOutputFaulted(vm, c));
            vm.Channel = ch;
            vm.SetPlaying(ch.FormatDescription);
        }
        catch (Exception ex)
        {
            _engine.RemoveOutput(vm.Id);
            vm.Channel = null;
            vm.SetError("Couldn't open: " + ex.Message);
        }
    }

    private void OnOutputFaulted(DeviceViewModel vm, OutputChannel ch)
    {
        if (vm.Channel != ch) return;
        _engine.RemoveOutput(vm.Id);
        vm.Channel = null;
        vm.SetError("Lost connection. It will resume when the device is back.");
        StatusText = $"{vm.Name} dropped out. DuoListen will reconnect it automatically.";
        ActiveCount = _all.Values.Count(v => v.Channel is { State: OutputState.Playing });
        UpdateHero();
        _refreshDebounce.Stop(); _refreshDebounce.Start();
    }

    private void Wire(DeviceViewModel vm)
    {
        vm.EnabledChanged += _ =>
        {
            if (IsRunning) ReconcileOutputs();
            else if (vm.IsConnected) vm.SetIdle(vm.IsEnabled ? "Ready" : "Off");
        };
        vm.SettingsChanged += _ => { _settings.Devices[vm.Id] = vm.ToSettings(); QueueSave(); };
        vm.TestCommand = new RelayCommand(async () =>
        {
            try { await TestTone.PlayAsync(vm.Id); StatusText = $"Played a test chime on {vm.Name}."; }
            catch (Exception ex) { StatusText = $"Couldn't play on {vm.Name}: {ex.Message}"; }
        }, () => vm.IsConnected);
        vm.ConnectCommand = new RelayCommand(() => ConnectAsync(vm, connect: true), () => vm.IsBluetooth && vm.Status != DeviceStatus.Busy);
        vm.DisconnectCommand = new RelayCommand(() => ConnectAsync(vm, connect: false), () => vm.IsBluetooth && vm.Status != DeviceStatus.Busy);
        vm.NudgeDelayCommand = new RelayCommand(p => { if (int.TryParse(p as string, out int d)) vm.DelayMs += d; });
        if (vm.IsConnected) vm.SetIdle(vm.IsEnabled ? "Ready" : "Off");
    }

    private async void ConnectAsync(DeviceViewModel vm, bool connect)
    {
        vm.SetBusy(connect ? "Connecting…" : "Disconnecting…");
        try
        {
            await Task.Run(() =>
            {
                if (connect) BluetoothAudioControl.Connect(vm.Id); else BluetoothAudioControl.Disconnect(vm.Id);
            });
            // Windows takes a few seconds to bring the audio endpoint up/down.
            for (int i = 0; i < 20 && vm.IsConnected != connect; i++) { await Task.Delay(500); Refresh(); }
            if (vm.IsConnected == connect)
            {
                StatusText = connect ? $"{vm.Name} connected." : $"{vm.Name} disconnected.";
                ResetStatus(vm);
            }
            else
            {
                ResetStatus(vm);
                StatusText = connect
                    ? $"{vm.Name} didn't connect. Make sure it's powered on and not connected to your phone."
                    : $"{vm.Name} is still connected.";
            }
        }
        catch (Exception ex)
        {
            ResetStatus(vm);
            StatusText = connect
                ? $"Couldn't reach {vm.Name}. If it's connected to your phone, disconnect it there (or turn the phone's Bluetooth off), then press Connect again."
                : $"Couldn't disconnect {vm.Name} ({ex.Message}). Use Bluetooth settings instead.";
        }
        CommandManager.InvalidateRequerySuggested();
    }

    // ---------- Phone as source ----------

    private void SyncPhones()
    {
        var infos = _phoneLink.Phones;
        foreach (var gone in Phones.Where(p => infos.All(i => i.Id != p.Id)).ToList()) Phones.Remove(gone);
        foreach (var info in infos)
        {
            var vm = Phones.FirstOrDefault(p => p.Id == info.Id);
            if (vm is null)
            {
                vm = new PhoneViewModel(info.Id);
                var id = info.Id;
                vm.ConnectCommand = new RelayCommand(async () => await ConnectPhoneAsync(id));
                vm.DisconnectCommand = new RelayCommand(() =>
                {
                    _phoneLink.Disconnect(id);
                    StatusText = "Phone disconnected from this PC.";
                });
                Phones.Add(vm);
            }
            bool wasConnected = vm.IsConnected;
            vm.Update(info);
            if (vm.IsConnected && !wasConnected)
            {
                StatusText = IsRunning
                    ? $"{vm.Name} is connected. Anything it plays now goes to everyone's headphones."
                    : $"{vm.Name} is connected and playing on this PC. Press Start to send it to the headphones.";
            }
        }
        Raise(nameof(HasPhones));
        Raise(nameof(PhoneSupported));
    }

    private void ToggleUsb()
    {
        if (UsbIsOn) { _usb.Stop(); return; }
        // The whole point is to free the Bluetooth radio: drop the phone's Bluetooth audio link first.
        foreach (var p in Phones.Where(p => p.IsConnected)) _phoneLink.Disconnect(p.Id);
        _usb.Start();
        if (!IsRunning) Start();
    }

    private void SyncUsb()
    {
        UsbState = _usb.State;
        UsbStatusText = _usb.State switch
        {
            UsbState.Starting => "Connecting…",
            UsbState.Playing => _usb.DeviceName is { } n ? $"Sharing from {n}" : "Sharing over USB",
            UsbState.Error => _usb.Message ?? "Something went wrong.",
            _ => "Plug in the phone with a cable. Bluetooth stays free for the earbuds.",
        };
        UsbHint = _usb.State switch
        {
            UsbState.Starting => "If the phone asks \"Allow USB debugging?\", tap Allow.",
            UsbState.Playing => "Play anything on the phone" + (_usb.AndroidVersion is { } v ? $" · {v}" : ""),
            UsbState.Error => "",
            _ => "One-time setup: turn on USB debugging in the phone's Developer options.",
        };
        if (_usb.State == UsbState.Playing) StatusText = "Phone connected over USB. Anything it plays now goes to everyone's headphones.";
        if (!UsbIsOn) UsbLevel = 0;
    }

    /// <summary>scrcpy plays the phone's sound as an ordinary app session; read its live level.</summary>
    private void ProbeUsb()
    {
        if (!UsbIsOn) return;
        float peak = 0; bool seen = false;
        try
        {
            RefreshProbeDevices();
            foreach (var d in _probeDevices)
            {
                var m = d.AudioSessionManager;
                m.RefreshSessions();
                var ss = m.Sessions;
                for (int i = 0; i < ss.Count; i++)
                {
                    var s = ss[i];
                    try
                    {
                        if (s.GetProcessID != 0 && Process.GetProcessById((int)s.GetProcessID).ProcessName.Equals("scrcpy", StringComparison.OrdinalIgnoreCase))
                        {
                            seen = true;
                            peak = Math.Max(peak, s.AudioMeterInformation.MasterPeakValue);
                        }
                    }
                    catch { }
                }
            }
        }
        catch { }
        if (seen) _usb.ReportAudioSeen();
        UsbLevel = Math.Max(ToMeter(peak), UsbLevel * 0.6);
    }

    private async Task ConnectPhoneAsync(string id)
    {
        string? error = await _phoneLink.ConnectAsync(id);
        if (error is not null) StatusText = "Phone: " + error;
    }

    // ---------- Meters / text ----------

    private int _tick;
    private int _shownExtraMs;
    private List<MMDevice> _probeDevices = [];
    private DateTime _probeRefreshed = DateTime.MinValue;

    /// <summary>
    /// Windows plays a connected phone through an audio session named "... A2DP SNK" on the default device.
    /// Watching that session tells us whether the phone is really sending sound.
    /// </summary>
    private void RefreshProbeDevices()
    {
        if ((DateTime.UtcNow - _probeRefreshed).TotalSeconds <= 3) return;
        foreach (var d in _probeDevices) d.Dispose();
        _probeDevices = _enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active).ToList();
        _probeRefreshed = DateTime.UtcNow;
    }

    private void ProbePhones()
    {
        var connected = Phones.Where(p => p.IsConnected).ToList();
        foreach (var p in Phones.Where(p => !p.IsConnected)) p.Level = 0;
        if (connected.Count == 0) return;
        try
        {
            RefreshProbeDevices();
            foreach (var phone in connected)
            {
                float peak = 0; bool active = false;
                foreach (var d in _probeDevices)
                {
                    var manager = d.AudioSessionManager;
                    manager.RefreshSessions(); // Windows makes a new session each time the phone starts streaming
                    var sessions = manager.Sessions;
                    for (int i = 0; i < sessions.Count; i++)
                    {
                        var s = sessions[i];
                        string name = s.DisplayName ?? "";
                        if (!name.Contains("A2DP", StringComparison.OrdinalIgnoreCase)) continue;
                        if (connected.Count > 1 && !name.Contains(phone.Name, StringComparison.OrdinalIgnoreCase)) continue;
                        active |= s.State == NAudio.CoreAudioApi.Interfaces.AudioSessionState.AudioSessionStateActive;
                        peak = Math.Max(peak, s.AudioMeterInformation.MasterPeakValue);
                    }
                }
                phone.ReportSignal(ToMeter(peak), active);
            }
        }
        catch { _probeRefreshed = DateTime.MinValue; }
    }

    private void TickMeters()
    {
        _tick++;
        if (_tick % 15 == 0) { ProbePhones(); ProbeUsb(); }                // ~twice a second
        if (_tick % 15 == 0) KeepSourceSilent();           // ~twice a second
        if (_tick % 30 == 0 && _engine.ExtraBufferMs != _shownExtraMs) { _shownExtraMs = _engine.ExtraBufferMs; UpdateHero(); }
        SourceLevel = Math.Max(ToMeter(_engine.TakeSourcePeak()), SourceLevel * 0.82);
        foreach (var vm in Devices)
        {
            vm.Level = vm.Channel is { } ch ? Math.Max(ToMeter(ch.TakePeak()), vm.Level * 0.82) : 0;
        }
    }

    private static double ToMeter(float peak) =>
        peak <= 0 ? 0 : Math.Clamp((20 * Math.Log10(peak) + 48) / 48, 0, 1);

    private void UpdateHero()
    {
        if (IsRunning)
        {
            HeroTitle = ActiveCount > 0 ? "Sharing audio" : "Waiting for listeners";
            HeroSubtitle = ActiveCount > 0
                ? $"{Plural(ActiveCount, "device")} listening to {SelectedSource?.DisplayName}"
                  + (_engine.ExtraBufferMs > 0 ? $" · +{_engine.ExtraBufferMs} ms smoothing" : "")
                : NoListenerHint();
        }
        else
        {
            HeroTitle = "Ready to share";
            HeroSubtitle = "Press start, then play anything";
        }
    }

    private string NoListenerHint() =>
        Devices.Any(d => d.IsEnabled && !d.IsConnected) && !Devices.Any(d => d.IsEnabled && d.IsConnected)
            ? "Connect your headphones below to start listening"
            : "Switch on at least one device below";

    private static string Plural(int n, string word) => n == 1 ? $"1 {word}" : $"{n} {word}s";

    private void QueueSave() { _saveDebounce.Stop(); _saveDebounce.Start(); }

    private static void OpenUri(string uri)
    {
        try { Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true }); } catch { }
    }

    public void Dispose()
    {
        try { _enumerator.UnregisterEndpointNotificationCallback(_notifier); } catch { }
        _phoneLink.Dispose();
        _usb.Dispose();
        if (IsRunning) Stop(); else RestoreSystemState();
        _engine.Dispose();
        _settings.Save();
    }
}
