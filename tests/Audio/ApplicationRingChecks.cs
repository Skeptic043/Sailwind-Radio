using System;
using SailwindRadio;
using SailwindRadio.Audio;
using UnityEngine;

// The application ring and callback-free buffered upload path between capture and Unity's native voices.
static partial class AudioChecks
{
    static void CheckApplicationRing()
    {
        const int rate = 48000;
        float held = HeldVolumes.Level * .5f;

        // A packet louder than any held session plays as silence instead of 10,000 times too loud.
        var ring = new ApplicationRing(rate);
        var packet = Packet(2048, HeldVolumes.Level * 10);
        Check(!ring.Write(packet, 2048), "an unheld packet is reported");
        ApplicationRing.CaptureWindow window;
        var copy = new float[2048 * 2];
        Check(ring.TryGetWindow(out window) && ring.TryCopy(window.FirstFrame, copy, 2048, window.Generation) && MaxAbs(copy) == 0,
            "an unheld packet plays as silence");

        var nan = Packet(2048, held);
        nan[7] = Single.NaN;
        Check(!ring.Write(nan, 2048) && Finite(nan), "a packet with NaN is silenced");

        // A held full-scale peak passes the guard.
        ring = new ApplicationRing(rate);
        Check(ring.Write(Packet(2048, HeldVolumes.Level), 2048), "a held full-scale packet passes the guard");

        // Sound marks the application as playing, and a paused player's digital silence does not.
        ring = new ApplicationRing(rate);
        ring.Write(Packet(480, 0f), 480);
        Check(!ring.Sounding, "silence is not playing");
        ring.Write(Packet(480, held), 480);
        Check(ring.Sounding, "held music is playing");

        // Smooth crossfade splice across a capture drop keeps the stream continuous without a step jump.
        ring = new ApplicationRing(rate);
        ring.Write(Stereo(1024, held, -held), 1024);
        ring.Write(Stereo(1024, -held, held), 1024, splice: true);
        Check(ring.TryGetWindow(out window) && window.EndFrame == 2048 && ring.Discontinuities == 1,
            "a capture drop records a discontinuity without resetting playback history");
        var spliced = new float[1024 * 2];
        Check(ring.TryCopy(1024, spliced, 1024, window.Generation), "spliced frames remain readable in the same generation");
        // First spliced frame stays close to previous tail (held, -held) instead of jumping straight to (-held, held).
        Check(spliced[0] > held * .9f && spliced[1] < -held * .9f && Near(spliced[2046], -held) && Near(spliced[2047], held),
            "a capture drop crossfades smoothly from the previous sample into the new packet");

        CheckPeakLimiter(rate);
        CheckBufferedApplicationHistory(rate, held);
        CheckBufferedApplicationPlayback(rate, held);
        CheckBufferedApplicationRecovery(rate, held);
        CheckBufferedApplicationAdaptiveCushion(rate, held);
        CheckApplicationPauseSync();
        CheckBufferedWooferAndLiveBoost(rate, held);
    }

