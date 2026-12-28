using System;
using LiveVR.Net;
using LiveVR.UI;
using TMPro;
using UnityEngine;

namespace LiveVR.Interaction
{
    /// <summary>
    /// One clip slot in the session ring. Shows Live's state; press to launch.
    ///
    /// States follow the spec's design language, each differing in brightness, motion and
    /// icon, not hue alone: Empty = outline only (a faint plus on an armed track, where a
    /// tap records). Stopped = 45% brightness with a play mark. Queued = blinks on the beat
    /// with a white outline. Playing = full brightness, glow, and a white ring that fills
    /// once per loop. Recording = red with a white dot.
    /// </summary>
    [RequireComponent(typeof(PokeTarget))]
    public class ClipTile : MonoBehaviour
    {
        public LiveClient live;
        public int column, row;
        [Tooltip("Show the clip name and state icons (the Phase 0 spike tiles leave them off).")]
        public bool decorate = true;
        [Tooltip("Label cap height, meters.")]
        public float capHeight = 0.0035f;

        /// <summary>Asked first at each press. True: an editing action took it, so the clip doesn't launch.</summary>
        public Func<int, int, bool> Taken;
        /// <summary>What the editing actions show on this tile.</summary>
        public struct Editing
        {
            public bool Lit;     // an action waits for a clip
            public bool Can;     // and can act on this one
            public bool Going;   // it goes with its scene if the finger stays
            public bool Flash;   // just made or changed
            public float Fill;   // 0..1 of the hold to delete
        }
        [NonSerialized] public Editing edit;

        const float RingRadius = 0.0034f, RingLine = 0.0011f;

        PokeTarget _target;
        MeshRenderer _outline, _fill, _play, _dot, _plus, _ringBack, _ring;
        Mesh _arc;
        float _arcShown = -1f;
        TextMeshPro _name;

        void Awake()
        {
            _target = GetComponent<PokeTarget>();
            _target.Pressed += () =>
            {
                if (Taken == null || !Taken(column, row)) live?.PressClip(column, row);
            };
        }

        void Start()
        {
            if (!decorate) return;
            var face = _target.Face;
            float w = _target.size.x, d = _target.size.y;
            _outline = Look.Shape(face, "Outline", ShapeMesh.Frame(w, d, 0.0012f), Look.Outline, 0.0005f);
            _fill = Look.HoldFill(face);
            var iconAt = new Vector3(-w / 2f + 0.0065f, 0, -d / 2f + 0.0065f);
            _play = Look.Shape(face, "Play mark", ShapeMesh.Triangle(0.0055f, new Vector2(1, 0)), Color.white);
            _play.transform.localPosition += iconAt;
            _dot = Look.Shape(face, "Record dot", ShapeMesh.Disc(0.0028f), Color.white);
            _dot.transform.localPosition += iconAt;
            var fullRing = new Mesh { name = "Loop ring track" };
            ShapeMesh.Arc(fullRing, RingRadius, RingLine, 1f);
            _ringBack = Look.Shape(face, "Loop ring track", fullRing, Color.white);
            _ringBack.transform.localPosition += iconAt;
            _arc = new Mesh { name = "Loop ring fill" };
            _ring = Look.Shape(face, "Loop ring fill", _arc, Color.white, 0.0006f);
            _ring.transform.localPosition += iconAt;
            _plus = Look.Shape(face, "Record here", ShapeMesh.Plus(0.007f, 0.0012f), Look.Outline);
            _name = Look.Label(face, "Name", new Vector3(0.001f, 0, d / 2f - 0.0065f), new Vector2(w - 0.005f, 0.008f),
                capHeight, TextAlignmentOptions.Left, Look.Text);
        }

        /// <summary>0..1 brightness of the whole tile, e.g. 0.4 while Live is disconnected.</summary>
        public float dim = 1f;

