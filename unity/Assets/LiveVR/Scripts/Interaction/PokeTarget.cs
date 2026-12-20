using System;
using System.Collections.Generic;
using LiveVR.Input;
using UnityEngine;

namespace LiveVR.Interaction
{
    /// <summary>
    /// A pressable tile with its own poke detection from fingertip positions.
    ///
    /// The top surface is the local XZ plane at y = 0, facing +Y. A fingertip must
    /// first hover above the surface (inside its footprint) to arm, then push
    /// <see cref="pressDepth"/> below it to press. Pressing fires on the way down, in
    /// the same frame the depth is crossed. Coming in from the side or from below
    /// never arms, which filters out the back of the hand (spec SPA-6).
    ///
    /// The root transform must not be scaled; size comes from <see cref="size"/>.
    /// </summary>
    public class PokeTarget : MonoBehaviour
    {
        [Tooltip("Width (x) and depth (z) of the top surface, meters.")]
        public Vector2 size = new Vector2(0.04f, 0.04f);
        public float thickness = 0.012f;
        [Tooltip("How far past the surface the fingertip must go to press, meters.")]
        public float pressDepth = 0.006f;
        [Tooltip("The press releases when the fingertip rises above this depth, meters. Negative means above the surface.")]
        public float releaseDepth = 0.003f;
        [Tooltip("A fingertip this far above the surface arms the target and shows hover, meters.")]
        public float hoverDistance = 0.05f;
        [Tooltip("Extra footprint around the tile that still counts, meters.")]
        public float margin = 0.004f;
        [Tooltip("Approximate fingertip radius: the joint is inside the finger pad.")]
        public float tipRadius = 0.007f;

        public Color baseColor = new Color(0.3f, 0.3f, 0.32f);
        [Tooltip("0..1 extra brightness for state shown by Live (e.g. a playing clip).")]
        public float lit;

        /// <summary>
        /// Material for every tile. Must be a URP material saved in the scene (SpikeRig sets it),
        /// because GameObject.CreatePrimitive gives built-in materials that render pink, and in
        /// one eye only, in a URP build on the Quest.
        /// </summary>
        public static Material SharedMaterial;

        public event Action Pressed;
        public event Action Released;

        public bool IsPressed { get; private set; }
        public bool IsHovered { get; private set; }

        static readonly Color Cyan = new Color32(0x8F, 0xE3, 0xE8, 0xFF);

        enum TipState { Away, Armed, Down }
        readonly Dictionary<int, TipState> _tips = new Dictionary<int, TipState>();
        readonly List<int> _seen = new List<int>();
        bool _pointerPressed;
        Transform _visual;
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
            _pointerPressed = down;
        }

        void Update()
        {
            bool anyDown = _pointerPressed;
            bool anyHover = false;
            _seen.Clear();

            foreach (var tip in Fingertips.Current)
            {
                _seen.Add(tip.Id);
                var local = transform.InverseTransformPoint(tip.Position);
                float height = local.y - tipRadius; // finger surface above the tile surface
                bool inside = Mathf.Abs(local.x) <= size.x / 2f + margin && Mathf.Abs(local.z) <= size.y / 2f + margin;
                _tips.TryGetValue(tip.Id, out var state);

                switch (state)
                {
                    case TipState.Away:
                    case TipState.Armed:
                        if (!inside || height > hoverDistance) { state = TipState.Away; break; }
                        if (height > 0f) { state = TipState.Armed; break; }
                        // Below the surface: press only if it came from above.
                        if (state == TipState.Armed && height <= -pressDepth) state = TipState.Down;
                        break;
                    case TipState.Down:
                        bool wide = Mathf.Abs(local.x) <= size.x / 2f + margin * 3f && Mathf.Abs(local.z) <= size.y / 2f + margin * 3f;
                        if (!wide) state = TipState.Away;
                        else if (height > -releaseDepth) state = TipState.Armed;
                        break;
                }
                _tips[tip.Id] = state;
                anyDown |= state == TipState.Down;
                anyHover |= state == TipState.Armed;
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
            else if (IsHovered) { y += 0.004f; c = Color.Lerp(c, Cyan, 0.35f); }
            if (Time.unscaledTime < _flashUntil) c = Color.Lerp(c, Color.white, 0.6f);
            c.a = 1f;
            _visual.localPosition = new Vector3(0, y, 0);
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