    static void CheckApplicationPauseSync()
    {
        var sent = new System.Collections.Generic.List<MediaControls.Command>();
        var sync = new ApplicationPauseSync();
        // First game pause pauses a sounding app; unpause sends Play.
        sync.Tick(true, 10.0, true, true, 1000, true, c => { sent.Add(c); return true; });
        Check(sync.PausedForGame && sent.Count == 1 && sent[0] == MediaControls.Command.Pause,
            "Game pause sends Pause to a playing external app");
        sync.Tick(false, 10.2, true, true, 1200, false, c => { sent.Add(c); return true; });
        Check(!sync.PausedForGame && sent.Count == 2 && sent[1] == MediaControls.Command.Play,
            "Game unpause sends Play to resume the app");
        // Even if fade-out audio made recentSound true, sessionPlaying == false forces a Play retry.
        sync.Tick(false, 10.7, true, true, 1400, false, c => { sent.Add(c); return true; });
        Check(sent.Count == 3 && sent[2] == MediaControls.Command.Play,
            "Game unpause retries idempotent Play when the media session still reports paused");
        // Once the media session reports playing and fresh audio returns, no further retries are sent.
        sync.Tick(false, 11.2, true, true, 5000, true, c => { sent.Add(c); return true; });
        Check(sent.Count == 3, "Confirmed playing session with fresh audio cancels remaining game-unpause retries");
        // Manual PlayPause clears pending game-unpause retries.
        sync.Tick(true, 12.0, true, true, 8000, true, c => { sent.Add(c); return true; });
        sync.Tick(false, 12.1, true, true, 8200, false, c => { sent.Add(c); return true; });
        sync.ClearResume();
        sync.Tick(false, 12.7, false, false, 8200, false, c => { sent.Add(c); return true; });
        Check(sent.Count == 5, "Manual radio pause clears pending game-unpause retries");

        // A sounding app whose media session does not report Playing, such as a video in another browser tab
        // than the session found, or a player between states, is still paused rather than left running unheard.
        sent.Clear();
        var mismatch = new ApplicationPauseSync();
        mismatch.Tick(true, 20.0, true, true, 100, false, c => { sent.Add(c); return true; });
        Check(mismatch.PausedForGame && sent.Count == 1 && sent[0] == MediaControls.Command.Pause,
            "Game pause sends Pause to a sounding app even when its media session does not report Playing");
        // Sound still arriving after the fade: Pause again every half second, at most three times, then report it.
        mismatch.Tick(true, 20.5, true, true, 200, false, c => { sent.Add(c); return true; });
        Check(sent.Count == 1, "A fading app is not asked again before the settle time");
        for (double at = 21.0; at <= 22.01; at += .5)
            mismatch.Tick(true, at, true, true, 300, false, c => { sent.Add(c); return true; });
        Check(sent.Count == 4 && sent.TrueForAll(c => c == MediaControls.Command.Pause) && !mismatch.PauseFailed,
            "An app still sounding after Pause is asked again three times");
        mismatch.Tick(true, 22.5, true, true, 400, false, c => { sent.Add(c); return true; });
        mismatch.Tick(true, 23.5, true, true, 500, false, c => { sent.Add(c); return true; });
        Check(sent.Count == 4 && mismatch.PauseFailed, "An app that ignores every Pause is reported once, not asked forever");
        // Its sound was never what Pause reached, so unpausing sends no Play that could start a tab the player paused.
        mismatch.Tick(false, 24.0, true, true, 600, false, c => { sent.Add(c); return true; });
        Check(sent.Count == 4 && !mismatch.PausedForGame, "Unpausing after a Pause that did not silence the app sends no Play");
        mismatch.Reset();
        Check(!mismatch.PauseFailed, "A new capture or app starts without an earlier pause failure");
        // A Pause sent on sound alone that did silence the app is resumed on unpause.
        sent.Clear();
        var heard = new ApplicationPauseSync();
        heard.Tick(true, 50.0, true, true, 100, false, c => { sent.Add(c); return true; });
        heard.Tick(true, 51.0, true, false, 100, false, c => { sent.Add(c); return true; });
        heard.Tick(false, 51.5, false, false, 100, false, c => { sent.Add(c); return true; });
        Check(sent.Count == 2 && sent[0] == MediaControls.Command.Pause && sent[1] == MediaControls.Command.Play,
            "An app paused on sound alone that went quiet is resumed on unpause");
        // An app that went quiet after Pause is not asked again.
        sent.Clear();
        var quiet = new ApplicationPauseSync();
        quiet.Tick(true, 40.0, true, true, 100, true, c => { sent.Add(c); return true; });
        quiet.Tick(true, 41.0, true, false, 100, false, c => { sent.Add(c); return true; });
        quiet.Tick(true, 42.0, true, true, 200, false, c => { sent.Add(c); return true; });
        Check(sent.Count == 1 && !quiet.PauseFailed, "An app that stopped after Pause gets no further Pause");
        quiet.Tick(false, 43.0, false, false, 200, false, c => { sent.Add(c); return true; });
        Check(sent.Count == 2 && sent[1] == MediaControls.Command.Play, "Unpausing after a confirmed pause sends Play");
        // A silent app that is already paused gets nothing, whatever its session reports.
        sent.Clear();
        var silent = new ApplicationPauseSync();
        silent.Tick(true, 30.0, false, false, 0, false, c => { sent.Add(c); return true; });
        silent.Tick(true, 31.0, false, false, 0, null, c => { sent.Add(c); return true; });
        Check(!silent.PausedForGame && sent.Count == 0, "Game pause sends nothing to a silent, already paused app");
    }

