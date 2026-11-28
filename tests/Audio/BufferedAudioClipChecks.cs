using System;
using SailwindRadio.Audio;
using UnityEngine;

static partial class AudioChecks
{
    static void CheckBufferedAudioClip()
    {
        AudioClip clip;
        using (var buffer = new BufferedAudioClip("PCM fixture", 48000, 2, 7, 4))
        {
            clip = buffer.Clip;
            Check(clip.samples == 8 && clip.channels == 2 && clip.frequency == 48000 &&
                !clip.Streaming && clip.PcmRead == null && clip.PcmSetPosition == null,
                "Buffer creates a bounded clip with no managed PCM callbacks");

            buffer.Reset(37);
            float[] scratch = null;
            int reads = 0;
            BufferedAudioClip.ReadFrames read = (first, data, frames) =>
            {
                if (scratch == null) scratch = data;
                Check(ReferenceEquals(data, scratch), "Uploads reuse one staging block");
                reads++;
                for (int i = 0; i < frames; i++)
                {
                    data[2 * i] = (first + i) / 1000f;
                    data[2 * i + 1] = -(first + i) / 1000f;
                }
                return true;
            };

            Check(!buffer.TryAppend(37, 4, (first, data, frames) => false) && buffer.WrittenThrough == 37,
                "Missing PCM leaves the published clip extent at the same frame so the upload can be retried");
            Check(buffer.TryAppend(37, 4, read) && buffer.TryAppend(37, 4, read) && buffer.WrittenThrough == 45,
                "A saved nonzero song position starts a continuous clip timeline");
            Check(!buffer.TryAppend(40, 4, read) && reads == 2 && buffer.WrittenThrough == 45,
                "Refill cannot overwrite even one frame still retained for scheduled voices");
            Check(buffer.TryAppend(41, 4, read) && buffer.FirstFrame == 41 && buffer.WrittenThrough == 49 &&
                buffer.ClipFrame(41) == 4 && buffer.ClipFrame(45) == 0,
                "The next block wraps once the earlier PCM has been consumed");
            var ringData = new float[16];
            Check(clip.GetData(ringData, 0), "The clip contains uploaded PCM");
            Check(ringData[0] == .045f && ringData[1] == -.045f && ringData[8] == .041f && ringData[9] == -.041f,
                "Wrapping replaces only the released block and preserves stereo samples");

            buffer.Reset(50);
            Check(buffer.FirstFrame == 50 && buffer.WrittenThrough == 50 && buffer.ClipFrame(50) == 0,
                "Rebasing invalidates the previous playback extent and starts a new timeline at clip frame zero");
            Check(buffer.TryAppend(50, 2, read) && buffer.WrittenThrough == 52,
                "A short tail publishes only real source frames");
            Check(clip.GetData(ringData, 0) && ringData[0] == .050f && ringData[1] == -.050f &&
                ringData[2] == .051f && ringData[3] == -.051f && ringData[4] == 0 && ringData[7] == 0,
                "The final short block clears its unused frames instead of replaying old samples");
        }
        Check(clip.Destroyed, "Disposing the shared buffer releases the Unity clip");

        // Batched uploads and batched clears preserve stereo samples across wrap boundaries in fewer SetData calls.
        using (var batched = new BufferedAudioClip("Batched PCM fixture", 48000, 2, 10240, 512))
        {
            batched.Reset(0);
            BufferedAudioClip.ReadFrames ramp = (first, data, frames) =>
            {
                for (int i = 0; i < frames; i++)
                {
                    data[2 * i] = (first + i) / 10000f;
                    data[2 * i + 1] = -(first + i) / 10000f;
                }
                return true;
            };
            int callsBefore = batched.Clip.SetDataCalls;
            int uploaded = batched.TryAppendBatch(0, 4500, ramp);
            Check(uploaded == 4096 && batched.WrittenThrough == 4096 && batched.Clip.SetDataCalls == callsBefore + 1,
                "TryAppendBatch uploads the largest preallocated multiple in one SetData call");

            // Advance near the end of the 10240-frame clip and verify a batched upload wraps cleanly.
            Check(batched.TryAppendBatch(0, 4096, ramp) == 4096 && batched.WrittenThrough == 8192,
                "Second batched upload reaches 8192 frames");
            int wrapUploaded = batched.TryAppendBatch(6144, 4096, ramp);
            Check(wrapUploaded == 4096 && batched.WrittenThrough == 12288 && batched.FirstFrame == 2048,
                "Batched upload wraps cleanly across the clip boundary when retainFrom permits");
            var verify = new float[batched.CapacityFrames * 2];
            Check(batched.Clip.GetData(verify, 0), "Wrapped batched clip data is readable");
            int wrappedEndOffset = batched.ClipFrame(12287) * 2;
            Check(Math.Abs(verify[wrappedEndOffset] - 1.2287f) < 1e-4f &&
                Math.Abs(verify[wrappedEndOffset + 1] + 1.2287f) < 1e-4f,
                "Wrapped batched upload preserves exact stereo samples");

            int clearCallsBefore = batched.Clip.SetDataCalls;
            int cleared = batched.ClearSpan(2048, 4608);
            Check(cleared == 4608 && batched.Clip.SetDataCalls == clearCallsBefore + 2,
                "ClearSpan clears 4096 + 512 frames in 2 SetData calls instead of 9");
            Check(batched.Clip.GetData(verify, 0) && verify[batched.ClipFrame(2048) * 2] == 0f &&
                verify[batched.ClipFrame(6655) * 2] == 0f,
                "ClearSpan zeroes the requested frame range");
        }
    }
}
