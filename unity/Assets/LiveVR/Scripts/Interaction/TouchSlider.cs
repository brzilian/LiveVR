using System;
using System.Collections.Generic;
using LiveVR.Input;
using LiveVR.UI;
using TMPro;
using UnityEngine;

namespace LiveVR.Interaction
{
    /// <summary>
    /// A fader or pan slider that you press and drag with one fingertip (see <see cref="SliderDrag"/>).
    ///
    /// Like PokeTarget, its surface is the local XZ plane at y = 0 facing +Y. A fader runs
    /// along +Z, a pan slider along +X. While a finger holds it, that finger belongs to it
    /// alone: it can slide off the edge without pressing the buttons next door.
    ///
    /// The value shown is the finger's while held, and Live's otherwise.
    /// </summary>
    public class TouchSlider : MonoBehaviour
    {
        [Tooltip("Width (x) and depth (z) of the block, meters.")]
        public Vector2 size = new Vector2(0.024f, 0.11f);
        public bool horizontal;
        public float min, max = 1f;
        [Tooltip("Finger travel for the full range, meters. 0 = the drawn length, so on a fast stroke the cap keeps up with the finger.")]
        public float dragTravel;
        [Tooltip("The value the lit column grows from, e.g. 0 for pan.")]
        public float fillFrom;
        [Tooltip("The value sticks here and a tick is drawn, e.g. 0 dB or center.")]
        public float detent = float.NaN;
        [Tooltip("How close to the detent it sticks, as a share of the full range.")]
        public float detentWidth = 0.012f;
        [Tooltip("How far past the surface a fingertip must press to take hold, meters. 0 if the panel sits on a desk.")]
        public float pressDepth = 0.006f;
        [Tooltip("Share of the finger's movement that counts when it moves slowly.")]
        public float slowGain = 0.35f;
        public float margin = 0.003f;
        public float tipRadius = 0.007f;

        public bool interactable = true;
        [HideInInspector] public bool covered; // another panel has opened over it: ignores touches
        public Color color = Color.white;
        public float dim = 1f;
        /// <summary>Written on the cap, e.g. the letter of the send that the fader sets. Empty: a plain cap.</summary>
        [System.NonSerialized] public string capText = "";

        public event Action Grabbed;
        public event Action<float> Changed;
        public event Action Released;

        public float Value { get; private set; }
        public bool IsHeld => _finger >= 0 || _pointer;
        public bool IsHovered { get; private set; }
        /// <summary>The touch that just ended was a tap, not a drag. Only on a <see cref="Tappable"/> one.</summary>
        public bool Tapped { get; private set; }
        /// <summary>Taps are told from drags and don't move the value.</summary>
        protected virtual bool Tappable => false;

        protected const float Thickness = 0.012f, Lift = 0.004f;
        const float CapLength = 0.009f, GrooveWidth = 0.010f, End = 0.005f, CapTextHeight = 0.0055f;
        // Live's report trails the finger by a tick and a round trip. Ignore it that long after letting go.
        const float SettleSeconds = 0.4f;

        readonly Dictionary<int, SliderDrag> _drags = new Dictionary<int, SliderDrag>();
        int _finger = -1;
        bool _pointer, _pointerMoved;
        float _pointerAt;
        float _raw, _followLiveAt;
        Transform _cap, _fillTransform;
        MeshRenderer _groove, _fill, _tick, _outline;
        Renderer _capRenderer, _body;
        TextMeshPro _capLabel;

        float Range => max - min;
        float Length => (horizontal ? size.x : size.y) - 2f * End - CapLength;
        float DragLength => dragTravel > 0f ? dragTravel : Length;

        void Start()
        {
            Build();
            Draw();
        }

