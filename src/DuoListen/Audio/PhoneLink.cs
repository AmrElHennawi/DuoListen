using Windows.Devices.Enumeration;
using Windows.Media.Audio;

namespace DuoListen.Audio;

public enum PhoneState { Ready, Connecting, Connected, Error }

public sealed class PhoneInfo
{
    public required string Id { get; init; }
    public required string Name { get; set; }
    public PhoneState State { get; set; }
    public string? Error { get; set; }
    internal AudioPlaybackConnection? Connection { get; set; }
}

/// <summary>
/// Lets paired phones use this PC as a Bluetooth speaker (Windows' A2DP sink, Windows 10 2004+).
/// The phone's audio then plays on the Windows default output, which DuoListen mirrors to the listeners.
/// </summary>
public sealed class PhoneLink : IDisposable
{
    private readonly Dictionary<string, PhoneInfo> _phones = [];
    private readonly object _gate = new();
    private DeviceWatcher? _watcher;

    /// <summary>Raised on a background thread whenever the phone list or a phone's state changes.</summary>
    public event Action? Changed;

    public bool IsSupported { get; private set; } = true;

    public IReadOnlyList<PhoneInfo> Phones
    {
        get { lock (_gate) return _phones.Values.OrderBy(p => p.Name).ToList(); }
    }

    public void Start()
    {
        try
        {
            _watcher = DeviceInformation.CreateWatcher(AudioPlaybackConnection.GetDeviceSelector());
            _watcher.Added += (sender, info) => _ = OnAddedAsync(info);
            _watcher.Removed += (_, update) => Remove(update.Id);
            _watcher.Updated += (_, _) => { };
            _watcher.Start();
        }
        catch
        {
            IsSupported = false; // Windows older than 10 2004
            Changed?.Invoke();
        }
    }

    private async Task OnAddedAsync(DeviceInformation info)
    {
        var phone = new PhoneInfo { Id = info.Id, Name = string.IsNullOrWhiteSpace(info.Name) ? "Phone" : info.Name };
        lock (_gate) _phones[info.Id] = phone;
        try
        {
            // StartAsync lets the phone connect from its own Bluetooth menu as well.
            var conn = AudioPlaybackConnection.TryCreateFromId(info.Id);
            if (conn is not null)
            {
                phone.Connection = conn;
                conn.StateChanged += (c, _) =>
                {
                    phone.State = c.State == AudioPlaybackConnectionState.Opened ? PhoneState.Connected : PhoneState.Ready;
                    Changed?.Invoke();
                };
                await conn.StartAsync();
                if (conn.State == AudioPlaybackConnectionState.Opened) phone.State = PhoneState.Connected;
            }
        }
        catch (Exception ex) { phone.State = PhoneState.Error; phone.Error = ex.Message; }
        Changed?.Invoke();
    }

    public async Task<string?> ConnectAsync(string id)
    {
        PhoneInfo? phone;
        lock (_gate) _phones.TryGetValue(id, out phone);
        if (phone is null) return "That phone is no longer available.";

        phone.State = PhoneState.Connecting;
        Changed?.Invoke();
        try
        {
            if (phone.Connection is null)
            {
                phone.Connection = AudioPlaybackConnection.TryCreateFromId(id);
                if (phone.Connection is null) throw new InvalidOperationException("Windows refused the audio connection.");
                await phone.Connection.StartAsync();
            }
            var result = await phone.Connection.OpenAsync();
            if (result.Status == AudioPlaybackConnectionOpenResultStatus.Success)
            {
                phone.State = PhoneState.Connected;
                phone.Error = null;
                return null;
            }
            phone.State = PhoneState.Error;
            phone.Error = result.Status switch
            {
                AudioPlaybackConnectionOpenResultStatus.RequestTimedOut => "The phone didn't answer. Unlock it and keep Bluetooth on.",
                AudioPlaybackConnectionOpenResultStatus.DeniedBySystem => "Windows blocked the connection.",
                _ => result.ExtendedError?.Message ?? "Couldn't connect.",
            };
            return phone.Error;
        }
        catch (Exception ex)
        {
            phone.State = PhoneState.Error;
            phone.Error = ex.Message;
            return ex.Message;
        }
        finally { Changed?.Invoke(); }
    }

    public void Disconnect(string id)
    {
        PhoneInfo? phone;
        lock (_gate) _phones.TryGetValue(id, out phone);
        if (phone?.Connection is null) return;
        try { phone.Connection.Dispose(); } catch { }
        phone.Connection = null;
        phone.State = PhoneState.Ready;
        Changed?.Invoke();
        // Re-arm so the phone can still connect from its side later.
        _ = Task.Run(async () =>
        {
            try
            {
                var conn = AudioPlaybackConnection.TryCreateFromId(id);
                if (conn is null) return;
                conn.StateChanged += (c, _) =>
                {
                    phone.State = c.State == AudioPlaybackConnectionState.Opened ? PhoneState.Connected : PhoneState.Ready;
                    Changed?.Invoke();
                };
                await conn.StartAsync();
                phone.Connection = conn;
            }
            catch { }
        });
    }

    private void Remove(string id)
    {
        PhoneInfo? phone;
        lock (_gate)
        {
            if (!_phones.Remove(id, out phone)) return;
        }
        try { phone.Connection?.Dispose(); } catch { }
        Changed?.Invoke();
    }

    public void Dispose()
    {
        try { _watcher?.Stop(); } catch { }
        foreach (var p in Phones) { try { p.Connection?.Dispose(); } catch { } }
        lock (_gate) _phones.Clear();
    }
}