    static void CheckBufferedApplicationRecovery(int rate, float held)
    {
        double previousTime = AudioSettings.dspTime;
        AudioSettings.dspTime = 110;
        try
        {
            var ring = new ApplicationRing(rate);
            using (var player = new RadioPlayback(new MonoBehaviour(), new RadioState { Powered = true, Volume = 1f }, _ => { }))
            {
                var radio = AudioSource.Last;
                player.SetAcoustics(new Vector3(0, 0, 0), true, 0f);
                ring.Write(Stereo(rate / 5, held, -held), rate / 5);
                player.UpdateBufferedApplication(ring, 0f);
                Check(radio.isPlaying && radio.Schedules == 0 && radio.loop,
                    "Zero-delay app audio starts directly with plain looping Play instead of filtered PlayScheduled");

                // Pause/unpause at zero delay retains the native voice with zero PlayScheduled calls.
                AudioSettings.dspTime += .05;
                player.UpdateBufferedApplication(ring, 0f);
                player.StopBufferedApplication();
                Check(!radio.isPlaying, "Pausing silences the buffered app voice");
                AudioSettings.dspTime += .20;
                player.UpdateBufferedApplication(ring, 0f);
                ring.Write(Stereo(rate / 5, held, -held), rate / 5);
                player.UpdateBufferedApplication(ring, 0f);
                Check(radio.isPlaying && radio.Schedules == 0 && radio.UnPauses == 1,
                    "Zero-delay unpause resumes the retained native voice without PlayScheduled");

                // If an external app pauses and stops sending packets, the playhead overtakes WrittenThrough,
                // pauses cleanly, and resumes immediately when packets return.
                AudioSettings.dspTime += 1.0;
                player.UpdateBufferedApplication(ring, 0f);
                Check(!radio.isPlaying, "Underrun when the app stops delivering packets pauses the voice cleanly");
                bool recovered = false;
                for (int step = 0; step < 15; step++)
                {
                    ring.Write(Stereo(480, held, -held), 480);
                    AudioSettings.dspTime += .01;
                    player.UpdateBufferedApplication(ring, 0f);
                    if (radio.isPlaying) { recovered = true; break; }
                }
                Check(recovered && radio.Schedules == 0,
                    "Returning packets resume playback immediately without PlayScheduled or dead-zone stalls");

                // Walking far away (volume 0 / virtualized) and walking back close snaps a drifted cursor immediately,
                // while an already-aligned voice returns smoothly without an extra seek.
                AudioSettings.dspTime += .05;
                ring.Write(Stereo(rate / 5, held, -held), rate / 5);
                player.UpdateBufferedApplication(ring, 0f);
                radio.volume = 0f;
                radio.isVirtual = true;
                AudioSettings.dspTime += .05;
                ring.Write(Stereo(rate / 10, held, -held), rate / 10);
                player.UpdateBufferedApplication(ring, 0f);
                int unpausesBeforeReturn = radio.UnPauses;
                int repairsBeforeReturn = player.DriftRepairs;
                radio.timeSamples = 0;
                radio.volume = .25f;
                radio.isVirtual = false;
                AudioSettings.dspTime += .02;
                ring.Write(Stereo(rate / 10, held, -held), rate / 10);
                player.UpdateBufferedApplication(ring, 0f);
                Check(radio.isPlaying && radio.Schedules == 0 &&
                    radio.UnPauses == unpausesBeforeReturn + 1 && player.DriftRepairs == repairsBeforeReturn + 1 &&
                    radio.timeSamples > 0,
                    "Returning from out-of-range virtualization snaps a drifted cursor back to live audio immediately without PlayScheduled");

                // Returning from volume 0 when the cursor is still aligned does not cause an unnecessary seek.
                int alignedSample = radio.timeSamples;
                radio.volume = 0f;
                player.UpdateBufferedApplication(ring, 0f);
                radio.volume = .25f;
                radio.timeSamples = alignedSample;
                player.UpdateBufferedApplication(ring, 0f);
                Check(radio.UnPauses == unpausesBeforeReturn + 1 && player.DriftRepairs == repairsBeforeReturn + 1,
                    "Returning from volume 0 with an already-aligned cursor does not seek unnecessarily");
            }
        }
        finally
        {
            AudioSettings.dspTime = previousTime;
        }
    }

