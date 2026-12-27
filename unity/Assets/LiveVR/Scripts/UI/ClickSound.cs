using UnityEngine;

namespace LiveVR.UI
{
    /// <summary>
    /// The short click that buttons make in the headset. Pads and clips never click: the click
    /// would come first and Live's sound a moment later.
    /// </summary>
    public static class ClickSound
    {
        const int Rate = 48000;
        const float Seconds = 0.035f, Pitch = 1900f;
        const float Soft = 0.10f, Loud = 0.40f;

        static AudioSource _source;
        static AudioClip _clip;
        static float[] _samples;

        /// <summary>Gives the click something to play from.</summary>
        public static void Attach(GameObject to)
        {
            _source = to.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 0f; // the same from everywhere
            _samples = Samples();
        }

        /// <summary>A soft tone that drops a little and fades out.</summary>
        static float[] Samples()
        {
            var samples = new float[(int)(Rate * Seconds)];
            float phase = 0f;
            for (int i = 0; i < samples.Length; i++)
            {
                float t = i / (float)samples.Length;
                phase += Pitch * Mathf.Lerp(1.6f, 1f, t) / Rate;
                float triangle = 4f * Mathf.Abs(Mathf.Repeat(phase, 1f) - 0.5f) - 1f;
                samples[i] = triangle * Mathf.Exp(-6f * t) * (1f - t) * Mathf.Clamp01(i / 48f); // 1 ms in, so it doesn't crackle
            }
            return samples;
        }

        /// <summary>Without an audio listener in the scene, Unity plays nothing. The camera rig normally brings one.</summary>
        static void NeedListener()
        {
            foreach (var l in Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None))
                if (l.isActiveAndEnabled) return;
            if (Camera.main == null) return;
            Debug.LogWarning("[LiveVR] The scene has no Audio Listener; adding one to the camera.");
            Camera.main.gameObject.AddComponent<AudioListener>();
        }

        public static void Play()
        {
            if (_source == null || AppSettings.Click == ClickLevel.Off) return;
            NeedListener();
            // Made anew for each click. A sound made in code can go silent for good when the headset
            // changes its audio output, e.g. for headphones; this one is so short that it costs nothing.
            if (_clip != null) Object.Destroy(_clip);
            _clip = AudioClip.Create("Click", _samples.Length, 1, Rate, false);
            _clip.SetData(_samples, 0);
            _source.PlayOneShot(_clip, AppSettings.Click == ClickLevel.Loud ? Loud : Soft);
        }
    }
}
