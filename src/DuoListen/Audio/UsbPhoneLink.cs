using System.Diagnostics;
using System.IO;

namespace DuoListen.Audio;

public enum UsbState { Off, Starting, Playing, Error }

/// <summary>
/// Brings an Android phone's sound to this PC over a USB cable using scrcpy (audio only, no window).
/// Windows plays it on the default device, so DuoListen copies it to every listener like any other app,
/// without spending a Bluetooth link on the phone.
/// </summary>
public sealed class UsbPhoneLink : IDisposable
{
    private Process? _proc;
    private bool _stopping;

    public static string ScrcpyPath => Path.Combine(AppContext.BaseDirectory, "scrcpy", "scrcpy.exe");
    public static bool IsAvailable => File.Exists(ScrcpyPath);

    public UsbState State { get; private set; }
    public string? Message { get; private set; }
    public string? DeviceName { get; private set; }
    public string? AndroidVersion { get; private set; }

    /// <summary>Raised on a background thread whenever State/Message change.</summary>
    public event Action? Changed;

    public void Start()
    {
        if (_proc is { HasExited: false }) return;
        _stopping = false;
        DeviceName = null;
        AndroidVersion = null;
        Set(UsbState.Starting, "Starting…");

        var psi = new ProcessStartInfo(ScrcpyPath)
        {
            // Audio only: no mirroring window, no keyboard/mouse control. The audio buffer absorbs USB jitter.
            Arguments = "--no-video --no-control --no-window --require-audio --audio-buffer=60",
            WorkingDirectory = Path.GetDirectoryName(ScrcpyPath)!,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        try
        {
            var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
            p.OutputDataReceived += (_, e) => OnLine(e.Data);
            p.ErrorDataReceived += (_, e) => OnLine(e.Data);
            p.Exited += (_, _) => OnExited(p);
            p.Start();
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            _proc = p;
        }
        catch (Exception ex)
        {
            Set(UsbState.Error, ex is System.ComponentModel.Win32Exception
                ? "Windows blocked the USB helper (scrcpy) from starting."
                : ex.Message);
        }
    }

    /// <summary>
    /// scrcpy only knows the model code (e.g. "V2529"); ask the phone for the name its owner sees
    /// (e.g. "vivo V60 Lite 5G") over the same USB link.
    /// </summary>
    private async Task LookUpPhoneNameAsync()
    {
        // The Bluetooth name is what people know their phone by; vivo leaves device_name as the model code.
        foreach (var query in new[] { "shell settings get secure bluetooth_name", "shell settings get global device_name" })
        {
            string? name = await AdbAsync(query);
            if (string.IsNullOrWhiteSpace(name) || name.Equals("null", StringComparison.OrdinalIgnoreCase)) continue;
            if (_proc is null) return;
            DeviceName = name;
            Changed?.Invoke();
            return;
        }
    }

    private static async Task<string?> AdbAsync(string args)
    {
        try
        {
            var psi = new ProcessStartInfo(Path.Combine(Path.GetDirectoryName(ScrcpyPath)!, "adb.exe"), args)
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            using var p = Process.Start(psi)!;
            var read = p.StandardOutput.ReadToEndAsync();
            if (await Task.WhenAny(read, Task.Delay(4000)) != read) { try { p.Kill(); } catch { } return null; }
            return (await read).Trim();
        }
        catch { return null; }
    }

    /// <summary>DuoListen saw scrcpy playing sound on this PC: the phone is connected and sharing.</summary>
    public void ReportAudioSeen()
    {
        if (State == UsbState.Starting && _proc is { HasExited: false }) Set(UsbState.Playing, null);
    }

    public void Stop()
    {
        _stopping = true;
        var p = _proc;
        _proc = null;
        if (p is not null)
        {
            try { if (!p.HasExited) p.Kill(entireProcessTree: true); } catch { }
            p.Dispose();
        }
        Set(UsbState.Off, null);
    }

    private void OnLine(string? line)
    {
        if (string.IsNullOrWhiteSpace(line)) return;
        Debug.WriteLine("[scrcpy] " + line);

        if (line.Contains("Device:", StringComparison.OrdinalIgnoreCase))
        {
            // "INFO: Device: [vivo] vivo V2529 (Android 16)" -> "vivo V2529", "Android 16"
            var m = System.Text.RegularExpressions.Regex.Match(line, @"Device:\s*(?:\[[^\]]*\]\s*)?(?<model>.*?)\s*(?:\((?<os>Android[^)]*)\))?\s*$");
            DeviceName = m.Success && m.Groups["model"].Value.Length > 0 ? m.Groups["model"].Value : null;
            AndroidVersion = m.Success && m.Groups["os"].Success ? m.Groups["os"].Value : null;
            Changed?.Invoke();
            _ = Task.Run(LookUpPhoneNameAsync);
        }
        else if (line.Contains("Renderer:", StringComparison.OrdinalIgnoreCase) ||
                 line.Contains("audio", StringComparison.OrdinalIgnoreCase) && line.StartsWith("INFO", StringComparison.OrdinalIgnoreCase) && State == UsbState.Starting && DeviceName is not null)
        {
            Set(UsbState.Playing, null);
        }

        string? error =
            line.Contains("Could not find any ADB device", StringComparison.OrdinalIgnoreCase) ||
            line.Contains("no devices/emulators found", StringComparison.OrdinalIgnoreCase)
                ? "No phone found. Plug in the cable and turn on USB debugging on the phone."
            : line.Contains("unauthorized", StringComparison.OrdinalIgnoreCase)
                ? "On the phone, tap Allow on the \"Allow USB debugging?\" message, then try again."
            : line.Contains("Audio capture not supported", StringComparison.OrdinalIgnoreCase) ||
              line.Contains("not supported before Android 11", StringComparison.OrdinalIgnoreCase)
                ? "This phone can't share its sound over USB (needs Android 11 or newer)."
            : line.Contains("Multiple", StringComparison.OrdinalIgnoreCase) && line.Contains("device", StringComparison.OrdinalIgnoreCase)
                ? "More than one Android device is plugged in. Unplug the others."
            : null;
        if (error is not null) Set(UsbState.Error, error);
    }

    private void OnExited(Process p)
    {
        if (_stopping || !ReferenceEquals(p, _proc)) return;
        _proc = null;
        if (State != UsbState.Error)
            Set(UsbState.Error, State == UsbState.Playing ? "The cable was unplugged or the phone stopped sharing." : "Couldn't start sharing over USB.");
    }

    private void Set(UsbState state, string? message)
    {
        State = state;
        Message = message;
        Changed?.Invoke();
    }

    public void Dispose() => Stop();
}
