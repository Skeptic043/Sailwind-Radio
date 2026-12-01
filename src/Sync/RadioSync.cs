using System;
using SailwindRadio.Audio;
using SailwindRadio.Physical;

namespace SailwindRadio
{
    /// <summary>
    /// Stable, reflection-friendly synchronization contract for multiplayer/co-op mods.
    /// Uses plain BCL types so callers never need a compile-time reference to SailwindRadio.dll.
    /// </summary>
    public static class RadioSync
    {
        public const int ApiVersion = 1;

        internal interface IHostBridge
        {
            int ActiveRadioId { get; }
            int[] GetDeviceIds();
            bool TryGetDeviceState(int instanceId, out bool powered, out bool paused, out float volume,
                out float localVolume, out float bass, out bool speakerEnabled, out bool shuffle, out int[] stackedKinds);
            bool ApplyDeviceState(int instanceId, bool powered, bool paused, float volume,
                float localVolume, float bass, bool speakerEnabled, bool shuffle);
            bool ApplyStackChain(int baseInstanceId, int[] stackedKinds);
            bool TryGetTrackInfo(int radioId, out string title, out string artist, out string album);
            void ClearRecordsForJoin();
            bool ExecuteAction(int instanceId, RadioAction action);
            bool SetKnobLevel(int instanceId, RadioKnobMode mode, float level);
            bool ExecuteStack(int baseInstanceId, int heldInstanceId);
            bool ExecuteUnstack(int baseInstanceId);
            void Warn(string message);
        }

        private static IHostBridge bridge;
        private static readonly object remoteLock = new object();
        private static RemoteAudioRing remoteRing;
        private static volatile bool remoteAudioActive;
        private static volatile bool guestSession;
        private static volatile bool suppressShopRestock;
        private static Action<int, float[], int, int, long> audioTap;
        private static string remoteTitle = "", remoteArtist = "", remoteAlbum = "";
        private static int remoteTrackRadioId;

        /// <summary>True once Sailwind Radio has initialized its world and playback services.</summary>
        public static bool IsReady => bridge != null;

        /// <summary>True while a co-op mod has placed Radio into guest-controlled session mode.</summary>
        public static bool IsGuestSession => guestSession;

        /// <summary>True while guest remote audio playback is active.</summary>
        public static bool IsRemoteAudioActive => remoteAudioActive;

        /// <summary>True while shop restocking is suppressed (host-only restock in co-op).</summary>
        public static bool ShopRestockSuppressed => suppressShopRestock;

        /// <summary>Instance ID of the currently active radio (negative for a stacked radio), or 0 if none.</summary>
        public static int ActiveRadioId => bridge != null ? bridge.ActiveRadioId : 0;

        /// <summary>Raised on a guest when the player clicks a radio/speaker button instead of mutating locally.</summary>
        public static event Action<int, string> GuestActionRequested;

        /// <summary>Raised on a guest when the player scrolls a radio/speaker knob.</summary>
        public static event Action<int, string, float> GuestKnobChanged;

        /// <summary>Raised on a guest when the player tries to stack a held device onto a placed device.</summary>
        public static event Action<int, int> GuestStackRequested;

        /// <summary>Raised on a guest when the player tries to unstack the top device of a stack.</summary>
        public static event Action<int> GuestUnstackRequested;

        internal static Action<int, float[], int, int, long> AudioTapHandler => audioTap;
        internal static RemoteAudioRing RemoteRing { get { lock (remoteLock) return remoteRing; } }
        internal static int RemoteTrackRadioId => remoteTrackRadioId;
        internal static string RemoteTitle => remoteTitle;
        internal static string RemoteArtist => remoteArtist;
        internal static string RemoteAlbum => remoteAlbum;

        internal static void Attach(IHostBridge host)
        {
            bridge = host;
        }

        internal static void Detach(IHostBridge host)
        {
            if (ReferenceEquals(bridge, host))
            {
                bridge = null;
                Reset();
            }
        }

        /// <summary>Switch guest session mode on or off. Turning it off also stops remote audio.</summary>
        public static void SetRemoteSession(bool isGuest)
        {
            guestSession = isGuest;
            if (!isGuest) SetRemoteAudioActive(false);
        }

