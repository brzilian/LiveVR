using LiveVR.Net;
using UnityEngine;

namespace LiveVR.Interaction
{
    /// <summary>One clip slot in the session window. Shows Live's state; press to launch.</summary>
    [RequireComponent(typeof(PokeTarget))]
    public class ClipTile : MonoBehaviour
    {
        public LiveClient live;
        public int column, row;

        PokeTarget _target;

        void Awake()
        {
            _target = GetComponent<PokeTarget>();
            _target.Pressed += () => live?.FireClip(column, row);
        }

        void Update()
        {
            if (live == null || live.Clips == null) return;
            var info = live.Clips[column, row];
            Color color = LiveClient.ToColor(info.Rgb);
            float lit = 0f;
            switch (info.State)
            {
                case LiveClient.ClipState.Empty:
                    color = new Color(0.12f, 0.12f, 0.14f);
                    break;
                case LiveClient.ClipState.Stopped:
                    color *= 0.45f;
                    break;
                case LiveClient.ClipState.Queued:
                    // Blink twice a second until Live starts it.
                    lit = Mathf.Repeat(Time.unscaledTime * 2f, 1f) < 0.5f ? 1f : 0f;
                    color *= lit > 0 ? 1f : 0.45f;
                    break;
                case LiveClient.ClipState.Playing:
                    lit = 1f;
                    break;
                case LiveClient.ClipState.Recording:
                    color = new Color(0.9f, 0.15f, 0.15f);
                    lit = 1f;
                    break;
            }
            _target.baseColor = color;
            _target.lit = lit;
        }
    }
}
