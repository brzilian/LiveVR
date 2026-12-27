using System;
using System.Collections.Generic;
using LiveVR.Input;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace LiveVR.Interaction
{
    /// <summary>
    /// A pressable tile with its own poke detection from fingertip positions.
    ///
    /// The top surface is the local XZ plane at y = 0, facing +Y. A fingertip must
    /// first hover above the surface (inside its footprint) to arm. It presses when it
    /// reaches <see cref="TapSettings.pressDepth"/>, or earlier when its downward speed
    /// says it will get there within <see cref="TapSettings.leadTime"/> (prediction,
    /// to hide hand tracking lag). It re-arms as soon as it rises a few millimeters
    /// from its lowest point. Coming in from the side or from below never arms, which
    /// filters out the back of the hand (spec SPA-6). The logic is in <see cref="TapTracker"/>.
    ///
    /// The root transform must not be scaled; size comes from <see cref="size"/>.
    /// </summary>
    public partial class PokeTarget : MonoBehaviour
    {
        [Tooltip("Width (x) and depth (z) of the top surface, meters.")]
        public Vector2 size = new Vector2(0.04f, 0.04f);
        public float thickness = 0.012f;
        [Tooltip("Extra footprint around the tile that still counts, meters.")]
        public float margin = 0.004f;
        [Tooltip("Approximate fingertip radius: the joint is inside the finger pad.")]
        public float tipRadius = 0.007f;
        public TapSettings tap = new TapSettings();

        /// <summary>Counts over all targets since start, for the readout.</summary>
        [AutoStaticsCleanup] public static int PressCount, PredictedCount, ShallowCount;
        /// <summary>A predicted press whose fingertip then stayed this far above the surface counts as shallow (maybe a false note), meters.</summary>
        public const float ShallowLimit = 0.008f;

        /// <summary>Recent early hits: how many ms each fired before the tracked finger reached the pad.</summary>
        [AutoStaticsCleanup] public static RecentStats EarlyByMs { get; private set; } = new RecentStats(40);
        /// <summary>Recent hits: tracked downward fingertip speed when the note fired, m/s.</summary>
        [AutoStaticsCleanup] public static RecentStats SpeedAtHit { get; private set; } = new RecentStats(40);

        public Color baseColor = new Color(0.3f, 0.3f, 0.32f);
        [Tooltip("0..1 extra brightness for state shown by Live (e.g. a playing clip).")]
        public float lit;
        [Tooltip("Draw the solid block. Off for outline-only tiles such as an empty clip slot.")]
        public bool showBody = true;
        [Tooltip("Off: ignores touches (e.g. while Live is disconnected).")]
        public bool interactable = true;
        [HideInInspector] public bool covered; // another panel has opened over it: ignores touches
        [HideInInspector] public bool asleep;  // its panel is on its way into or out of the dock: ignores touches
        [Tooltip("Hover tints the block cyan. Off for tiles that show hover another way.")]
        public bool hoverTint = true;

        /// <summary>
        /// Material for every tile. Must be a URP material saved in the scene (SpikeRig sets it),
        /// because GameObject.CreatePrimitive gives built-in materials that render pink, and in
        /// one eye only, in a URP build on the Quest.
        /// </summary>
        [AutoStaticsCleanup] public static Material SharedMaterial;

        public event Action Pressed;
        public event Action Released;

        public bool IsPressed { get; private set; }
        public bool IsHovered { get; private set; }

        /// <summary>
        /// An unscaled child that sits on the top surface and moves with it (lifts on hover,
        /// sinks on press). Put icons and labels here. Local +Y faces out of the tile.
        /// </summary>
        public Transform Face
        {
            get
            {
                if (_face == null)
                {
                    _face = new GameObject("Face").transform;
                    _face.SetParent(transform, false);
                }
                return _face;
            }
        }

        static readonly Color Cyan = new Color32(0x8F, 0xE3, 0xE8, 0xFF);

        readonly Dictionary<int, TapTracker> _tips = new Dictionary<int, TapTracker>();
        readonly List<int> _seen = new List<int>();
        bool _pointerPressed;
        Transform _visual, _face;
        Renderer _renderer;
        MaterialPropertyBlock _props;
        float _flashUntil;

        // Built in Start, not Awake, so code that adds this component can set size first.
        void Start()
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = "Visual";
            _visual = cube.transform;
            _visual.SetParent(transform, false);
            _visual.localScale = new Vector3(size.x, thickness, size.y);
            _visual.localPosition = new Vector3(0, -thickness / 2f, 0);
            _renderer = cube.GetComponent<Renderer>();
            if (SharedMaterial != null) _renderer.sharedMaterial = SharedMaterial;
            _props = new MaterialPropertyBlock();
            // The cube's collider is used by the Editor mouse pointer only.
        }

        /// <summary>Press from a non-hand source (Editor mouse, keyboard).</summary>
        public void SetPointerPressed(bool down)
        {
            _pointerPressed = down && Touchable;
        }

        bool Touchable => interactable && !covered && !asleep;

        /// <summary>True while the white press flash shows (80 ms after a press).</summary>
        public bool Flashing => Time.unscaledTime < _flashUntil;

        void Update()
        {
            bool touchable = Touchable;
            if (!touchable)
            {
                _tips.Clear();
                _pointerPressed = false;
            }
            bool anyDown = _pointerPressed;
            bool anyHover = false;
            _seen.Clear();

            float now = Time.unscaledTime;
            foreach (var tip in Fingertips.Current)
            {
                if (!touchable) break;
                if (Fingertips.IsCapturedByOther(tip.Id, this)) continue; // busy dragging a fader or a panel
                _seen.Add(tip.Id);
                var local = transform.InverseTransformPoint(tip.Position);
                float height = local.y - tipRadius; // finger surface above the tile surface
                float hx = size.x / 2f, hz = size.y / 2f;
                bool inside = Mathf.Abs(local.x) <= hx + margin && Mathf.Abs(local.z) <= hz + margin;
                bool wide = Mathf.Abs(local.x) <= hx + margin * 3f && Mathf.Abs(local.z) <= hz + margin * 3f;
                if (!_tips.TryGetValue(tip.Id, out var tracker))
                    _tips[tip.Id] = tracker = new TapTracker();

                var ev = tracker.Step(now, height, inside, wide, tap);
                if (ev == TapEvent.Press)
                {
                    PressCount++;
                    if (tracker.LastPressPredicted) PredictedCount++;
                    SpeedAtHit.Add(tracker.LastPressSpeed);
                }
                else if (ev == TapEvent.Release && tracker.LastPressPredicted && tracker.LastPressLowest > ShallowLimit)
                    ShallowCount++;
                if (tracker.TakeEarlyGain(out float early)) EarlyByMs.Add(early * 1000f);
                anyDown |= tracker.State == TapTracker.Phase.Down;
                anyHover |= tracker.State == TapTracker.Phase.Armed && height > 0f;
            }

            // A fingertip that lost tracking releases.
            if (_tips.Count > _seen.Count)
            {
                var lost = new List<int>();
                foreach (var id in _tips.Keys) if (!_seen.Contains(id)) lost.Add(id);
                foreach (var id in lost) _tips.Remove(id);
            }

            IsHovered = anyHover && !anyDown;
            if (anyDown != IsPressed)
            {
                IsPressed = anyDown;
                if (IsPressed)
                {
                    _flashUntil = Time.unscaledTime + 0.08f;
                    Pressed?.Invoke();
                }
                else
                {
                    Released?.Invoke();
                }
            }
            UpdateVisual();
        }

        void UpdateVisual()
        {
            if (_visual == null) return;
            // Rest: dimmed. Hover: lifts 4 mm, cyan tint. Pressed: sinks 7 mm, white flash.
            float y = -thickness / 2f;
            Color c = baseColor * Mathf.Lerp(0.65f, 1.15f, lit);
            if (IsPressed) y -= 0.007f;
            else if (IsHovered) { y += 0.004f; if (hoverTint) c = Color.Lerp(c, Cyan, 0.35f); }
            if (Time.unscaledTime < _flashUntil) c = Color.Lerp(c, Color.white, 0.6f);
            c.a = 1f;
            _visual.localPosition = new Vector3(0, y, 0);
            Face.localPosition = new Vector3(0, y + thickness / 2f + 0.0006f, 0);
            _renderer.enabled = showBody;
            _renderer.GetPropertyBlock(_props);
            _props.SetColor("_BaseColor", c); // URP Lit
            _props.SetColor("_Color", c);     // Built-in Standard
            _renderer.SetPropertyBlock(_props);
        }

        void OnDisable()
        {
            _tips.Clear();
            if (IsPressed)
            {
                IsPressed = false;
                Released?.Invoke();
            }
        }
    }
}
