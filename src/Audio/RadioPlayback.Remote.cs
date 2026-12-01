using System;
using UnityEngine;

namespace SailwindRadio.Audio
{
    public sealed partial class RadioPlayback
    {
        private const int RemoteUploadFrames = 512;
        private const int MaxRemoteUploadsPerTick = 64;
        private const double RemoteLeadSeconds = 0.08;

        private RemoteAudioRing remoteRing;
        private BufferedAudioClip remoteBuffer, remoteWooferBuffer;
        private BufferedAudioClip.ReadFrames readRemoteFrames, readRemoteWooferFrames;
        private readonly RadioBassFilter remoteWooferBass = new RadioBassFilter();
        private readonly PeakLimiter remoteWooferLimiter = new PeakLimiter();
        private int remoteGeneration;
        private bool remotePrimed, remoteScheduled;
        private long remoteStartFrame;
        private double remoteStartDsp, remoteEndDsp, remoteWooferEndDsp;

        // Optional host-side PCM tap: (radioId, stereoPcm, frameCount, sampleRate, sampleClock).
        internal int TapRadioId { get; set; }
        internal Action<int, float[], int, int, long> AudioTap { get; set; }
        private float[] tapStereoScratch;
        private bool tapWarned;

        internal bool HasRemoteInput => remoteRing != null;

        /// <summary>Switch this engine to a remote PCM ring, or back to local playback when null.</summary>
        internal void SetRemoteInput(RemoteAudioRing ring)
        {
            if (disposed || ReferenceEquals(remoteRing, ring)) return;
            if (ring != null && remoteRing == null)
            {
                CapturePosition();
                StopApplication(false, true);
                application = null;
                ReleaseTrack();
                ReleasePreload();
            }
            ReleaseRemote();
            remoteRing = ring;
            if (ring == null)
            {
                // Returning to local mode reopens the saved track on the next Tick if still powered.
                requestedPath = null;
                wasPowered = false;
            }
            else
            {
                failure = null;
                FailedPath = null;
                TrackEnded = false;
            }
        }

        private void EmitAudioTap(float[] data, int frames, int channels, int sampleRate, long sampleClock)
        {
            var tap = AudioTap;
            if (tap == null || frames <= 0 || data == null) return;
            float[] stereo = data;
            if (channels == 1)
            {
                int needed = frames * 2;
                if (tapStereoScratch == null || tapStereoScratch.Length < needed)
                    tapStereoScratch = new float[needed];
                for (int i = 0; i < frames; i++)
                {
                    float sample = data[i];
                    tapStereoScratch[i * 2] = sample;
                    tapStereoScratch[i * 2 + 1] = sample;
                }
                stereo = tapStereoScratch;
            }
            else if (channels != 2)
            {
                return;
            }
            try
            {
                tap(TapRadioId, stereo, frames, sampleRate, sampleClock);
            }
            catch (Exception error)
            {
                if (!tapWarned)
                {
                    tapWarned = true;
                    warning("RadioSync audio tap threw: " + error.Message);
                }
            }
        }

        private void TickRemote(bool shouldPlay)
        {
            if (!state.Powered || state.Paused || !shouldPlay)
            {
                StopBufferedRemote();
                Status = !state.Powered ? "Off" : state.Paused ? "Paused" : "Suspended";
                return;
            }
            UpdateBufferedRemote();
            Status = remoteScheduled ? "Playing" : "Loading";
        }

