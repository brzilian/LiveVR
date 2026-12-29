using System;
using System.Collections.Generic;

namespace LiveVR.Interaction
{
    /// <summary>
    /// Decides when a compact panel opens for a hand and closes again. Pure logic with no Unity
    /// calls, so tools/hover-check can run it against made-up finger paths.
    ///
    ///  - It opens once a fingertip has stayed over the compact panel for <see cref="OpenAfter"/>.
    ///    A hand crossing faster than <see cref="PassSpeed"/> is on its way somewhere else.
    ///    Only sideways speed counts: a finger coming straight down is reaching for a fader.
    ///  - It closes <see cref="CloseAfter"/> after the last fingertip has left the open panel. The
    ///    open panel is larger than the compact one and a little margin counts too, so a hand at
    ///    the limit can't make it flicker.
    ///  - It can be told to linger, to leave time to pull back and listen. It then closes
    ///    <see cref="LingerAfter"/> after the hand has left, or <see cref="CloseAfter"/> after a hand
    ///    has settled on a panel that it covers.
    ///  - It never closes while a control is held or the panel is pinned.
    ///
    /// Positions are the panel's own: x to the right, z away from the user, heights above the
    /// surface, all in meters.
    /// </summary>
    public sealed class HoverOpen
    {
        public const float OpenAfter = 0.15f, CloseAfter = 0.8f, LingerAfter = 10f;
        public const float PassSpeed = 0.30f;
        /// <summary>How far above the panel a fingertip counts, to open it and to keep it open.</summary>
        public const float OpenHeight = 0.10f, KeepHeight = 0.12f;
        /// <summary>A finger pressing on a control is below the surface; this far still counts.</summary>
        public const float Below = 0.05f;
        public const float KeepMargin = 0.02f;
        const float SpeedSmoothing = 0.05f; // seconds, so tracking jitter isn't speed
        const float ForgetAfter = 0.25f;    // a finger not seen for this long starts afresh

        /// <summary>The panel's footprint: half its width, and its far and near edges, compact and open.</summary>
        public float HalfWidth, CompactFar, CompactNear, OpenFar, OpenNear;

        public bool Open { get; private set; }
        /// <summary>A hand is staying over the panel. Lights the edge, before the panel opens.</summary>
        public bool Near { get; private set; }

        sealed class Finger
        {
            public float X, Z, SpeedX, SpeedZ, Seen, CalmSince;
            public bool Calm;
        }

        readonly Dictionary<int, Finger> _fingers = new Dictionary<int, Finger>();
        bool _calm, _ready, _present;
        float _leftAt = -1f, _elsewhereAt = -1f;

        /// <summary>Feed every tracked, free fingertip, then call <see cref="Step"/> once.</summary>
        public void Tip(float now, int id, float x, float z, float height)
        {
            if (!_fingers.TryGetValue(id, out var f) || now - f.Seen > ForgetAfter)
                _fingers[id] = f = new Finger { X = x, Z = z, Seen = now };
            float dt = now - f.Seen;
            if (dt > 0f)
            {
                float k = 1f - (float)Math.Exp(-dt / SpeedSmoothing);
                f.SpeedX += ((x - f.X) / dt - f.SpeedX) * k;
                f.SpeedZ += ((z - f.Z) / dt - f.SpeedZ) * k;
            }
            f.X = x;
            f.Z = z;
            f.Seen = now;

            bool over = Math.Abs(x) <= HalfWidth && z <= CompactFar && z >= CompactNear && height <= OpenHeight && height >= -Below;
            bool calm = over && f.SpeedX * f.SpeedX + f.SpeedZ * f.SpeedZ <= PassSpeed * PassSpeed;
            if (calm && !f.Calm) f.CalmSince = now;
            f.Calm = calm;
            _calm |= calm;
            _ready |= calm && now - f.CalmSince >= OpenAfter;
            _present |= Math.Abs(x) <= HalfWidth + KeepMargin && z <= OpenFar + KeepMargin && z >= OpenNear - KeepMargin &&
                        height <= KeepHeight && height >= -Below - KeepMargin;
        }

        /// <param name="held">A control on the panel is held: opens it at once and keeps it open.</param>
        /// <param name="pinned">Keeps it open.</param>
        /// <param name="frozen">The panel is being carried or is hiding: stays as it is.</param>
        /// <param name="linger">Wait <see cref="LingerAfter"/> before closing.</param>
        /// <param name="elsewhere">A hand is at a panel that the open one covers.</param>
        public void Step(float now, bool held, bool pinned, bool frozen, bool linger = false, bool elsewhere = false)
        {
            bool ready = _ready, present = _present || held;
            Near = _calm || held;
            _calm = _ready = _present = false;
            if (!elsewhere || present || frozen || !Open) _elsewhereAt = -1f;
            else if (_elsewhereAt < 0f) _elsewhereAt = now;
            if (frozen)
            {
                _leftAt = -1f;
                return;
            }
            if (!Open)
            {
                Open = ready || held || pinned;
                _leftAt = -1f;
                return;
            }
            if (present || pinned) _leftAt = -1f;
            else if (_leftAt < 0f) _leftAt = now;
            else if (now - _leftAt >= (linger ? LingerAfter : CloseAfter) || (_elsewhereAt >= 0f && now - _elsewhereAt >= CloseAfter))
            {
                Open = false;
                _leftAt = _elsewhereAt = -1f;
            }
            Near |= present;
        }

        /// <summary>Compact at once, e.g. when the panel was hidden.</summary>
        public void Close()
        {
            Open = Near = _calm = _ready = _present = false;
            _leftAt = _elsewhereAt = -1f;
            _fingers.Clear();
        }
    }
}