    static void CheckBufferedApplicationAdaptiveCushion(int rate, float held)
    {
        double previousTime = AudioSettings.dspTime;
        AudioSettings.dspTime = 115;
        try
        {
            var ring = new ApplicationRing(rate);
            using (var player = new RadioPlayback(new MonoBehaviour(), new RadioState { Powered = true, Volume = 1f }, _ => { }))
            {
                var radio = AudioSource.Last;
                player.SetAcoustics(new Vector3(0, 0, 0), true, 0f);
                // Start at zero delay with a realistic ~120 ms capture lead.
                ring.Write(Stereo((int)(rate * .12), held, -held), (int)(rate * .12));
                player.UpdateBufferedApplication(ring, 0f);
                Check(radio.isPlaying && player.AppAdaptiveCushion == 0,
                    "Adaptive cushion starts at zero during healthy frame rates");

                // A 160 ms main-thread stall while the capture worker keeps feeding the ring overtakes WrittenThrough,
                // recovers on the very same tick from ring history, and steps up the adaptive cushion.
                AudioSettings.dspTime += .16;
                ring.Write(Stereo((int)(rate * .16), held, -held), (int)(rate * .16));
                player.UpdateBufferedApplication(ring, 0f);
                Check(radio.isPlaying && radio.Schedules == 0 && player.AppAdaptiveCushion >= .15,
                    "Frame-stall underrun recovers immediately from ring history and steps up the adaptive cushion");

                // Sustained single-digit FPS (~6.7 fps, 150 ms/frame) stays continuous with zero repeat underruns.
                int unpausesAfterStall = radio.UnPauses;
                for (int slowFrame = 0; slowFrame < 6; slowFrame++)
                {
                    AudioSettings.dspTime += .15;
                    ring.Write(Stereo((int)(rate * .15), held, -held), (int)(rate * .15));
                    player.UpdateBufferedApplication(ring, 0f);
                    Check(radio.isPlaying, "Sustained single-digit FPS frame stays playing under the adaptive cushion");
                }
                Check(radio.UnPauses == unpausesAfterStall,
                    "Sustained single-digit FPS produces no repeat underruns once the adaptive cushion widens");

                // Pausing resets the adaptive cushion back to zero so normal latency returns after a pause.
                player.StopBufferedApplication();
                Check(player.AppAdaptiveCushion == 0, "Pausing resets the adaptive cushion back to zero");

                // Steady ~38 fps playback batches uploads and ClearBehind into ~1 to 2 SetData calls per frame.
                player.UpdateBufferedApplication(ring, 0f);
                ring.Write(Stereo((int)(rate * .12), held, -held), (int)(rate * .12));
                player.UpdateBufferedApplication(ring, 0f);
                Check(radio.isPlaying, "Playback restarts cleanly for steady SetData batching check");
                int callsBeforeSteady = radio.clip.SetDataCalls;
                const int steadyFrames = 40;
                const int perFrameAudio = 1248; // ~26 ms at 48 kHz (~38.5 fps)
                for (int frame = 0; frame < steadyFrames; frame++)
                {
                    AudioSettings.dspTime += perFrameAudio / (double)rate;
                    ring.Write(Stereo(perFrameAudio, held, -held), perFrameAudio);
                    player.UpdateBufferedApplication(ring, 0f);
                }
                int steadySetDataCalls = radio.clip.SetDataCalls - callsBeforeSteady;
                Check(radio.isPlaying && steadySetDataCalls <= steadyFrames * 2,
                    "Steady ~38 fps playback averages at most 2 SetData calls per frame (" + steadySetDataCalls + " in " + steadyFrames + " frames)");

                // ProcessTree snapshot reads process parent links without managed ExeFile string marshaling.
                var tree = new ProcessTree();
                int selfPid = System.Diagnostics.Process.GetCurrentProcess().Id;
                Check(tree.Contains(selfPid), "ProcessTree snapshot includes the running process");
            }
        }
        finally
        {
            AudioSettings.dspTime = previousTime;
        }
    }