        /// <summary>Suppress or re-enable local shop restocking (for host-only restocking in co-op).</summary>
        public static void SetSuppressShopRestock(bool suppress)
        {
            suppressShopRestock = suppress;
        }

        /// <summary>Reset sync session flags, audio tap, and remote audio back to single-player defaults (event subscriptions stay attached).</summary>
        public static void Reset()
        {
            guestSession = false;
            suppressShopRestock = false;
            audioTap = null;
            SetRemoteAudioActive(false);
            remoteTitle = remoteArtist = remoteAlbum = "";
            remoteTrackRadioId = 0;
        }

        /// <summary>Returns the instance IDs of all tracked radio/speaker devices.</summary>
        public static int[] GetDeviceIds() => bridge != null ? bridge.GetDeviceIds() : Array.Empty<int>();

        /// <summary>Reads syncable state for a tracked device. Never exposes local filesystem paths.</summary>
        public static bool TryGetDeviceState(int instanceId, out bool powered, out bool paused, out float volume,
            out float localVolume, out float bass, out bool speakerEnabled, out bool shuffle, out int[] stackedKinds)
        {
            if (bridge != null)
                return bridge.TryGetDeviceState(instanceId, out powered, out paused, out volume,
                    out localVolume, out bass, out speakerEnabled, out shuffle, out stackedKinds);
            powered = paused = speakerEnabled = shuffle = false;
            volume = localVolume = bass = 0f;
            stackedKinds = Array.Empty<int>();
            return false;
        }

        /// <summary>Applies host-owned state to a device on a guest.</summary>
        public static bool ApplyDeviceState(int instanceId, bool powered, bool paused, float volume,
            float localVolume, float bass, bool speakerEnabled, bool shuffle)
        {
            return bridge != null && bridge.ApplyDeviceState(instanceId, powered, paused, volume,
                localVolume, bass, speakerEnabled, shuffle);
        }

        /// <summary>Guest-side: rebuilds a base device's stacked chain to match the host's stackedKinds.</summary>
        public static bool ApplyStackChain(int baseInstanceId, int[] stackedKinds) =>
            bridge != null && bridge.ApplyStackChain(baseInstanceId, stackedKinds);

        /// <summary>Host-side: reads the current cleaned track title, artist, and album shown on a radio.</summary>
        public static bool TryGetTrackInfo(int radioId, out string title, out string artist, out string album)
        {
            if (bridge != null) return bridge.TryGetTrackInfo(radioId, out title, out artist, out album);
            title = artist = album = "";
            return false;
        }

        /// <summary>Clears loaded radio records before applying a host snapshot on guest join.</summary>
        public static void ClearRecordsForJoin()
        {
            bridge?.ClearRecordsForJoin();
        }

        /// <summary>Host-side: executes a radio/speaker button action ("Power", "PlayPause", "Previous", "Next", "Shuffle").</summary>
        public static bool ExecuteAction(int instanceId, string action)
        {
            if (bridge == null || string.IsNullOrEmpty(action)) return false;
            if (!Enum.TryParse(action, true, out RadioAction parsed) || !Enum.IsDefined(typeof(RadioAction), parsed)) return false;
            return bridge.ExecuteAction(instanceId, parsed);
        }

        /// <summary>Host-side: applies a knob level ("Volume", "Master", "Local", "Bass", clamped 0..1).</summary>
        public static bool SetKnobLevel(int instanceId, string mode, float level)
        {
            if (bridge == null || string.IsNullOrEmpty(mode)) return false;
            if (!Enum.TryParse(mode, true, out RadioKnobMode parsed) || !Enum.IsDefined(typeof(RadioKnobMode), parsed)) return false;
            return bridge.SetKnobLevel(instanceId, parsed, level);
        }

        /// <summary>Host-side: stacks a held device onto a placed base device by instance ID.</summary>
        public static bool ExecuteStack(int baseInstanceId, int heldInstanceId) =>
            bridge != null && bridge.ExecuteStack(baseInstanceId, heldInstanceId);

