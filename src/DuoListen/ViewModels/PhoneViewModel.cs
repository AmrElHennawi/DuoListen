using System.Windows.Input;
using DuoListen.Audio;

namespace DuoListen.ViewModels;

public sealed class PhoneViewModel(string id) : ObservableObject
{
    private string _name = "Phone";
    private PhoneState _state;
    private string _statusText = "";
    private double _level;
    private bool _hasSound;
    private DateTime _lastSound = DateTime.MinValue;

    public string Id { get; } = id;
    public string Name { get => _name; set => Set(ref _name, value); }
    public PhoneState State
    {
        get => _state;
        set { if (Set(ref _state, value)) { Raise(nameof(IsConnected)); Raise(nameof(IsBusy)); } }
    }
    public string StatusText { get => _statusText; set => Set(ref _statusText, value); }
    public bool IsConnected => State == PhoneState.Connected;
    public bool IsBusy => State == PhoneState.Connecting;
    public double Level { get => _level; set => Set(ref _level, value); }
    /// <summary>True while audio from the phone is actually arriving.</summary>
    public bool HasSound { get => _hasSound; private set => Set(ref _hasSound, value); }

    /// <summary>Feeds the live level of the phone's stream; updates the status line.</summary>
    public void ReportSignal(double level, bool streamActive)
    {
        Level = Math.Max(level, Level * 0.82);
        if (level > 0.02) _lastSound = DateTime.UtcNow;
        HasSound = streamActive && (DateTime.UtcNow - _lastSound).TotalSeconds < 2;
        if (State == PhoneState.Connected) StatusText = ConnectedText();
    }

    private string ConnectedText() => HasSound
        ? "Connected · sound is coming in"
        : "Connected · no sound yet. On the phone, play something and pick this PC as the media output";

    public ICommand? ConnectCommand { get; set; }
    public ICommand? DisconnectCommand { get; set; }

    public void Update(PhoneInfo info)
    {
        Name = info.Name;
        State = info.State;
        StatusText = info.State switch
        {
            PhoneState.Connected => ConnectedText(),
            PhoneState.Connecting => "Connecting…",
            PhoneState.Error => info.Error ?? "Couldn't connect",
            _ => "Ready · press Connect, or pick this PC on the phone",
        };
    }
}
