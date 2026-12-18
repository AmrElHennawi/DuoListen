using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace DuoListen.Audio;

/// <summary>Plays a short two-note chime on one device so you can tell headsets apart.</summary>
public static class TestTone
{
    public static Task PlayAsync(string deviceId) => Task.Run(() =>
    {
        using var enumerator = new MMDeviceEnumerator();
        var device = enumerator.GetDevice(deviceId);
        var mix = device.AudioClient.MixFormat;
        var format = WaveFormats.IsFloat32(mix) ? mix : WaveFormat.CreateIeeeFloatWaveFormat(mix.SampleRate, mix.Channels);

        var samples = Chime(mix.SampleRate, mix.Channels);
        using var output = new WasapiOut(device, AudioClientShareMode.Shared, true, 80);
        using var done = new ManualResetEventSlim();
        output.PlaybackStopped += (_, _) => done.Set();
        output.Init(new FloatWaveProvider(new ArraySampleProvider(samples, mix.SampleRate, mix.Channels), format));
        output.Play();
        done.Wait(TimeSpan.FromSeconds(3));
    });

    private static float[] Chime(int rate, int channels)
    {
        // Bluetooth devices often wake up from idle and clip the first ~200 ms, so lead with silence.
        double lead = 0.25, total = 1.05;
        int frames = (int)(rate * total);
        var data = new float[frames * channels];
        (double start, double freq)[] notes = [(lead, 784), (lead + 0.18, 1175)];
        for (int i = 0; i < frames; i++)
        {
            double t = (double)i / rate;
            double s = 0;
            foreach (var (start, freq) in notes)
            {
                double u = t - start;
                if (u < 0) continue;
                double env = Math.Min(1, u / 0.005) * Math.Exp(-u * 6);
                s += Math.Sin(2 * Math.PI * freq * u) * env * 0.22;
            }
            for (int c = 0; c < channels; c++) data[i * channels + c] = (float)s;
        }
        return data;
    }

    private sealed class ArraySampleProvider(float[] data, int rate, int channels) : ISampleProvider
    {
        private int _pos;
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(rate, channels);

        public int Read(float[] buffer, int offset, int count)
        {
            int n = Math.Min(count, data.Length - _pos);
            Array.Copy(data, _pos, buffer, offset, n);
            _pos += n;
            return n;
        }
    }
}
