using System;
using System.Threading;

namespace SailwindRadio.Audio
{
    // Lock-free single-writer, main-thread-reader ring for normal-scale (-1..+1) interleaved stereo PCM
    // supplied by a remote co-op stream. Unlike ApplicationRing, this performs no held-volume rejection
    // or gain scaling.
    internal sealed class RemoteAudioRing
    {
        internal const int Channels = 2;
        private const int HistorySeconds = 4;

        internal readonly int SampleRate;
        private readonly float[] samples;
        private readonly int frames, crossfadeFrames;
        private long written, writingEnd, generationStart;
        private int generation;
        private float lastLeft, lastRight;
        private bool hasLastSample;

        internal RemoteAudioRing(int sampleRate)
        {
            if (sampleRate < 8000 || sampleRate > 192000)
                throw new ArgumentOutOfRangeException(nameof(sampleRate));
            SampleRate = sampleRate;
            frames = sampleRate * HistorySeconds;
            crossfadeFrames = Math.Max(16, sampleRate / 100);
            samples = new float[frames * Channels];
        }

        internal int Capacity => frames;

        internal readonly struct Window
        {
            internal readonly long FirstFrame, EndFrame;
            internal readonly int Generation;

            internal Window(long firstFrame, long endFrame, int generation)
            {
                FirstFrame = firstFrame;
                EndFrame = endFrame;
                Generation = generation;
            }
        }

        // Writer only (may run on a network/decode thread or main thread).
        internal void Write(float[] interleavedStereo, int count, bool discontinuity = false)
        {
            if (interleavedStereo == null) throw new ArgumentNullException(nameof(interleavedStereo));
            if (count <= 0 || count > frames || count > interleavedStereo.Length / Channels)
                throw new ArgumentOutOfRangeException(nameof(count));

            long end = written;
            int at = (int)(end % frames);

            // Mark overwritten range before modifying storage so concurrent readers can detect races.
            Interlocked.Exchange(ref writingEnd, end + count);

            int fade = discontinuity && hasLastSample ? Math.Min(crossfadeFrames, count) : 0;
            for (int i = 0; i < count; i++)
            {
                float left = Sanitize(interleavedStereo[i * 2]);
                float right = Sanitize(interleavedStereo[i * 2 + 1]);
                if (i < fade)
                {
                    float t = (i + 1f) / (fade + 1f);
                    float keep = 1f - t;
                    left = lastLeft * keep + left * t;
                    right = lastRight * keep + right * t;
                }
                int dst = ((at + i) % frames) * Channels;
                samples[dst] = left;
                samples[dst + 1] = right;
                if (i == count - 1)
                {
                    lastLeft = left;
                    lastRight = right;
                    hasLastSample = true;
                }
            }

            Interlocked.Exchange(ref written, end + count);
        }

        // Writer or main thread when switching streams or disconnecting.
        internal void Clear()
        {
            long end = Interlocked.Read(ref written);
            Interlocked.Exchange(ref generationStart, end);
            Interlocked.Increment(ref generation);
            hasLastSample = false;
            lastLeft = lastRight = 0f;
        }

        // Main thread reader.
        internal bool TryGetWindow(out Window window)
        {
            int genBefore = Volatile.Read(ref generation);
            long start = Interlocked.Read(ref generationStart);
            long end = Interlocked.Read(ref written);
            int genAfter = Volatile.Read(ref generation);
            if (genBefore != genAfter || end <= start)
            {
                window = default;
                return false;
            }
            long first = Math.Max(start, end - frames);
            window = new Window(first, end, genAfter);
            return true;
        }

        // Main thread reader. Returns false if the requested range was overwritten or cleared mid-read.
        internal bool TryCopy(long firstFrame, float[] destination, int count, int expectedGeneration)
        {
            if (destination == null || count <= 0 || count * Channels > destination.Length) return false;
            if (Volatile.Read(ref generation) != expectedGeneration) return false;

            long start = Interlocked.Read(ref generationStart);
            long end = Interlocked.Read(ref written);
            if (firstFrame < start || firstFrame < end - frames || firstFrame + count > end) return false;

            int at = (int)(firstFrame % frames);
            int first = Math.Min(count, frames - at);
            Array.Copy(samples, at * Channels, destination, 0, first * Channels);
            if (count > first)
                Array.Copy(samples, 0, destination, first * Channels, (count - first) * Channels);

            if (Volatile.Read(ref generation) != expectedGeneration) return false;
            long activeWriteEnd = Interlocked.Read(ref writingEnd);
            return firstFrame >= activeWriteEnd - frames;
        }

        private static float Sanitize(float value) =>
            float.IsNaN(value) || float.IsInfinity(value) ? 0f : value;
    }
}
