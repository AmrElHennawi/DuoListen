using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace DuoListen.Audio;

internal static class WaveFormats
{
    private static readonly Guid FloatSubtype = new("00000003-0000-0010-8000-00aa00389b71");
    private static readonly Guid PcmSubtype = new("00000001-0000-0010-8000-00aa00389b71");

    public static bool IsFloat32(WaveFormat f) => f.BitsPerSample == 32 &&
        (f.Encoding == WaveFormatEncoding.IeeeFloat ||
         (f is WaveFormatExtensible x && x.SubFormat == FloatSubtype));

    public static bool IsPcm(WaveFormat f) => f.Encoding == WaveFormatEncoding.Pcm ||
        (f is WaveFormatExtensible x && x.SubFormat == PcmSubtype);
}

/// <summary>Loopback capture with a short buffer (NAudio's default is 100 ms).</summary>
internal sealed class LowLatencyLoopbackCapture(MMDevice device) : WasapiCapture(device, false, 30)
{
    protected override AudioClientStreamFlags GetAudioClientStreamFlags() => AudioClientStreamFlags.Loopback;
}

/// <summary>
/// Captures everything Windows plays on the source device and fans it out to any number of
/// listener devices, each with its own volume and sync delay.
/// </summary>
public sealed class MirrorEngine : IDisposable
{
    private readonly object _gate = new();
    private WasapiCapture? _capture;
    private volatile OutputChannel[] _outputs = [];
    private float[] _convert = [];
    private float _sourcePeak;
    private readonly SharedCushion _cushion = new();

    /// <summary>Extra buffering added automatically because audio arrived late (ms).</summary>
    public int ExtraBufferMs => _cushion.ExtraMs;

    public bool IsRunning => _capture is not null;
    public WaveFormat? CaptureFormat { get; private set; }
    public string? SourceId { get; private set; }

    /// <summary>Raised (on a background thread) when capture dies, e.g. source device removed.</summary>
    public event Action<Exception?>? CaptureStopped;

    public void Start(MMDevice source)
    {
        Stop();
        _cushion.Reset();
        var capture = new LowLatencyLoopbackCapture(source);
        var f = capture.WaveFormat;
        CaptureFormat = WaveFormat.CreateIeeeFloatWaveFormat(f.SampleRate, f.Channels);
        SourceId = source.ID;
        capture.DataAvailable += OnData;
        capture.RecordingStopped += (_, e) =>
        {
            if (_capture == capture) CaptureStopped?.Invoke(e.Exception);
        };
        _capture = capture;
        capture.StartRecording();
    }

    public OutputChannel AddOutput(MMDevice device, float volume, int delayMs)
    {
        if (CaptureFormat is null) throw new InvalidOperationException("Engine not started.");
        RemoveOutput(device.ID);
        var ch = new OutputChannel(device, CaptureFormat, volume, delayMs, _cushion);
        lock (_gate) _outputs = [.. _outputs, ch];
        return ch;
    }

    public void RemoveOutput(string deviceId)
    {
        OutputChannel? removed;
        lock (_gate)
        {
            removed = _outputs.FirstOrDefault(o => o.DeviceId == deviceId);
            if (removed is null) return;
            _outputs = _outputs.Where(o => o != removed).ToArray();
        }
        removed.Dispose();
    }

    public OutputChannel? GetOutput(string deviceId) => _outputs.FirstOrDefault(o => o.DeviceId == deviceId);

    public float TakeSourcePeak()
    {
        float p = _sourcePeak;
        _sourcePeak = 0;
        return p;
    }

    private void OnData(object? sender, WaveInEventArgs e)
    {
        if (e.BytesRecorded == 0 || sender is not WasapiCapture cap) return;
        ReadOnlySpan<float> samples = ToFloat(cap.WaveFormat, e.Buffer.AsSpan(0, e.BytesRecorded));

        float peak = 0;
        foreach (var s in samples) { float a = MathF.Abs(s); if (a > peak) peak = a; }
        if (peak > _sourcePeak) _sourcePeak = peak;

        foreach (var o in _outputs) o.Push(samples);
    }

    private ReadOnlySpan<float> ToFloat(WaveFormat f, ReadOnlySpan<byte> bytes)
    {
        if (WaveFormats.IsFloat32(f)) return MemoryMarshal.Cast<byte, float>(bytes);
        if (!WaveFormats.IsPcm(f)) return [];

        int bps = f.BitsPerSample / 8;
        int n = bytes.Length / bps;
        if (_convert.Length < n) _convert = new float[n];
        for (int i = 0; i < n; i++)
        {
            var b = bytes.Slice(i * bps, bps);
            _convert[i] = bps switch
            {
                2 => BitConverter.ToInt16(b) / 32768f,
                3 => ((b[0] << 8 | b[1] << 16 | b[2] << 24) >> 8) / 8388608f,
                4 => BitConverter.ToInt32(b) / 2147483648f,
                _ => 0,
            };
        }
        return _convert.AsSpan(0, n);
    }

    public void Stop()
    {
        var cap = _capture;
        _capture = null;
        if (cap is not null)
        {
            cap.DataAvailable -= OnData;
            try { cap.StopRecording(); } catch { }
            try { cap.Dispose(); } catch { }
        }

        OutputChannel[] old;
        lock (_gate) { old = _outputs; _outputs = []; }
        foreach (var o in old) o.Dispose();
        CaptureFormat = null;
        SourceId = null;
    }

    public void Dispose() => Stop();
}
