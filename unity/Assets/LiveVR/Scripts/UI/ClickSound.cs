using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace LiveVR.UI
{
    /// <summary>
    /// The short click that buttons make in the headset. Pads and clips never click: the click
    /// would come first and Live's sound a moment later.
    ///
    /// The sound is the file Resources/LiveVR Click.wav. If nothing is heard, <see cref="Report"/>
    /// says what stands in the way; the settings panel shows it.
    /// </summary>
    [AutoStaticsCleanup] // Attach makes them again
    public static partial class ClickSound
    {
        const string File = "LiveVR Click";
        const float Soft = 0.30f, Loud = 1f;
        const float ReportSeconds = 6f, StallSeconds = 0.3f;

        static AudioSource _source;
        static AudioClip _clip;
        static float _playedAt = -100f;
        static double _clockThen;    // Unity's audio clock at the last click; it stands still while the audio is stopped
        static bool _clockRuns, _restarted;
        static int _volume = -1, _maxVolume; // the headset's; -1: unknown

        /// <summary>Gives the click something to play from.</summary>
        public static void Attach(GameObject to)
        {
            _source = to.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 0f; // the same from everywhere
            _clip = Resources.Load<AudioClip>(File);
            if (_clip == null) Debug.LogWarning("[LiveVR] Assets/LiveVR/Resources/" + File + ".wav is missing; buttons won't click.");
        }

        public static void Play()
        {
            if (_source == null || _clip == null || AppSettings.Click == ClickLevel.Off) return;
            NeedListener();
            _source.PlayOneShot(_clip, AppSettings.Click == ClickLevel.Loud ? Loud : Soft);
            _playedAt = Time.unscaledTime;
            _clockThen = AudioSettings.dspTime;
            _clockRuns = _restarted = false;
        }

        /// <summary>Without an audio listener in the scene, Unity plays nothing. The camera rig normally brings one.</summary>
        static void NeedListener()
        {
            foreach (var l in Object.FindObjectsByType<AudioListener>())
                if (l.isActiveAndEnabled) return;
            if (Camera.main == null) return;
            Debug.LogWarning("[LiveVR] The scene has no Audio Listener; adding one to the camera.");
            Camera.main.gameObject.AddComponent<AudioListener>();
        }

        /// <summary>Reads the headset's volume, for the report. Slow, so only when the click setting is touched.</summary>
        public static void ReadVolume()
        {
            _volume = -1;
            if (Application.platform != RuntimePlatform.Android) return;
            try
            {
                const int music = 3; // Android's STREAM_MUSIC, which apps play on
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                using var audio = activity.Call<AndroidJavaObject>("getSystemService", "audio");
                _maxVolume = audio.Call<int>("getStreamMaxVolume", music);
                _volume = audio.Call<int>("getStreamVolume", music);
            }
            catch (System.Exception e) { Debug.LogWarning("[LiveVR] Couldn't read the headset's volume: " + e.Message); }
        }

        /// <summary>
        /// What became of the last click, for a few seconds after it, or "". If Unity's audio has
        /// stopped, this starts it again. Call it every frame while it shows.
        /// </summary>
        public static string Report()
        {
            if (AppSettings.Click == ClickLevel.Off) return "";
            if (_source == null || _clip == null) return "The click's sound file is missing";
            float since = Time.unscaledTime - _playedAt;
            if (since > ReportSeconds) return "";
            if (AudioSettings.dspTime != _clockThen && !_restarted) _clockRuns = true;
            if (!_clockRuns && since > StallSeconds)
            {
                if (!_restarted)
                {
                    _restarted = true;
                    Debug.LogWarning("[LiveVR] Unity's audio had stopped; restarting it.");
                    AudioSettings.Reset(AudioSettings.GetConfiguration());
                }
                return "Sound had stopped. Restarted: press again";
            }
            if (AudioListener.pause || AudioListener.volume <= 0f) return "Sound is muted in Unity";
            if (_volume == 0) return "The headset's volume is at 0";
            return _volume > 0 ? $"Playing. Headset volume {_volume} of {_maxVolume}" : "Playing";
        }
    }
}