        private void UpdateBufferedRemote()
        {
            if (remoteRing == null) return;
            int rate = remoteRing.SampleRate;
            if (remoteBuffer != null && remoteBuffer.Clip != null && remoteBuffer.Clip.frequency != rate)
                ReleaseRemoteBuffers();

            if (remoteBuffer == null)
            {
                remoteBuffer = new BufferedAudioClip("Sailwind Radio remote audio", rate,
                    RemoteAudioRing.Channels, remoteRing.Capacity, RemoteUploadFrames);
                readRemoteFrames = ReadRemoteFrames;
                readRemoteWooferFrames = ReadRemoteWooferFrames;
                remoteWooferBass.SetProfile(rate, true);
                remoteWooferLimiter.Reset();
            }

            if (!remoteRing.TryGetWindow(out var window))
            {
                if (remoteScheduled && AudioSettings.dspTime >= remoteEndDsp)
                    StopBufferedRemote();
                return;
            }

            double now = AudioSettings.dspTime;
            if (remotePrimed)
            {
                if (remoteGeneration != window.Generation || remoteBuffer.WrittenThrough < window.FirstFrame)
                {
                    StopBufferedRemote();
                }
                else if (remoteScheduled && now >= remoteEndDsp)
                {
                    StopBufferedRemote();
                }
            }

            long minLeadFrames = Math.Max(RemoteUploadFrames, (long)Math.Ceiling(RemoteLeadSeconds * rate));
            if (!remotePrimed)
            {
                long available = window.EndFrame - window.FirstFrame;
                if (available < minLeadFrames) return;
                remoteGeneration = window.Generation;
                long startFrame = Math.Max(window.FirstFrame, window.EndFrame - minLeadFrames);
                remoteBuffer.Reset(startFrame);
                remoteWooferBuffer?.Reset(startFrame);
                remoteWooferBass.Reset();
                remoteWooferLimiter.Reset();
                remoteStartFrame = startFrame;
                remoteStartDsp = now + ScheduleLeadSeconds;
                remoteEndDsp = remoteStartDsp;
                remoteWooferEndDsp = remoteStartDsp;
                remotePrimed = true;
            }

            long retainFrom = remoteScheduled
                ? Math.Max(window.FirstFrame, RemoteFrameAt(now, rate) - rate / 4)
                : Math.Max(window.FirstFrame, remoteStartFrame);

            long previousWritten = remoteBuffer.WrittenThrough;
            for (int block = 0; block < MaxRemoteUploadsPerTick && remoteBuffer.WrittenThrough + RemoteUploadFrames <= window.EndFrame; block++)
            {
                if (!remoteBuffer.TryAppend(retainFrom, RemoteUploadFrames, readRemoteFrames)) break;
            }

            bool needWoofer = HasWooferEndpoint();
            if (needWoofer && remoteWooferBuffer == null)
            {
                remoteWooferBuffer = new BufferedAudioClip("Sailwind Radio remote woofer", rate,
                    RemoteAudioRing.Channels, remoteBuffer.CapacityFrames, RemoteUploadFrames);
                long wooferStart = remoteScheduled ? Math.Max(remoteBuffer.FirstFrame, RemoteFrameAt(now + ScheduleLeadSeconds, rate)) : remoteStartFrame;
                remoteWooferBuffer.Reset(wooferStart);
                remoteWooferBass.SetProfile(rate, true);
                remoteWooferLimiter.Reset();
            }
            else if (!needWoofer && remoteWooferBuffer != null)
            {
                StopWooferOutputs(remoteWooferBuffer);
                remoteWooferBuffer.Dispose();
                remoteWooferBuffer = null;
                remoteWooferEndDsp = 0;
            }

            long previousWooferWritten = remoteWooferBuffer == null ? 0 : remoteWooferBuffer.WrittenThrough;
            if (remoteWooferBuffer != null)
            {
                if (remoteWooferBuffer.WrittenThrough < window.FirstFrame)
                {
                    StopWooferOutputs(remoteWooferBuffer);
                    long wooferStart = remoteScheduled ? Math.Max(window.FirstFrame, RemoteFrameAt(now + ScheduleLeadSeconds, rate)) : remoteStartFrame;
                    remoteWooferBuffer.Reset(wooferStart);
                    remoteWooferBass.Reset();
                    remoteWooferLimiter.Reset();
                    remoteWooferEndDsp = 0;
                    previousWooferWritten = remoteWooferBuffer.WrittenThrough;
                }
                for (int block = 0; block < MaxRemoteUploadsPerTick && remoteWooferBuffer.WrittenThrough + RemoteUploadFrames <= window.EndFrame; block++)
                {
                    if (!remoteWooferBuffer.TryAppend(retainFrom, RemoteUploadFrames, readRemoteWooferFrames)) break;
                }
            }

            if (remoteBuffer.WrittenThrough <= remoteStartFrame) return;

            bool extended = remoteBuffer.WrittenThrough > previousWritten;
            remoteEndDsp = remoteStartDsp + (remoteBuffer.WrittenThrough - remoteStartFrame) / (double)rate;
            PlayBufferedRemoteOutput(builtIn, remoteBuffer, now, rate, remoteEndDsp, extended);

            bool wooferExtended = remoteWooferBuffer != null && remoteWooferBuffer.WrittenThrough > previousWooferWritten;
            if (remoteWooferBuffer != null && remoteWooferBuffer.WrittenThrough > remoteStartFrame)
                remoteWooferEndDsp = remoteStartDsp + (remoteWooferBuffer.WrittenThrough - remoteStartFrame) / (double)rate;

            foreach (var endpoint in endpoints.Values)
            {
                bool useWoofer = endpoint.Profile != null && endpoint.Profile.IsWoofer && remoteWooferBuffer != null;
                BufferedAudioClip target = useWoofer ? remoteWooferBuffer : remoteBuffer;
                double endDsp = useWoofer ? remoteWooferEndDsp : remoteEndDsp;
                bool targetExtended = useWoofer ? wooferExtended : extended;
                PlayBufferedRemoteOutput(endpoint, target, now, rate, endDsp, targetExtended);
            }
            remoteScheduled = true;
        }

