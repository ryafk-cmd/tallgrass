namespace Tallgrass.Core;

/// <summary>
/// Fixed-capacity ring buffer of interleaved stereo 16-bit samples (L,R,L,R,...) — task 1.1. Decouples the
/// core's audio callback (producer, running as fast as the CPU allows) from the audio device callback
/// (consumer, pulled at the device's own rate), so neither has to wait on the other. Not thread-safe
/// against concurrent Write/Read from two different threads by itself — the local SDL3 wiring is
/// responsible for that; this class only gets the buffering math (overrun, underrun, wraparound) right,
/// which is what's testable without a real audio device.
/// </summary>
public sealed class AudioRingBuffer
{
    private readonly short[] _buffer;
    private int _writePos;
    private int _readPos;
    private int _count;

    public AudioRingBuffer(int capacityFrames)
    {
        if (capacityFrames <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(capacityFrames), "capacity must be positive");
        }

        CapacityFrames = capacityFrames;
        _buffer = new short[capacityFrames * 2];
    }

    public int CapacityFrames { get; }

    public int AvailableFrames => _count;

    /// <summary>Frames overwritten because the buffer was already full when written (the consumer isn't
    /// keeping up).</summary>
    public long OverrunFrames { get; private set; }

    /// <summary>Frames padded with silence because fewer were available than a Read asked for (the
    /// producer isn't keeping up).</summary>
    public long UnderrunFrames { get; private set; }

    /// <summary>Writes interleaved stereo samples (length must be even: L,R pairs). Oldest unread frames
    /// are overwritten (and counted in OverrunFrames) once the buffer is full, so Write never blocks.</summary>
    public void Write(ReadOnlySpan<short> interleavedStereoSamples)
    {
        if (interleavedStereoSamples.Length % 2 != 0)
        {
            throw new ArgumentException("interleaved stereo samples must come in L,R pairs", nameof(interleavedStereoSamples));
        }

        var frames = interleavedStereoSamples.Length / 2;
        for (var i = 0; i < frames; i++)
        {
            _buffer[_writePos * 2] = interleavedStereoSamples[i * 2];
            _buffer[(_writePos * 2) + 1] = interleavedStereoSamples[(i * 2) + 1];
            _writePos = (_writePos + 1) % CapacityFrames;

            if (_count == CapacityFrames)
            {
                _readPos = (_readPos + 1) % CapacityFrames;
                OverrunFrames++;
            }
            else
            {
                _count++;
            }
        }
    }

    /// <summary>Reads up to destination.Length/2 frames into destination; pads any shortfall with silence
    /// and counts it in UnderrunFrames. Returns how many real frames were read.</summary>
    public int Read(Span<short> destination)
    {
        if (destination.Length % 2 != 0)
        {
            throw new ArgumentException("destination must hold whole L,R pairs", nameof(destination));
        }

        var framesRequested = destination.Length / 2;
        var framesAvailable = Math.Min(framesRequested, _count);
        for (var i = 0; i < framesAvailable; i++)
        {
            destination[i * 2] = _buffer[_readPos * 2];
            destination[(i * 2) + 1] = _buffer[(_readPos * 2) + 1];
            _readPos = (_readPos + 1) % CapacityFrames;
        }

        _count -= framesAvailable;

        if (framesAvailable < framesRequested)
        {
            destination[(framesAvailable * 2)..].Clear();
            UnderrunFrames += framesRequested - framesAvailable;
        }

        return framesAvailable;
    }
}