    static void CheckBufferedApplicationPlayback(int rate, float held)
    {
        double previousTime = AudioSettings.dspTime;
        AudioSettings.dspTime = 90;
        var ring = new ApplicationRing(rate);
        using (var player = new RadioPlayback(new MonoBehaviour(), new RadioState(), _ => { }))
        {
            var radio = AudioSource.Last;
            player.SetEndpoint(1, new Vector3(0, 0, 0), false, DeviceKind.WalnutSpeaker, 1, .5f, 0);
            var speaker = AudioSource.Last;
            ring.Write(Stereo(rate / 4, held, -held), rate / 4);
            player.UpdateBufferedApplication(ring, .5f);
            Check(!radio.isPlaying && !speaker.isPlaying, "The delayed app waits for its selected reserve");

            ring.Write(Stereo(rate / 2, held, -held), rate / 2);
            player.UpdateBufferedApplication(ring, .5f);
            Check(radio.isPlaying && speaker.isPlaying && radio.Schedules == 0 && speaker.Schedules == 0 &&
                radio.clip == speaker.clip && !radio.clip.Streaming && radio.clip.PcmRead == null &&
                radio.timeSamples == speaker.timeSamples,
                "Radio and speakers play the same callback-free looping buffered clip without PlayScheduled");

            var clip = radio.clip;
            AudioSettings.dspTime += .10;
            ring.Write(Stereo(rate / 10, held * .5f, -held * .5f), rate / 10);
            player.UpdateBufferedApplication(ring, .5f);
            Check(radio.isPlaying && speaker.isPlaying && radio.clip == clip && radio.Schedules == 0,
                "New captured audio continues seamlessly on the running looping clip");

            // Zero extra delay still uses the callback-free buffered clip with low latency and retains native voices.
            ring.Reset();
            AudioSettings.dspTime += .10;
            player.UpdateBufferedApplication(ring, 0f);
            Check(!radio.isPlaying && !speaker.isPlaying, "A new capture session invalidates the previous app's queued audio");
            ring.Write(Stereo(rate / 5, held, -held), rate / 5);
            player.UpdateBufferedApplication(ring, 0f);
            Check(radio.isPlaying && radio.Schedules == 0 && radio.UnPauses == 1 && !radio.clip.Streaming && radio.clip.PcmRead == null,
                "Zero app delay still uses the callback-free buffered clip");

            // Raising AppBufferSeconds waits to fill the new reserve without jumping backward into old audio.
            AudioSettings.dspTime += .05;
            player.UpdateBufferedApplication(ring, 1.0f);
            Check(!radio.isPlaying, "Raising app buffer waits for fresh reserve instead of replaying old audio");
            ring.Write(Stereo(rate + rate / 4, held, -held), rate + rate / 4);
            player.UpdateBufferedApplication(ring, 1.0f);
            Check(radio.isPlaying && radio.Schedules == 0 && radio.UnPauses == 2,
                "Raised app buffer starts once the full reserve is queued");

            // Pausing the game wipes the buffer so unpausing skips wake-up silence and rebuilds a full fresh reserve.
            AudioSettings.dspTime += .15;
            player.StopBufferedApplication();
            ring.Write(Stereo(rate / 20, held, -held), rate / 20); // Pre-pause tail before Spotify finishes pausing.
            player.StopBufferedApplication();
            AudioSettings.dspTime += 2.0;
            player.UpdateBufferedApplication(ring, 1.0f);
            Check(!radio.isPlaying,
                "Unpausing wipes pre-pause audio and waits to rebuild a full fresh buffer");
            // Digital silence while the external app wakes up must be skipped rather than buffered ahead of music.
            ring.Write(new float[rate * 2], rate);
            player.UpdateBufferedApplication(ring, 1.0f);
            Check(!radio.isPlaying,
                "Wake-up digital silence is skipped instead of filling the buffer with silence");
            ring.Write(Stereo(rate / 2, held, -held), rate / 2);
            player.UpdateBufferedApplication(ring, 1.0f);
            Check(!radio.isPlaying,
                "Partial fresh audio keeps building until the full delay reserve is ready");
            ring.Write(Stereo(rate * 3 / 4, held, -held), rate * 3 / 4);
            player.UpdateBufferedApplication(ring, 1.0f);
            Check(radio.isPlaying && radio.Schedules == 0 && radio.UnPauses == 3,
                "Unpausing returns to audio once the full fresh buffer reserve is rebuilt");
        }
        AudioSettings.dspTime = previousTime;
    }

