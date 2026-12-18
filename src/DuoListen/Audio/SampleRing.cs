namespace DuoListen.Audio;

/// <summary>
/// Thread-safe ring buffer of interleaved float samples. The capture thread writes,
/// one output's render thread reads.
/// </summary>
public sealed class SampleRing
{
    private readonly float[] _buffer;
    private readonly object _lock = new();
    private int _read;
    private int _count;

    public SampleRing(int capacitySamples) => _buffer = new float[capacitySamples];

    public int Count { get { lock (_lock) return _count; } }

    public void Write(ReadOnlySpan<float> data)
    {
        lock (_lock)
        {
            // If the writer is too far ahead, drop the oldest samples.
            int overflow = _count + data.Length - _buffer.Length;
            if (overflow > 0) DiscardUnsafe(overflow);
            if (data.Length > _buffer.Length) data = data[^_buffer.Length..];

            int write = (_read + _count) % _buffer.Length;
            int first = Math.Min(data.Length, _buffer.Length - write);
            data[..first].CopyTo(_buffer.AsSpan(write));
            data[first..].CopyTo(_buffer.AsSpan(0));
            _count += data.Length;
        }
    }

    public void WriteSilence(int samples)
    {
        if (samples <= 0) return;
        Span<float> zeros = stackalloc float[1024];
        zeros.Clear();
        while (samples > 0)
        {
            int n = Math.Min(samples, zeros.Length);
            Write(zeros[..n]);
            samples -= n;
        }
    }

    public int Read(Span<float> dest)
    {
        lock (_lock)
        {
            int n = Math.Min(dest.Length, _count);
            int first = Math.Min(n, _buffer.Length - _read);
            _buffer.AsSpan(_read, first).CopyTo(dest);
            _buffer.AsSpan(0, n - first).CopyTo(dest[first..]);
            _read = (_read + n) % _buffer.Length;
            _count -= n;
            return n;
        }
    }

    public void Discard(int samples)
    {
        lock (_lock) DiscardUnsafe(samples);
    }

    public void Clear()
    {
        lock (_lock) { _read = 0; _count = 0; }
    }

    private void DiscardUnsafe(int samples)
    {
        samples = Math.Min(samples, _count);
        _read = (_read + samples) % _buffer.Length;
        _count -= samples;
    }
}