        /// <summary>Makes the parts. A control that looks different but moves the same way overrides this and Draw.</summary>
        protected virtual void Build()
        {
            // The block, also what the Editor's mouse pointer hits.
            _body = Block("Block", new Vector3(size.x, Thickness - Lift, size.y), out var body);
            body.localPosition = new Vector3(0, -Lift - (Thickness - Lift) / 2f, 0);

            float len = Length + CapLength;
            _groove = Flat("Groove", horizontal ? ShapeMesh.Box(len, GrooveWidth * 0.6f) : ShapeMesh.Box(GrooveWidth, len), 0.0003f);
            _fill = Flat("Light column", ShapeMesh.Box(1f, 1f), 0.0007f);
            _fillTransform = _fill.transform;
            if (!float.IsNaN(detent))
            {
                _tick = Flat("Detent tick", horizontal ? ShapeMesh.Box(0.0008f, size.y * 0.8f) : ShapeMesh.Box(size.x * 0.85f, 0.0008f), 0.0005f);
                _tick.transform.localPosition += Axis(Offset(detent));
            }
            _outline = Flat("Hover rim", ShapeMesh.Frame(size.x, size.y, 0.0010f), 0.0009f);

            _capRenderer = Block("Cap", horizontal
                ? new Vector3(CapLength * 0.6f, Lift, size.y * 0.8f)
                : new Vector3(size.x * 0.85f, Lift, CapLength), out _cap);
            var hit = _cap.GetComponent<Collider>();
            if (hit != null) Destroy(hit); // the block's collider is enough for the mouse
        }

        protected Renderer Block(string name, Vector3 scale, out Transform t, PrimitiveType shape = PrimitiveType.Cube)
        {
            var cube = GameObject.CreatePrimitive(shape);
            cube.name = name;
            t = cube.transform;
            t.SetParent(transform, false);
            t.localScale = scale;
            var r = cube.GetComponent<Renderer>();
            if (Look.Solid != null) r.sharedMaterial = Look.Solid; // CreatePrimitive's own is pink on the Quest
            return r;
        }

        protected MeshRenderer Flat(string name, Mesh mesh, float above) => Look.Shape(transform, name, mesh, Look.Outline, -Lift + above);

        Vector3 Axis(float v) => horizontal ? new Vector3(v, 0, 0) : new Vector3(0, 0, v);
        float Along(Vector3 local) => horizontal ? local.x : local.z;
        /// <summary>Where a value sits on the slider, from its middle, meters.</summary>
        float Offset(float value) => ((Mathf.Clamp(value, min, max) - min) / Range - 0.5f) * Length;

        /// <summary>Live's value. Ignored while a finger holds the slider and just after.</summary>
        public void SetFromLive(float value)
        {
            if (!IsHeld && Time.unscaledTime >= _followLiveAt) Value = value;
        }

        /// <summary>Lets go without a final change, e.g. because the slider now shows another track.</summary>
        public void Cancel()
        {
            foreach (var d in _drags.Values) d.Cancel();
            if (_finger >= 0) Fingertips.ReleaseCapture(_finger, this);
            _finger = -1;
            _pointer = false;
            _followLiveAt = 0f;
        }

        void Update()
        {
            if (!interactable || covered)
            {
                if (IsHeld)
                {
                    Cancel();
                    Released?.Invoke();
                }
                _drags.Clear();
                IsHovered = false;
                Draw();
                return;
            }

            float now = Time.unscaledTime;
            bool hover = false;
            foreach (var tip in Fingertips.Current)
            {
                // One finger at a time.
                if ((_finger >= 0 && tip.Id != _finger) || _pointer || Fingertips.IsCapturedByOther(tip.Id, this))
                {
                    _drags.Remove(tip.Id);
                    continue;
                }
                if (!_drags.TryGetValue(tip.Id, out var drag)) _drags[tip.Id] = drag = new SliderDrag();
                drag.PressDepth = pressDepth;
                drag.SlowGain = slowGain;
                drag.Tappable = Tappable;
                var local = transform.InverseTransformPoint(tip.Position);
                bool inside = Mathf.Abs(local.x) <= size.x / 2f + margin && Mathf.Abs(local.z) <= size.y / 2f + margin;
                float delta = drag.Step(now, local.y - tipRadius, inside, Along(local));

                if (_finger < 0 && drag.State == SliderDrag.Phase.Held)
                {
                    if (!Fingertips.Capture(tip.Id, this))
                    {
                        drag.Cancel();
                        continue;
                    }
                    _finger = tip.Id;
                    Begin();
                }
                if (_finger == tip.Id)
                {
                    if (delta != 0f) Move(delta);
                    if (drag.State != SliderDrag.Phase.Held)
                    {
                        Tapped = drag.Tapped;
                        Finish();
                    }
                }
                hover |= drag.State == SliderDrag.Phase.Armed;
            }

            foreach (var pair in _drags)
            {
                if (IsReported(pair.Key)) continue;
                pair.Value.Lost(now);
                if (_finger == pair.Key && pair.Value.State != SliderDrag.Phase.Held) Finish();
            }

            IsHovered = hover && !IsHeld;
            Draw();
        }

