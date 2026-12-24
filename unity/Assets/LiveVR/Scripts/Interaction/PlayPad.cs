using LiveVR.UI;
using TMPro;
using UnityEngine;

namespace LiveVR.Interaction
{
    /// <summary>
    /// One pad of the drum and note pads: a PokeTarget with a name, a velocity bar, and marks
    /// for what it is doing. The panel decides what it plays and how it looks; this only draws.
    /// </summary>
    [RequireComponent(typeof(PokeTarget))]
    public class PlayPad : MonoBehaviour
    {
        public const float Size = 0.040f;
        const float BarW = 0.032f, BarH = 0.0036f, BarFromEdge = 0.0057f; // the bar's middle, from the pad's near edge
        const float ArrowSize = 0.005f;

        static readonly Color Dark = new Color(0.06f, 0.07f, 0.08f);

        public struct State
        {
            public bool Exists;         // false: only an outline
            public Color Color;
            public string Name;
            public bool NameAtTop;      // drums carry their name at the top, notes at the bottom
            public string Tag;          // a small word at the top, e.g. "Original"
            public float Bar;           // 0..1, how full the velocity bar is; negative: no bar
            public Color BarColor;
            public string Number;       // the velocity while it is being set, or null
            public bool Held;           // a finger is on it, or drags its velocity
            public bool Glowing;        // Live plays it, or another pad with the same note is held
            public bool Selected;
            public float Dim;
        }

        public PokeTarget Target { get; private set; }
        public VelocityDrag Drag { get; private set; }

        MeshRenderer _outline, _rim, _ring, _bar, _fill, _up, _down;
        TextMeshPro _name, _tag, _number;

        public static PlayPad Create(Transform parent, string name, Vector3 at, float thickness)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            var target = go.AddComponent<PokeTarget>();
            target.size = new Vector2(Size, Size);
            target.thickness = thickness;
            target.hoverTint = false; // the rim shows it
            target.lit = 0.7f;        // full color; see PokeTarget.UpdateVisual
            var pad = go.AddComponent<PlayPad>();
            pad.Target = target;
            pad.Build();

            var drag = new GameObject(name + " velocity");
            drag.transform.SetParent(parent, false);
            drag.transform.localPosition = at;
            pad.Drag = drag.AddComponent<VelocityDrag>();
            pad.Drag.size = target.size;
            pad.Drag.min = 1f;
            pad.Drag.max = 127f;
            pad.Drag.dragTravel = 0.127f; // 1 mm for each step
            drag.SetActive(false);
            return pad;
        }

        void Build()
        {
            var face = Target.Face;
            _outline = Look.Shape(face, "Outline", ShapeMesh.Frame(Size, Size, 0.0006f), Look.Outline);
            _rim = Look.Shape(face, "Rim", ShapeMesh.Frame(Size + 0.0024f, Size + 0.0024f, 0.0012f), Look.Cyan, 0.0006f);
            _ring = Look.Shape(face, "Selected ring", ShapeMesh.Frame(0.0456f, 0.0456f, 0.0013f), Look.Cyan);
            float barZ = -Size / 2f + BarFromEdge;
            _bar = Look.Shape(face, "Velocity track", ShapeMesh.Box(BarW, BarH), Color.white);
            _bar.transform.localPosition += new Vector3(0, 0, barZ);
            _fill = Look.Shape(face, "Velocity", ShapeMesh.Box(1f, BarH), Color.white, 0.0007f);
            _fill.transform.localPosition += new Vector3(0, 0, barZ);
            _up = Arrow("Drag up", 1f, 0.004f);
            _down = Arrow("Drag down", -1f, -0.004f);
            _name = Look.Label(face, "Name", Vector3.zero, new Vector2(Size - 0.003f, 0.010f), 0.0042f, TextAlignmentOptions.Center, Dark);
            _tag = Look.Label(face, "Tag", new Vector3(0, 0, Size / 2f - 0.009f), new Vector2(Size - 0.003f, 0.008f), 0.0038f, TextAlignmentOptions.Center, Dark);
            _number = Look.Label(face, "Velocity number", Vector3.zero, new Vector2(Size, 0.014f), 0.0088f, TextAlignmentOptions.Center, Dark);
        }

        MeshRenderer Arrow(string name, float way, float z)
        {
            var r = Look.Shape(Target.Face, name, ShapeMesh.Triangle(ArrowSize, new Vector2(0, way)), Dark);
            r.transform.localPosition += new Vector3(Size / 2f - 0.0045f, 0, z);
            return r;
        }

        public void Show(in State s)
        {
            bool near = Target.IsHovered || (Drag.isActiveAndEnabled && Drag.IsHovered);
            Color body = s.Held || s.Glowing ? Color.Lerp(s.Color, Color.white, 0.35f) : s.Color * (near ? 0.92f : 0.84f);
            Target.showBody = s.Exists;
            Target.baseColor = body * s.Dim;
            Color ink = Look.TextOn(body) * s.Dim;

            _outline.enabled = !s.Exists;
            Look.SetColor(_outline, Look.Outline * s.Dim);
            _rim.enabled = s.Exists && (near || s.Held || s.Glowing);
            Look.SetColor(_rim, (s.Held ? Color.white : s.Glowing ? s.Color : Look.Cyan) * s.Dim);
            _ring.enabled = s.Selected;
            Look.SetColor(_ring, Look.Cyan * s.Dim);

            bool number = s.Exists && s.Number != null, bar = s.Exists && s.Bar >= 0f;
            _bar.enabled = bar;
            _fill.enabled = bar && s.Bar > 0f;
            if (bar)
            {
                Look.SetColor(_bar, Color.Lerp(body, Dark, 0.5f) * s.Dim);
                Look.SetColor(_fill, s.BarColor * s.Dim);
                float w = BarW * Mathf.Clamp01(s.Bar);
                var at = _fill.transform.localPosition;
                _fill.transform.localScale = new Vector3(w, 1f, 1f);
                _fill.transform.localPosition = new Vector3((w - BarW) / 2f, at.y, at.z);
            }

            float nameZ = s.NameAtTop || number ? Size / 2f - 0.0072f : -Size / 2f + 0.009f;
            var nameAt = _name.transform.localPosition;
            _name.transform.localPosition = new Vector3(0, nameAt.y, nameZ);
            _name.fontSize = (s.NameAtTop ? 0.0040f : 0.0056f) / 0.07f; // as in Look.Label
            Write(_name, s.Exists ? s.Name : "", ink);
            Write(_tag, s.Exists && !number ? s.Tag : "", ink);
            Write(_number, number ? s.Number : "", ink);
            _up.enabled = _down.enabled = number;
            Look.SetColor(_up, ink);
            Look.SetColor(_down, ink);
        }

        static void Write(TextMeshPro t, string s, Color c)
        {
            s ??= "";
            if (t.text != s) t.text = s;
            t.color = c;
        }
    }
}
