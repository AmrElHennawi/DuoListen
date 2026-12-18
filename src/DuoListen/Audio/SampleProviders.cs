using NAudio.Wave;

namespace DuoListen.Audio;

/// <summary>Pulls from a <see cref="SampleRing"/>; pads with silence on underrun.</summary>
internal sealed class RingSampleProvider(SampleRing ring, WaveFormat format, Action onUnderrun) : ISampleProvider
{
    public WaveFormat WaveFormat { get; } = format;

    public int Read(float[] buffer, int offset, int count)
    {
        int n = ring.Read(buffer.AsSpan(offset, count));
        if (n < count)
        {
            Array.Clear(buffer, offset + n, count - n);
            onUnderrun();
        }
        return count; // always "full" so the output never stops
    }
}

/// <summary>Converts between channel layouts (5.1/7.1/stereo/mono) with a simple downmix.</summary>
internal sealed class ChannelMapProvider : ISampleProvider
{
    private readonly ISampleProvider _source;
    private readonly int _in;
    private readonly int _out;
    private float[] _buf = [];

    public ChannelMapProvider(ISampleProvider source, int outChannels)
    {
        _source = source;
        _in = source.WaveFormat.Channels;
        _out = outChannels;
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(source.WaveFormat.SampleRate, outChannels);
    }

    public WaveFormat WaveFormat { get; }

    public int Read(float[] buffer, int offset, int count)
    {
        int frames = count / _out;
        int need = frames * _in;
        if (_buf.Length < need) _buf = new float[need];
        int framesRead = _source.Read(_buf, 0, need) / _in;

        for (int f = 0; f < framesRead; f++)
        {
            var x = _buf.AsSpan(f * _in, _in);
            var y = buffer.AsSpan(offset + f * _out, _out);
            if (_in == _out) { x.CopyTo(y); continue; }

            float l, r;
            if (_in == 1) { l = r = x[0]; }
            else
            {
                l = x[0]; r = x[1];
                if (_in >= 3) { float c = x[2] * 0.707f; l += c; r += c; }       // centre (dialogue!)
                if (_in >= 6) { l += x[4] * 0.5f; r += x[5] * 0.5f; }             // back
                if (_in >= 8) { l += x[6] * 0.5f; r += x[7] * 0.5f; }             // side
                if (_in > 2) { l *= 0.6f; r *= 0.6f; }                           // headroom
            }

            if (_out == 1) y[0] = (l + r) * 0.5f;
            else { y.Clear(); y[0] = l; y[1] = r; }
        }
        return framesRead * _out;
    }
}

/// <summary>Applies volume and records the peak level for the UI meter.</summary>
internal sealed class GainMeterProvider(ISampleProvider source, Func<float> volume, Action<float> reportPeak) : ISampleProvider
{
    private float _currentGain = -1;

    public WaveFormat WaveFormat => source.WaveFormat;

    public int Read(float[] buffer, int offset, int count)
    {
        int n = source.Read(buffer, offset, count);
        float target = volume();
        if (_currentGain < 0) _currentGain = target;
        float peak = 0;
        // Ramp gain across the block to avoid zipper clicks when the slider moves.
        float step = n > 0 ? (target - _currentGain) / n : 0;
        for (int i = 0; i < n; i++)
        {
            _currentGain += step;
            float s = buffer[offset + i] * _currentGain;
            buffer[offset + i] = s;
            float a = MathF.Abs(s);
            if (a > peak) peak = a;
        }
        _currentGain = target;
        reportPeak(peak);
        return n;
    }
}

/// <summary>Exposes float samples as bytes in the device's exact mix format.</summary>
internal sealed class FloatWaveProvider(ISampleProvider source, WaveFormat deviceFormat) : IWaveProvider
{
    private float[] _tmp = [];

    public WaveFormat WaveFormat { get; } = deviceFormat;

    public int Read(byte[] buffer, int offset, int count)
    {
        int samples = count / 4;
        if (_tmp.Length < samples) _tmp = new float[samples];
        int n = source.Read(_tmp, 0, samples);
        Buffer.BlockCopy(_tmp, 0, buffer, offset, n * 4);
        return n * 4;
    }
}