        /// <summary>Host-side: unstacks the top device of a stack by base instance ID.</summary>
        public static bool ExecuteUnstack(int baseInstanceId) =>
            bridge != null && bridge.ExecuteUnstack(baseInstanceId);

        /// <summary>
        /// Host-side: registers a PCM tap receiving (radioId, interleavedStereoPcm, frameCount, sampleRate, sampleClock).
        /// Samples are normal-scale (-1..+1), pre-spatialization stereo across local files, external apps, and internet streams.
        /// Pass null to clear.
        /// </summary>
        public static void SetAudioTap(Action<int, float[], int, int, long> handler)
        {
            audioTap = handler;
        }

        /// <summary>Guest-side: enters or exits remote audio playback mode for the active radio.</summary>
        public static void SetRemoteAudioActive(bool active, int sampleRate = 48000)
        {
            lock (remoteLock)
            {
                if (!active)
                {
                    remoteAudioActive = false;
                    remoteRing?.Clear();
                    remoteRing = null;
                    return;
                }
                if (sampleRate < 8000 || sampleRate > 192000) sampleRate = 48000;
                if (remoteRing == null || remoteRing.SampleRate != sampleRate)
                    remoteRing = new RemoteAudioRing(sampleRate);
                else
                    remoteRing.Clear();
                remoteAudioActive = true;
            }
        }

        /// <summary>
        /// Guest-side: submits normal-scale (-1..+1) interleaved stereo PCM frames decoded from the host stream.
        /// Safe to call from a background decode thread or the Unity main thread.
        /// </summary>
        public static bool SubmitRemoteAudio(float[] interleavedStereoPcm, int frameCount, int sampleRate, bool discontinuity = false)
        {
            if (!remoteAudioActive || interleavedStereoPcm == null || frameCount <= 0) return false;
            lock (remoteLock)
            {
                if (!remoteAudioActive) return false;
                int rate = sampleRate >= 8000 && sampleRate <= 192000 ? sampleRate : 48000;
                if (remoteRing == null || remoteRing.SampleRate != rate)
                    remoteRing = new RemoteAudioRing(rate);
                if (frameCount > remoteRing.Capacity || frameCount > interleavedStereoPcm.Length / RemoteAudioRing.Channels)
                    return false;
                remoteRing.Write(interleavedStereoPcm, frameCount, discontinuity);
                return true;
            }
        }

        /// <summary>Guest-side: updates the active radio's display and hover text from host track metadata (thread-safe).</summary>
        public static void SetRemoteTrackInfo(int radioId, string title, string artist, string album)
        {
            lock (remoteLock)
            {
                remoteTrackRadioId = radioId;
                remoteTitle = title ?? "";
                remoteArtist = artist ?? "";
                remoteAlbum = album ?? "";
            }
        }

        internal static void ReadRemoteTrackInfo(out int radioId, out string title, out string artist, out string album)
        {
            lock (remoteLock)
            {
                radioId = remoteTrackRadioId;
                title = remoteTitle;
                artist = remoteArtist;
                album = remoteAlbum;
            }
        }

        internal static void NotifyGuestAction(int instanceId, RadioAction action) =>
            InvokeSafely(() => GuestActionRequested?.Invoke(instanceId, action.ToString()), "GuestActionRequested");

        internal static void NotifyGuestKnob(int instanceId, RadioKnobMode mode, float level) =>
            InvokeSafely(() => GuestKnobChanged?.Invoke(instanceId, mode.ToString(), level), "GuestKnobChanged");

        internal static void NotifyGuestStack(int baseInstanceId, int heldInstanceId) =>
            InvokeSafely(() => GuestStackRequested?.Invoke(baseInstanceId, heldInstanceId), "GuestStackRequested");

        internal static void NotifyGuestUnstack(int baseInstanceId) =>
            InvokeSafely(() => GuestUnstackRequested?.Invoke(baseInstanceId), "GuestUnstackRequested");

        private static void InvokeSafely(Action callback, string name)
        {
            try { callback(); }
            catch (Exception error) { bridge?.Warn("RadioSync." + name + " threw: " + error.Message); }
        }
    }
}