    static void CheckBufferedWooferAndLiveBoost(int rate, float held)
    {
        double previousTime = AudioSettings.dspTime;
        AudioSettings.dspTime = 120;
        try
        {
            ApplicationRing.Boost = 10f;
            var ring = new ApplicationRing(rate);
            var tone = new float[rate * 2];
            for (int frame = 0; frame < rate; frame++)
                tone[frame * 2] = tone[frame * 2 + 1] = held * (float)Math.Sin(2 * Math.PI * 70 * frame / rate);
            ring.Write(tone, rate);

            using (var player = new RadioPlayback(new MonoBehaviour(), new RadioState { Powered = true, Volume = 1f }, _ => { }))
            {
                var radio = AudioSource.Last;
                player.SetEndpoint(2, new Vector3(0, 0, 0), false, DeviceKind.WalnutWoofer, 1f, 1f, 0f);
                var woofer = AudioSource.Last;
                player.UpdateBufferedApplication(ring, .5f);
                Check(radio.isPlaying && woofer.isPlaying && radio.Schedules == 0 && woofer.Schedules == 0 &&
                    radio.clip != null && woofer.clip != null && radio.clip != woofer.clip,
                    "A connected woofer receives its own pre-filtered buffered clip");
                var mainSamples = new float[radio.clip.samples * 2];
                var wooferSamples = new float[woofer.clip.samples * 2];
                radio.clip.GetData(mainSamples, 0);
                woofer.clip.GetData(wooferSamples, 0);
                Check(MaxAbs(mainSamples) <= 1f + 1e-4f && MaxAbs(mainSamples) > .5f,
                    "Boosted app audio is limited cleanly to full scale before upload");
                Check(MaxAbs(wooferSamples) <= 1f + 1e-4f && MaxAbs(wooferSamples) > .5f,
                    "Boosted woofer audio is bass-filtered and limited cleanly to full scale before upload");

                // Dropping AppVolume while queued rewrites future blocks immediately.
                ApplicationRing.Boost = .2f;
                AudioSettings.dspTime += .05;
                player.UpdateBufferedApplication(ring, .5f);
                var updated = new float[radio.clip.samples * 2];
                radio.clip.GetData(updated, 0);
                int tailStart = (radio.timeSamples + 4096) % radio.clip.samples;
                float tailPeak = 0f;
                for (int i = 0; i < 512; i++)
                {
                    int idx = ((tailStart + i) % radio.clip.samples) * 2;
                    tailPeak = Math.Max(tailPeak, Math.Abs(updated[idx]));
                }
                Check(tailPeak < .2f, "Changing App volume rewrites queued future blocks immediately");
            }
        }
        finally
        {
            ApplicationRing.Boost = 1f;
            AudioSettings.dspTime = previousTime;
        }
    }

