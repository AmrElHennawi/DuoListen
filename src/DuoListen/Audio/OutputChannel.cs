using System.Diagnostics;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace DuoListen.Audio;

public enum OutputState { Stopped, Playing, Error }

/// <summary>
/// Extra buffering shared by every listener. When audio reaches us late and a device runs dry,
/// the cushion grows a step for everyone at once, so all listeners stay in sync with each other.
/// </summary>
public sealed class SharedCushion
{
    public const int StepMs = 20;
    public const int MaxMs = 120;
    private int _extraMs;

    public int ExtraMs => Volatile.Read(ref _extraMs);

    public void Starved()
    {
        int cur;
        do { cur = _extraMs; if (cur >= MaxMs) return; }
        while (Interlocked.CompareExchange(ref _extraMs, Math.Min(MaxMs, cur + StepMs), cur) != cur);
    }

    public void Reset() => Volatile.Write(ref _extraMs, 0);
}

/// <summary>
/// One listener device. Receives the captured stream, keeps a small buffer whose size equals
/// (base latency + user delay), corrects clock drift between devices, and plays it via WASAPI.
/// </summary>
public sealed class OutputChannel : IDisposable
{
    private const int BaseBufferMs = 40;     // jitter cushion between capture and render
    private const int DriftToleranceMs = 25;  // allowed wander before correcting
    private const int RenderLatencyMs = 50;

    private readonly SampleRing _ring;
    private readonly int _srcRate;
    private readonly int _srcChannels;
    private WasapiOut? _out;

    private readonly SharedCushion _cushion;
    private volatile bool _resync = true;
    private volatile bool _starved;
    private double _avgFillMs = -1;
    private int _appliedDelayMs;
    private long _lastPush;
    private float _peak;

    public OutputChannel(MMDevice device, WaveFormat captureFloatFormat, float volume, int delayMs, SharedCushion cushion)
    {
        DeviceId = device.ID;
        _cushion = cushion;
        Volume = volume;
        DelayMs = delayMs;
        _srcRate = captureFloatFormat.SampleRate;
        _srcChannels = captureFloatFormat.Channels;
        _ring = new SampleRing(_srcRate * _srcChannels * 3); // 3 s of headroom

        var mix = device.AudioClient.MixFormat;
        ISampleProvider chain = new RingSampleProvider(_ring, captureFloatFormat, () => { _starved = true; _resync = true; });
        if (mix.Channels != _srcChannels) chain = new ChannelMapProvider(chain, mix.Channels);
        if (mix.SampleRate != _srcRate) chain = new WdlResamplingSampleProvider(chain, mix.SampleRate);
        chain = new GainMeterProvider(chain, () => Volume, p => { if (p > _peak) _peak = p; });

        var deviceFormat = WaveFormats.IsFloat32(mix)
            ? mix
            : WaveFormat.CreateIeeeFloatWaveFormat(mix.SampleRate, mix.Channels);

        FormatDescription = $"{mix.SampleRate / 1000.0:0.#} kHz · {(mix.Channels == 1 ? "mono" : mix.Channels == 2 ? "stereo" : mix.Channels + " ch")}";

        _out = new WasapiOut(device, AudioClientShareMode.Shared, true, RenderLatencyMs);
        _out.PlaybackStopped += OnPlaybackStopped;
        _out.Init(new FloatWaveProvider(chain, deviceFormat));
        _out.Play();
        State = OutputState.Playing;
    }

    public string DeviceId { get; }
    public string FormatDescription { get; }
    public float Volume { get; set; }
    public int DelayMs { get; set; }
    public OutputState State { get; private set; }
    public string? Error { get; private set; }

    /// <summary>Raised (on an audio thread) when the device stops unexpectedly.</summary>
    public event Action<OutputChannel>? Faulted;

    /// <summary>Returns the peak since the last call and resets it.</summary>
    public float TakePeak()
    {
        float p = _peak;
        _peak = 0;
        return p;
    }

    /// <summary>Called on the capture thread with interleaved float samples.</summary>
    public void Push(ReadOnlySpan<float> samples)
    {
        if (State != OutputState.Playing) return;

        long now = Stopwatch.GetTimestamp();
        double sinceLast = _lastPush == 0 ? double.MaxValue : Stopwatch.GetElapsedTime(_lastPush, now).TotalMilliseconds;
        bool gap = sinceLast > 150;
        _lastPush = now;

        // The device ran dry while audio was still flowing (it just arrived late): buffer more.
        // A longer gap means playback paused, which is not a reason to add latency.
        if (_starved)
        {
            _starved = false;
            if (!gap) _cushion.Starved();
        }

        int delay = DelayMs;
        double targetMs = BaseBufferMs + _cushion.ExtraMs + delay;

        if (_resync || gap)
        {
            // Fresh start (or audio resumed after silence): prime the buffer to exactly the target.
            _resync = false;
            _ring.Clear();
            _ring.WriteSilence(MsToSamples(targetMs));
            _ring.Write(samples);
            _appliedDelayMs = delay;
            _avgFillMs = targetMs;
            return;
        }

        // The user moved the sync slider: apply the difference immediately.
        if (delay != _appliedDelayMs)
        {
            int diff = MsToSamples(delay - _appliedDelayMs);
            if (diff > 0) _ring.WriteSilence(diff); else _ring.Discard(-diff);
            _avgFillMs += delay - _appliedDelayMs;
            _appliedDelayMs = delay;
        }

        _ring.Write(samples);

        // Clock-drift correction: the capture and this device tick on different crystals,
        // so over a 2-hour movie the buffer would slowly grow or shrink. Nudge it back.
        double fillMs = SamplesToMs(_ring.Count);
        _avgFillMs = _avgFillMs < 0 ? fillMs : _avgFillMs * 0.97 + fillMs * 0.03;
        double error = _avgFillMs - targetMs;
        if (Math.Abs(error) > DriftToleranceMs)
        {
            int fix = MsToSamples(Math.Abs(error));
            if (error > 0) _ring.Discard(fix); else _ring.WriteSilence(fix);
            _avgFillMs = targetMs;
        }
    }

    private int MsToSamples(double ms) => (int)(ms * _srcRate / 1000.0) * _srcChannels;
    private double SamplesToMs(int samples) => samples / (double)_srcChannels * 1000.0 / _srcRate;

    private void OnPlaybackStopped(object? sender, StoppedEventArgs e)
    {
        if (State == OutputState.Stopped) return; // we stopped it ourselves
        State = OutputState.Error;
        Error = e.Exception?.Message ?? "Playback stopped";
        Faulted?.Invoke(this);
    }

    public void Dispose()
    {
        State = OutputState.Stopped;
        var o = _out;
        _out = null;
        if (o is null) return;
        try { o.PlaybackStopped -= OnPlaybackStopped; o.Stop(); } catch { /* device may be gone */ }
        try { o.Dispose(); } catch { }
    }
}