        void Update()
        {
            if (live == null || live.Clips == null || column >= live.width || row >= live.height) return;
            var info = live.Clips[column, row];
            var track = live.Tracks != null && column < live.Tracks.Length ? live.Tracks[column] : default;
            Color color = LiveClient.ToColor(info.Rgb);
            float lit = 0f;
            bool body = true, outline = false, play = false, dot = false, ring = false, plus = false;
            Color outlineColor = Look.Outline;

            bool beatOn = BeatBlink();
            switch (info.State)
            {
                case LiveClient.ClipState.Empty:
                    body = !decorate; // the spike tiles have no outline, so keep a dark block there
                    color = new Color(0.12f, 0.12f, 0.14f);
                    outline = true;
                    plus = track.Arm == 1;
                    break;
                case LiveClient.ClipState.Stopped:
                    color *= 0.45f;
                    play = true;
                    break;
                case LiveClient.ClipState.Queued:
                    color *= beatOn ? 1f : 0.45f;
                    lit = beatOn ? 0.6f : 0f;
                    outline = true;
                    outlineColor = Color.white;
                    play = true;
                    break;
                case LiveClient.ClipState.Playing:
                    lit = 1f;
                    ring = true;
                    break;
                case LiveClient.ClipState.Recording:
                    color = Look.Record;
                    lit = 1f;
                    dot = true;
                    break;
            }
            bool pick = live.PickingClip && live.CanPick(column, row);
            if (pick) plus = info.State == LiveClient.ClipState.Empty; // a press makes a new clip here
            if (_target.IsHovered || pick) { outline = true; outlineColor = pick && _target.IsHovered ? Color.white : Look.Cyan; } // hover: cyan rim, never a clip state
            else if (InSequencer && info.State != LiveClient.ClipState.Queued) { outline = true; outlineColor = Color.white; }
            if (live.PickingClip && !pick) color *= 0.5f;
            float dim = this.dim;
            if (edit.Lit)
            {
                outline |= edit.Can;
                if (edit.Can) outlineColor = _target.IsHovered ? Color.white : Look.Cyan;
                else
                {
                    dim *= 0.35f;
                    if (info.State == LiveClient.ClipState.Empty) outlineColor = Look.Outline;
                    else outline = false;
                }
            }
            if (edit.Going || edit.Flash) { outline = true; outlineColor = edit.Flash ? Color.white : Look.Cyan; }
            color.a = 1f;
            _target.showBody = body;
            _target.baseColor = color * dim;
            _target.lit = lit * dim;
            if (!decorate) return;

            Color ink = Look.TextOn(edit.Fill > 0.45f ? Look.Cyan : color);
            Look.ShowHold(_fill, edit.Fill, _target.size, Look.Cyan * dim);
            Show(_outline, outline, outlineColor * dim);
            Show(_play, play, ink * dim);
            Show(_dot, dot, Color.white * dim);
            Show(_plus, plus, (_target.IsHovered || pick ? Look.Cyan : Look.Outline) * dim);
            Show(_ringBack, ring, Color.Lerp(color, ink, 0.3f) * dim);
            Show(_ring, ring, ink * dim);
            if (ring)
            {
                float f = live.ClipProgressNow(column, row);
                if (Mathf.Abs(f - _arcShown) > 0.004f)
                {
                    ShapeMesh.Arc(_arc, RingRadius, RingLine, Mathf.Max(0.02f, f));
                    _arcShown = f;
                }
            }
            if (_name != null)
            {
                string n = info.State == LiveClient.ClipState.Empty ? "" : info.Name;
                if (_name.text != n) _name.text = n;
                _name.color = ink * dim;
            }
        }

        /// <summary>The step sequencer has this clip open.</summary>
        bool InSequencer => live.StepsKnown && live.Steps.Exists
            && live.Steps.TrackIndex == live.TrackOffset + column && live.Steps.SceneIndex == live.SceneOffset + row;

        bool BeatBlink()
        {
            float phase = live.BeatPhase();
            if (phase < 0f) phase = Mathf.Repeat(Time.unscaledTime * 2f, 1f); // transport stopped: 2 Hz
            return phase < 0.5f;
        }

        static void Show(Renderer r, bool on, Color c)
        {
            if (r == null) return;
            if (r.enabled != on) r.enabled = on;
            if (on) Look.SetColor(r, c);
        }
    }
}
