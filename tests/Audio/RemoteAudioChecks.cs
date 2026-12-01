using System;
using System.Threading;
using SailwindRadio;
using SailwindRadio.Audio;
using UnityEngine;

static partial class AudioChecks
{
    static void CheckRemoteAudioAndHostTap()
    {
        // 1. RemoteAudioRing accepts full-scale (-1..+1) stereo PCM without held-volume rejection.
        {
            var ring = new RemoteAudioRing(48000);
            float[] input = new float[1024 * RemoteAudioRing.Channels];
            for (int i = 0; i < 1024; i++)
            {
                input[i * 2] = 0.9f;
                input[i * 2 + 1] = -0.85f;
            }
            input[0] = float.NaN;
            input[1] = float.PositiveInfinity;
            ring.Write(input, 1024);
            Check(ring.TryGetWindow(out var window) && window.FirstFrame == 0 && window.EndFrame == 1024,
                "RemoteAudioRing exposes written frame window");

            float[] output = new float[1024 * RemoteAudioRing.Channels];
            Check(ring.TryCopy(0, output, 1024, window.Generation), "RemoteAudioRing copies written frames");
            Check(output[0] == 0f && output[1] == 0f, "RemoteAudioRing sanitizes NaN and Infinity to silence");
            Check(Math.Abs(output[2] - 0.9f) < 1e-5f && Math.Abs(output[3] - (-0.85f)) < 1e-5f,
                "RemoteAudioRing preserves full-scale stereo PCM without held-volume attenuation or rejection");

            // Discontinuity crossfades smoothly from last sample instead of hard-stepping.
            float[] next = new float[512 * RemoteAudioRing.Channels];
            for (int i = 0; i < 512; i++) { next[i * 2] = -0.5f; next[i * 2 + 1] = 0.5f; }
            ring.Write(next, 512, discontinuity: true);
            float[] spliced = new float[512 * RemoteAudioRing.Channels];
            Check(ring.TryCopy(1024, spliced, 512, window.Generation), "RemoteAudioRing copies spliced frames");
            Check(spliced[0] > 0.5f && Math.Abs(spliced[511 * 2] - (-0.5f)) < 1e-5f,
                "RemoteAudioRing crossfades across discontinuity");

            ring.Clear();
            Check(!ring.TryGetWindow(out _), "RemoteAudioRing Clear hides prior frames");
            Check(!ring.TryCopy(0, output, 512, window.Generation), "RemoteAudioRing rejects stale generation after Clear");
        }

        // 2. RadioPlayback remote mode plays full-scale PCM through built-in + woofer and restores cleanly.
        {
            var ring = new RemoteAudioRing(48000);
            var state = new RadioState { TrackPath = "local-song.mp3", PositionSeconds = 12.5, Powered = true, Volume = 0.8f };
            int warnings = 0;
            using (var player = new RadioPlayback(new MonoBehaviour(), state, _ => warnings++))
            {
                player.SetRemoteInput(ring);
                Check(player.HasRemoteInput, "RadioPlayback enters remote input mode");
                Check(player.NamesTrack, "Remote input radio still reports NamesTrack while powered");

                // Write ~100 ms of 48 kHz stereo PCM (4800 frames).
                float[] pcm = new float[4800 * 2];
                for (int i = 0; i < 4800; i++)
                {
                    float v = 0.6f * (float)Math.Sin(2.0 * Math.PI * 100.0 * i / 48000.0);
                    pcm[i * 2] = v;
                    pcm[i * 2 + 1] = v;
                }
                ring.Write(pcm, 4800);

                AudioSettings.dspTime = 200;
                player.BeginEndpoints();
                player.SetEndpoint(99, new Vector3(1, 0, 0), false, DeviceKind.WalnutWoofer, 1f, 0.8f, 0f);
                player.EndEndpoints();
                player.Tick(new Vector3(0, 0, 0), false);

                Check(player.Status == "Playing", "Remote audio playback reaches Playing status once frames arrive");
                Check(player.Audible(false), "Remote audio playback reports Audible while playing");

                // Suspending stops remote playback cleanly.
                player.Tick(new Vector3(0, 0, 0), true);
                Check(player.Status == "Suspended" && !player.Audible(true), "Remote audio suspends cleanly");

                // Exiting remote mode leaves saved track path and position intact.
                player.SetRemoteInput(null);
                Check(!player.HasRemoteInput, "RadioPlayback exits remote input mode");
                Check(state.TrackPath == "local-song.mp3" && Math.Abs(state.PositionSeconds - 12.5) < 1e-6,
                    "Remote audio mode never overwrites local TrackPath or PositionSeconds");
                Check(warnings == 0, "Remote audio lifecycle produces no warnings");
            }
        }

        // 3. Host PCM tap receives stereo frames from mono local track and isolates tap exceptions.
        {
            string path = WriteHeldTrack("tap-fixture.fake");
            FakeDecoder.Hold.Set();
            var state = new RadioState { TrackPath = path, PositionSeconds = 0, Powered = true };
            int tapCalls = 0, tapRadioId = 0, tapRate = 0, tapFrames = 0, warnings = 0;
            using (var player = new RadioPlayback(new MonoBehaviour(), state, _ => warnings++))
            {
                player.TapRadioId = 42;
                player.AudioTap = (id, pcm, frames, rate, clock) =>
                {
                    tapCalls++;
                    tapRadioId = id;
                    tapRate = rate;
                    tapFrames += frames;
                    Check(pcm.Length >= frames * 2, "Host PCM tap always provides interleaved stereo buffer");
                    if (tapCalls == 1) throw new InvalidOperationException("simulated co-op tap failure");
                };
                AudioSettings.dspTime = 300;
                for (int i = 0; i < 60 && tapCalls == 0; i++)
                {
                    AudioSettings.dspTime += 0.02;
                    player.Tick(new Vector3(0, 0, 0), false);
                    Thread.Sleep(5);
                }
                Check(tapCalls > 0 && tapRadioId == 42 && tapRate == 48000 && tapFrames > 0,
                    "Host PCM tap receives stereo frames from local playback");
                Check(warnings == 1, "Faulting external AudioTap warns once without breaking local playback");
                Check(!player.LoadFailed, "Faulting external AudioTap does not fail RadioPlayback");
            }
        }
    }
}