    static void CheckBufferedApplicationHistory(int rate, float held)
    {
        var ring = new ApplicationRing(rate);
        Check(ring.Capacity >= rate * 4, "capture keeps 2.5 seconds of app delay with time for the player to catch up");
        int packetFrames = rate / 10;
        for (int packet = 1; packet <= 45; packet++)
        {
            float level = held * packet / 50;
            ring.Write(Stereo(packetFrames, level, -level), packetFrames);
        }

        ApplicationRing.CaptureWindow window;
        Check(ring.TryGetWindow(out window) && window.EndFrame == 45L * packetFrames &&
            window.FirstFrame == window.EndFrame - ring.Capacity, "capture advances monotonically and publishes its retained frame window");
        var copy = new float[8];
        Check(ring.TryCopy(window.EndFrame - rate * 5 / 2, copy, 4, window.Generation) &&
            Math.Abs(copy[0] - held * 21 / 50) < 1e-8f && copy[1] == -copy[0],
            "the delayed consumer can read guarded stereo PCM at 2.5 seconds");
        Check(ring.TryCopy(ring.Capacity - 2, copy, 4, window.Generation) &&
            Math.Abs(copy[0] - held * 40 / 50) < 1e-8f && Math.Abs(copy[4] - held * 41 / 50) < 1e-8f,
            "a delayed read crosses the storage wrap in frame order");
        Check(!ring.TryCopy(window.FirstFrame - 1, copy, 4, window.Generation), "older overwritten PCM is unavailable");
        Check(!ring.TryCopy(window.EndFrame - 3, copy, 4, window.Generation) && ring.Discontinuities == 0,
            "an incomplete read returns no PCM without recording a capture discontinuity");

        ring.Write(Stereo(packetFrames, held, -held), packetFrames, splice: true);
        ApplicationRing.CaptureWindow spliced;
        Check(ring.TryGetWindow(out spliced) && spliced.Generation == window.Generation &&
            spliced.EndFrame == window.EndFrame + packetFrames &&
            ring.Discontinuities == 1 && ring.LastPacketTimestamp > 0,
            "a spliced capture drop stays in the same generation and keeps playback continuous");

        ring.Reset();
        ApplicationRing.CaptureWindow restarted;
        Check(ring.TryGetWindow(out restarted) && restarted.Generation != spliced.Generation &&
            restarted.FirstFrame == spliced.EndFrame && restarted.EndFrame == spliced.EndFrame &&
            !ring.Sounding && ring.LastPacketTimestamp == 0 && ring.Discontinuities == 1,
            "a process restart drops stale PCM and does not count as a dropped packet");
    }

    static void CheckPeakLimiter(int rate)
    {
        // Audio under the ceiling passes untouched.
        var limiter = new PeakLimiter();
        var data = Stereo(1024, .9f, -.5f);
        limiter.Process(data, 2, 1f, rate);
        Check(data[0] == .9f && data[1] == -.5f, "the limiter leaves audio under its ceiling untouched");

        // A loud frame is turned down whole, so its channels keep their balance where a clip would flatten them.
        data = Stereo(1024, 8f, 2f);
        limiter.Process(data, 2, 4f, rate);
        Check(Near(data[2046], 4f) && Near(data[2047], 1f), "the limiter turns a whole frame down, keeping its channel balance");

        // Quieter audio right after a peak stays turned down for a moment, then recovers.
        data = Stereo(1, 2f, 2f);
        limiter.Process(data, 2, 4f, rate);
        Check(data[0] < 1.1f, "audio right after a peak stays turned down");
        data = Stereo(rate / 5, 2f, 2f);
        limiter.Process(data, 2, 4f, rate);
        // From half gain, a 200 ms release has recovered 1 - e^-1 of the way: 2 x (1 - .5 / e).
        Check(Math.Abs(data[data.Length - 1] - 1.632f) < .02f, "the limiter recovers over about 200 ms");
        data = Stereo(rate, 2f, 2f);
        limiter.Process(data, 2, 4f, rate);
        Check(data[data.Length - 1] > 1.98f, "the limiter recovers over time");

        // Damaged samples become silence instead of reaching Unity's mixer.
        data = new[] { Single.NaN, Single.PositiveInfinity, 1f, 1f };
        limiter.Process(data, 2, 4f, rate);
        Check(Finite(data) && data[0] == 0 && data[1] == 0, "the limiter silences damaged samples");
    }

    static float[] Packet(int frames, float value) => Stereo(frames, value, value);

    static float[] Stereo(int frames, float left, float right)
    {
        var samples = new float[frames * 2];
        for (int i = 0; i < samples.Length; i += 2) { samples[i] = left; samples[i + 1] = right; }
        return samples;
    }

    static float MaxAbs(float[] samples)
    {
        float peak = 0;
        foreach (float sample in samples) peak = Math.Max(peak, Math.Abs(sample));
        return peak;
    }

    static bool Finite(float[] samples)
    {
        foreach (float sample in samples) if (Single.IsNaN(sample) || Single.IsInfinity(sample)) return false;
        return true;
    }

    static bool Near(float actual, float expected) => Math.Abs(actual - expected) < 1e-4f;
}
