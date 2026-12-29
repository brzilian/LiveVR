using System.Collections.Generic;
using LiveVR.Interaction;
using LiveVR.UI;
using UnityEngine;

namespace LiveVR.Panels
{
    /// <summary>
    /// Keeps a panel that has opened over its neighbors in front of them. Panels can lie in the
    /// same plane, so whatever lies under the open one is neither drawn nor touchable until it
    /// closes or moves away. Everything beside it or clearly above it goes on working: a panel
    /// at an angle can reach over the open one's edge without being in its way.
    /// </summary>
    public sealed class PanelCover
    {
        // Neighbors this far below the open panel, or this far above it, are clear of it. Above is
        // small: what floats over the open panel is seen and touched first, as it should be.
        const float ReachBelow = 0.08f, ReachAbove = 0.015f;
        const float CheckEvery = 0.2f;

        readonly GlassPanel _owner; // null: something else that opens over the panels
        readonly Transform _at;
        readonly Vector3 _far, _near;
        readonly List<Renderer> _hidden = new List<Renderer>();
        readonly List<PokeTarget> _buttons = new List<PokeTarget>();
        readonly List<TouchSlider> _sliders = new List<TouchSlider>();
        readonly List<MoveHandle> _handles = new List<MoveHandle>();
        readonly List<GlassPanel> _dimmed = new List<GlassPanel>();
        float _next;
        bool _on;

        public PanelCover(GlassPanel owner)
        {
            _owner = owner;
            _at = owner.transform;
        }

        /// <summary>For something flat that isn't a panel, given by its far right and near left corners.</summary>
        public PanelCover(Transform at, Vector3 far, Vector3 near)
        {
            _at = at;
            _far = far;
            _near = near;
        }

        /// <param name="on">The owner is open.</param>
        /// <param name="dim">Dim the neighbors it covers, to show that it is there for a moment only.</param>
        public void Update(bool on, bool dim)
        {
            if (!on)
            {
                if (_on) Clear();
                _on = false;
                return;
            }
            if (_on && Time.unscaledTime < _next) return;
            _on = true;
            _next = Time.unscaledTime + CheckEvery; // either panel may have moved
            Clear();
            foreach (var other in GlassPanel.All)
                if (other != _owner && !(_owner != null && other.OnTop)) Cover(other, dim);
        }

        public void Clear()
        {
            foreach (var r in _hidden) if (r != null) r.forceRenderingOff = false;
            foreach (var b in _buttons) if (b != null) b.covered = false;
            foreach (var s in _sliders) if (s != null) s.covered = false;
            foreach (var h in _handles) if (h != null) h.covered = false;
            foreach (var p in _dimmed) if (p != null) p.CoverDim = 1f;
            _hidden.Clear();
            _buttons.Clear();
            _sliders.Clear();
            _handles.Clear();
            _dimmed.Clear();
        }

        /// <summary>Whether a point is at one of the panels it dims, i.e. someone wants to use that one.</summary>
        public bool IsAtDimmed(Vector3 point, float within)
        {
            foreach (var p in _dimmed) if (p != null && p.DistanceTo(point) <= within) return true;
            return false;
        }

        void Cover(GlassPanel other, bool dim)
        {
            if (other.Placement != null && other.Placement.IsGrabbed) return; // in the hand: keep it in sight
            if (!Overlaps(other.transform, other.Corner, other.NearCorner)) return;
            int before = _hidden.Count;
            foreach (var r in other.GetComponentsInChildren<Renderer>())
            {
                if (r == other.Glass) continue; // too large to leave out; it is only a tint
                var b = r.localBounds;
                if (!Overlaps(r.transform, b.min, b.max)) continue;
                r.forceRenderingOff = true;
                _hidden.Add(r);
            }
            if (dim && _hidden.Count > before)
            {
                other.CoverDim = 0.5f;
                _dimmed.Add(other);
            }
            foreach (var b in other.GetComponentsInChildren<PokeTarget>())
                if (Overlaps(b.transform, Half(b.size), -Half(b.size))) { b.covered = true; _buttons.Add(b); }
            foreach (var s in other.GetComponentsInChildren<TouchSlider>())
                if (Overlaps(s.transform, Half(s.size), -Half(s.size))) { s.covered = true; _sliders.Add(s); }
            foreach (var h in other.GetComponentsInChildren<MoveHandle>())
                if (Overlaps(h.transform, Half(MoveHandle.Size), -Half(MoveHandle.Size))) { h.covered = true; _handles.Add(h); }
        }

        static Vector3 Half(Vector2 size) => new Vector3(size.x / 2f, 0, size.y / 2f);

        /// <summary>Whether a box, given by two opposite corners in its own space, lies under the owner or in its plane.</summary>
        bool Overlaps(Transform t, Vector3 a, Vector3 b)
        {
            float x0 = float.MaxValue, y0 = x0, z0 = x0, x1 = float.MinValue, y1 = x1, z1 = x1;
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3((i & 1) == 0 ? a.x : b.x, (i & 2) == 0 ? a.y : b.y, (i & 4) == 0 ? a.z : b.z);
                var p = _at.InverseTransformPoint(t.TransformPoint(corner));
                x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x);
                y0 = Mathf.Min(y0, p.y); y1 = Mathf.Max(y1, p.y);
                z0 = Mathf.Min(z0, p.z); z1 = Mathf.Max(z1, p.z);
            }
            Vector3 far = _owner != null ? _owner.Corner : _far, near = _owner != null ? _owner.NearCorner : _near;
            return x1 > near.x && x0 < far.x && z1 > near.z && z0 < far.z && y1 > -ReachBelow && y0 < ReachAbove;
        }
    }
}
