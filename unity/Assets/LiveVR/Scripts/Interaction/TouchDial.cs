using LiveVR.UI;
using UnityEngine;

namespace LiveVR.Interaction
{
    /// <summary>
    /// A round dial worked like a fader: press down on it anywhere with one finger, then drag
    /// up or down. It is a <see cref="TouchSlider"/> with another shape, so both feel the same.
    ///
    /// A knob invites turning or pinching, so it shows what to do before you touch it: two
    /// arrows on its face point the ways to drag. With a finger above it the arrows and the rim
    /// turn cyan, and while held the knob does.
    /// </summary>
    public class TouchDial : TouchSlider
    {
        const float RingLine = 0.0045f, Sweep = 0.75f;    // the ring runs from 7:30 round to 4:30
        const float StartDegrees = 225f;                  // 7:30, clockwise from 12
        const float KnobShare = 0.66f;                    // of the dial's width
        const float ArrowSize = 0.0045f, ArrowOut = 0.0040f;

        /// <summary>Something else holds it: a padlock in place of the arrows.</summary>
        [HideInInspector] public bool locked;

        static readonly Color Track = new Color(0.05f, 0.05f, 0.06f);

        Renderer _base, _knob;
        MeshRenderer _ring, _rim, _pointer, _up, _down, _lock;
        Mesh _ringMesh;
        Transform _pivot;
        float _drawn = -1f;

        protected override bool Tappable => true;
        float Radius => size.x / 2f;

        protected override void Build()
        {
            // A box only for the Editor's mouse; a cylinder primitive's own collider is a capsule.
            Block("Mouse area", new Vector3(size.x, Thickness, size.y), out var area).enabled = false;
            area.localPosition = new Vector3(0, -Thickness / 2f, 0);

            // Unity's cylinder is 2 high and 1 across.
            _base = Block("Base", new Vector3(size.x, (Thickness - Lift) / 2f, size.x), out var foot, PrimitiveType.Cylinder);
            foot.localPosition = new Vector3(0, -Lift - (Thickness - Lift) / 2f, 0);
            NoCollider(foot);
            float knob = size.x * KnobShare;
            _knob = Block("Knob", new Vector3(knob, Lift / 2f, knob), out var top, PrimitiveType.Cylinder);
            top.localPosition = new Vector3(0, -Lift / 2f, 0);
            NoCollider(top);

            float ringRadius = Radius - 0.0018f; // leaves room for the rim
            var turn = Quaternion.Euler(0, StartDegrees, 0);
            var back = new Mesh { name = "Dial track" };
            ShapeMesh.Arc(back, ringRadius, RingLine, Sweep);
            Look.SetColor(Turned("Ring track", back, 0.0004f, turn), Track);
            _ringMesh = new Mesh { name = "Dial ring" };
            _ring = Turned("Value ring", _ringMesh, 0.0008f, turn);
            var rim = new Mesh { name = "Dial rim" };
            ShapeMesh.Arc(rim, Radius, 0.0010f, 1f);
            _rim = Flat("Hover rim", rim, 0.0010f);

            _pivot = new GameObject("Pointer pivot").transform;
            _pivot.SetParent(transform, false);
            float length = knob * 0.22f;
            _pointer = Look.Shape(_pivot, "Pointer", ShapeMesh.Box(0.0018f, length), Look.Text, 0.0004f);
            _pointer.transform.localPosition += new Vector3(0, 0, knob / 2f - 0.001f - length / 2f);
            _up = Arrow("Drag up", 1f);
            _down = Arrow("Drag down", -1f);
            _lock = Look.Shape(transform, "Lock", ShapeMesh.LockIcon(0.013f), Look.TextDim, 0.0006f);
        }

        MeshRenderer Turned(string name, Mesh mesh, float above, Quaternion turn)
        {
            var r = Flat(name, mesh, above);
            r.transform.localRotation = turn;
            return r;
        }

        MeshRenderer Arrow(string name, float way)
        {
            var r = Look.Shape(transform, name, ShapeMesh.Triangle(ArrowSize, new Vector2(0, way)), Look.TextDim, 0.0004f);
            r.transform.localPosition += new Vector3(0, 0, way * ArrowOut);
            return r;
        }

        static void NoCollider(Transform t)
        {
            var c = t.GetComponent<Collider>();
            if (c != null) Destroy(c);
        }

        protected override void Draw()
        {
            if (_pivot == null) return;
            float share = Mathf.Clamp01((Value - min) / (max - min));
            if (share != _drawn)
            {
                _drawn = share;
                ShapeMesh.Arc(_ringMesh, Radius - 0.0018f, RingLine, share * Sweep);
                _pivot.localRotation = Quaternion.Euler(0, StartDegrees + share * Sweep * 360f, 0);
            }

            bool active = interactable && (IsHovered || IsHeld);
            Color mark = (IsHeld ? new Color(0.06f, 0.06f, 0.07f) : active ? Look.Cyan : Look.TextDim) * dim;
            _ring.enabled = share > 0f;
            _rim.enabled = active;
            Look.SetColor(_base, Look.ButtonBody * 0.8f * dim);
            Look.SetColor(_knob, (IsHeld ? Look.Cyan : Look.ButtonBody * 1.35f) * dim);
            Look.SetColor(_ring, Color.Lerp(color, Color.white, IsHeld ? 0.2f : 0f) * dim);
            Look.SetColor(_rim, Look.Cyan * dim);
            Look.SetColor(_pointer, (IsHeld ? new Color(0.06f, 0.06f, 0.07f) : Look.Text) * dim);
            _up.enabled = _down.enabled = !locked;
            _lock.enabled = locked;
            Look.SetColor(_lock, Look.Text * dim);
            Look.SetColor(_up, mark);
            Look.SetColor(_down, mark);
        }

        void OnDestroy()
        {
            if (_ringMesh != null) Destroy(_ringMesh);
        }
    }
}