        private long RemoteFrameAt(double dsp, int rate) =>
            remoteStartFrame + (long)Math.Round(Math.Max(0, dsp - remoteStartDsp) * rate);

        private void PlayBufferedRemoteOutput(RadioSpeakerOutput output, BufferedAudioClip buffer,
            double now, int rate, double endDsp, bool extend)
        {
            if (output.Source == null || buffer == null) return;
            if (output.Source.clip == buffer.Clip && output.Running &&
                (now < output.StartsAt || output.Source.isPlaying))
            {
                if (extend) output.ExtendBuffered(endDsp);
                return;
            }
            double start = Math.Max(now + ScheduleLeadSeconds, remoteStartDsp);
            long frame = RemoteFrameAt(start, rate);
            if (frame < buffer.FirstFrame || frame >= buffer.WrittenThrough || endDsp <= start) return;
            output.PlayBuffered(buffer, frame, start, endDsp, true);
        }

        private bool ReadRemoteFrames(long firstFrame, float[] data, int frames)
        {
            return remoteRing != null && remoteRing.TryCopy(firstFrame, data, frames, remoteGeneration);
        }

        private bool ReadRemoteWooferFrames(long firstFrame, float[] data, int frames)
        {
            if (remoteRing == null || !remoteRing.TryCopy(firstFrame, data, frames, remoteGeneration)) return false;
            remoteWooferBass.Process(data, RemoteAudioRing.Channels, frames);
            remoteWooferLimiter.Process(data, RemoteAudioRing.Channels, frames, 1f, remoteRing.SampleRate);
            return true;
        }

        private void StopBufferedRemote()
        {
            if (remoteBuffer == null || !remotePrimed) return;
            StopBufferedRemoteOutput(builtIn);
            foreach (var endpoint in endpoints.Values) StopBufferedRemoteOutput(endpoint);
            remotePrimed = remoteScheduled = false;
            remoteWooferEndDsp = 0;
        }

        private void StopBufferedRemoteOutput(RadioSpeakerOutput output)
        {
            if (output.Source == null) return;
            if ((remoteBuffer != null && output.Source.clip == remoteBuffer.Clip) ||
                (remoteWooferBuffer != null && output.Source.clip == remoteWooferBuffer.Clip))
            {
                output.Stop(true);
                output.Source.loop = false;
            }
        }

        private void ReleaseRemoteBuffers()
        {
            StopBufferedRemote();
            remoteBuffer?.Dispose();
            remoteBuffer = null;
            remoteWooferBuffer?.Dispose();
            remoteWooferBuffer = null;
            readRemoteFrames = null;
            readRemoteWooferFrames = null;
        }

        private void ReleaseRemote()
        {
            ReleaseRemoteBuffers();
            remoteRing = null;
        }
    }
}
