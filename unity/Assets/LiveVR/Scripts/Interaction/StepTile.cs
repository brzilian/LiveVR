using LiveVR.UI;
using TMPro;
using UnityEngine;

namespace LiveVR.Interaction
{
    /// <summary>
    /// One step of the step sequencer: a PokeTarget that shows its note. The panel decides what
    /// that is; this only draws. How high it is filled is the velocity, stripes are a chance under
    /// 100%, a band is a longer note from an earlier step, a white dot is another sound's note.
    /// </summary>
    [RequireComponent(typeof(PokeTarget))]
    public class StepTile : MonoBehaviour
    {
        const float BandDepth = 0.009f, HeadDepth = 0.0036f, RimLine = 0.0010f;
        const float ChipDepth = 0.013f, ChipZ = 0.0000f, NumberCap = 0.0063f; // the chip's middle is the step's
        const float StripeLine = 0.0016f, StripeGap = 0.0016f;

        static readonly Color Dark = new Color32(0x10, 0x11, 0x14, 0xFF);
        static readonly Color Plain = new Color32(0x36, 0x3A, 0x42, 0xFF), OnBeat = new Color32(0x55, 0x5B, 0x66, 0xFF);
        static readonly Color PastEnd = new Color32(0x4A, 0x4E, 0x57, 0xFF);

        public struct State
        {
            public bool Exists;      // false: past the end of the clip, only an outline
            public bool Light;       // the first and fifth in a row
            public Color Color;      // the sound's
            public float Fill;       // 0..1, 0: no note
            public bool Striped, Muted;
            public float Tail;       // 0..1, how much of the step an earlier note still covers
            public bool TailJoins;   // the band comes from the step to the left
            public bool Other;
            public bool Playhead;
            public string Number;    // what is being set, or null
            public bool Held;
            public float Dim;
        }

        public PokeTarget Target { get; private set; }
        public VelocityDrag Drag { get; private set; }

        float _size, _gap;
        MeshRenderer _outline, _rim, _fill, _stripes, _band, _dot, _head, _chip;
        Mesh _stripeMesh;
        float _stripesFor = -1f;
        TextMeshPro _number;

        public static StepTile Create(Transform parent, string name, Vector3 at, float size, float gap, float thickness)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            var target = go.AddComponent<PokeTarget>();
            target.size = new Vector2(size, size);
            target.thickness = thickness;
            target.margin = 0.003f;       // with 8 mm between them, neighbors' touch areas don't overlap
            target.hoverTint = false;     // the rim shows it
            target.tap.predict = false;   // the right step matters more here than a few milliseconds
            target.lit = 0.7f;            // full color; see PokeTarget.UpdateVisual
            var tile = go.AddComponent<StepTile>();
            tile.Target = target;
            tile._size = size;
            tile._gap = gap;
            tile.Build();

            var drag = new GameObject(name + " drag");
            drag.transform.SetParent(parent, false);
            drag.transform.localPosition = at;
            tile.Drag = drag.AddComponent<VelocityDrag>();
            tile.Drag.size = target.size;
            drag.SetActive(false);
            return tile;
        }

        void Build()
        {
            var face = Target.Face;
            float half = _size / 2f;
            _outline = Look.Shape(face, "Past the end", ShapeMesh.Frame(_size, _size, 0.0006f), PastEnd);
            _fill = Look.Shape(face, "Velocity", ShapeMesh.Box(_size, 1f), Color.white);
            _stripeMesh = new Mesh { name = "Chance stripes" };
            _stripes = Look.Shape(face, "Chance stripes", _stripeMesh, Color.white, 0.0007f);
            _stripes.transform.localPosition += new Vector3(0, 0, -half);
            _band = Look.Shape(face, "Length", ShapeMesh.Box(1f, BandDepth), Color.white, 0.0005f);
            _dot = Look.Shape(face, "Another sound", ShapeMesh.Disc(0.0025f), Color.white, 0.0010f);
            _dot.transform.localPosition += new Vector3(half - 0.0055f, 0, half - 0.0085f);
            _head = Look.Shape(face, "Playhead", ShapeMesh.Box(_size, HeadDepth), Look.Cyan, 0.0010f);
            _head.transform.localPosition += new Vector3(0, 0, half - HeadDepth / 2f);
            _chip = Look.Shape(face, "Number's ground", ShapeMesh.Box(1f, ChipDepth), Dark, 0.0012f);
            _chip.transform.localPosition += new Vector3(0, 0, ChipZ);
            _number = Look.Label(face, "Number", new Vector3(0, 0.0008f, ChipZ), new Vector2(_size, ChipDepth), NumberCap, TextAlignmentOptions.Center, Color.white);
            _rim = Look.Shape(face, "Rim", ShapeMesh.Frame(_size + 0.002f, _size + 0.002f, RimLine), Look.Cyan, 0.0014f);
        }

        public void Show(in State s)
        {
            bool near = Target.IsHovered || Drag.isActiveAndEnabled && Drag.IsHovered;
            bool note = s.Exists && s.Fill > 0f, tail = s.Exists && !note && s.Tail > 0f, number = note && s.Number != null;
            Color body = s.Light ? OnBeat : Plain, ink = s.Color * (s.Muted ? 0.45f : 1f) * s.Dim;
            Target.showBody = s.Exists;
            Target.baseColor = body * s.Dim;

            Paint(_outline, !s.Exists, PastEnd * s.Dim);
            Paint(_rim, near || s.Held, (s.Held ? Color.white : Look.Cyan) * s.Dim);
            Paint(_dot, s.Exists && s.Other, Color.white * s.Dim);
            Paint(_head, s.Exists && s.Playhead, Look.Cyan * s.Dim);

            float high = Mathf.Max(0.12f, Mathf.Clamp01(s.Fill)) * _size;
            Paint(_fill, note, ink);
            if (note)
            {
                var at = _fill.transform.localPosition;
                _fill.transform.localScale = new Vector3(1f, 1f, high);
                _fill.transform.localPosition = new Vector3(0, at.y, (high - _size) / 2f);
            }
            Paint(_stripes, note && s.Striped, Color.Lerp(ink, Dark * s.Dim, 0.62f));
            if (note && s.Striped && Mathf.Abs(high - _stripesFor) > 0.0002f)
            {
                _stripesFor = high;
                ShapeMesh.StripesInto(_stripeMesh, _size, high, StripeLine, StripeGap);
            }

            Paint(_band, tail, ink);
            if (tail)
            {
                float from = -_size / 2f - (s.TailJoins ? _gap : 0f), to = _size * (Mathf.Clamp01(s.Tail) - 0.5f);
                var at = _band.transform.localPosition;
                _band.transform.localScale = new Vector3(to - from, 1f, 1f);
                _band.transform.localPosition = new Vector3((from + to) / 2f, at.y, (BandDepth - _size) / 2f);
            }

            Paint(_chip, number, Dark);
            string words = number ? s.Number : "";
            if (_number.text != words) _number.text = words;
            _number.color = Color.white * s.Dim;
            if (number) _chip.transform.localScale = new Vector3(0.005f + 0.0052f * words.Length, 1f, 1f);
        }

        static void Paint(Renderer r, bool on, Color c)
        {
            if (r.enabled != on) r.enabled = on;
            if (on) Look.SetColor(r, c);
        }

        void OnDestroy()
        {
            if (_stripeMesh != null) Destroy(_stripeMesh);
        }
    }
}