        static bool IsReported(int id)
        {
            foreach (var tip in Fingertips.Current) if (tip.Id == id) return true;
            return false;
        }

        void Begin()
        {
            _raw = Value;
            Tapped = false;
            Grabbed?.Invoke();
        }

        void Move(float meters)
        {
            if (meters != 0f) _pointerMoved = true;
            _raw = Mathf.Clamp(_raw + meters / DragLength * Range, min, max);
            float v = !float.IsNaN(detent) && Mathf.Abs(_raw - detent) <= detentWidth * Range ? detent : _raw;
            if (v == Value) return;
            Value = v;
            Changed?.Invoke(v);
        }

        void Finish()
        {
            if (_finger >= 0) Fingertips.ReleaseCapture(_finger, this);
            _finger = -1;
            _pointer = false;
            _followLiveAt = Time.unscaledTime + SettleSeconds;
            Released?.Invoke();
        }

        // -- Editor mouse, as in PokeTarget.SetPointerPressed ------------------

        public void PointerDown(Vector3 world)
        {
            if (!interactable || covered || IsHeld) return;
            _pointer = true;
            _pointerMoved = false;
            _pointerAt = Along(transform.InverseTransformPoint(world));
            Begin();
        }

        public void PointerMove(Vector3 world)
        {
            if (!_pointer) return;
            float at = Along(transform.InverseTransformPoint(world));
            Move(at - _pointerAt);
            _pointerAt = at;
        }

        public void PointerUp()
        {
            if (!_pointer) return;
            Tapped = Tappable && !_pointerMoved;
            Finish();
        }

        protected virtual void Draw()
        {
            if (_cap == null) return;
            float at = Offset(Value), from = Offset(fillFrom);
            // A fader's column starts at the foot of the groove, under the cap's lowest place.
            if (!horizontal && fillFrom <= min) from -= CapLength / 2f;
            float length = Mathf.Max(0.0001f, Mathf.Abs(at - from));

            _cap.localPosition = Axis(at) + new Vector3(0, -Lift / 2f, 0);
            _fillTransform.localPosition = Axis((at + from) / 2f) + new Vector3(0, -Lift + 0.0007f, 0);
            _fillTransform.localScale = horizontal ? new Vector3(length, 1f, GrooveWidth * 0.6f) : new Vector3(GrooveWidth, 1f, length);

            if (_capLabel == null && !string.IsNullOrEmpty(capText))
                _capLabel = Look.Label(transform, "Cap text", Vector3.zero, new Vector2(size.x, CapLength), CapTextHeight,
                    TextAlignmentOptions.Center, Look.TextOn(Look.Cyan));
            if (_capLabel != null)
            {
                if (_capLabel.text != capText) _capLabel.text = capText;
                _capLabel.transform.localPosition = Axis(at) + new Vector3(0, 0.0006f, 0);
            }

            _outline.enabled = interactable && (IsHovered || IsHeld);
            if (_tick != null) _tick.enabled = !float.IsNaN(detent);
            Look.SetColor(_body, Look.ButtonBody * 0.8f * dim);
            Look.SetColor(_groove, new Color(0.05f, 0.05f, 0.06f));
            Look.SetColor(_fill, Color.Lerp(color, Color.white, IsHeld ? 0.2f : 0f) * dim);
            Look.SetColor(_tick, Look.TextDim * dim);
            Look.SetColor(_outline, Look.Cyan * dim);
            Look.SetColor(_capRenderer, (IsHeld ? Look.Cyan : Look.Text * 0.9f) * dim);
        }

        void OnDisable()
        {
            Cancel();
            _drags.Clear();
        }
    }
}
