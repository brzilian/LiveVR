using System;
using System.Numerics;

namespace LiveVR.Interaction
{
    /// <summary>A hand's palm, from a few of its joints. World space, meters.</summary>
    public struct Palm
    {
        public Vector3 Middle;
        /// <summary>Straight out of the palm.</summary>
        public Vector3 Normal;
        /// <summary>The tip of the middle finger.</summary>
        public Vector3 FarTip;
        /// <summary>How straight the least straight of index, middle and ring finger is: about 0.8 open, 0 or less in a fist.</summary>
        public float Fingers;

        /// <summary>Knuckles and tips are index, middle, ring. False if the joints lie on one spot.</summary>
        public static bool TryRead(bool left, Vector3 wrist, Vector3 littleKnuckle, Vector3[] knuckles, Vector3[] tips, out Palm palm)
        {
            palm = default;
            Vector3 toIndex = knuckles[0] - wrist, toLittle = littleKnuckle - wrist;
            // Unity's axes are left-handed, but the cross product is worked out the same way:
            // for a left palm turned to you with the fingers up, this one points at you.
            var normal = Vector3.Cross(toIndex, toLittle);
            if (normal.LengthSquared() < 1e-10f) return false;
            palm.Normal = Vector3.Normalize(left ? normal : -normal);
            palm.FarTip = tips[1];
            palm.Middle = (wrist + (knuckles[0] + littleKnuckle) / 2f) / 2f;
            palm.Fingers = float.MaxValue;
            for (int i = 0; i < knuckles.Length; i++)
            {
                var back = knuckles[i] - wrist;
                float length = back.Length();
                if (length < 0.01f) return false;
                palm.Fingers = Math.Min(palm.Fingers, Vector3.Dot(tips[i] - knuckles[i], back) / (length * length));
            }
            return true;
        }
    }

    /// <summary>
    /// Decides when the palm menu is open.
    ///
    /// It opens when the palm faces the user with the fingers open, near the middle of the view,
    /// for a moment. Next to a panel, or while the hand holds a control, it stays closed, so
    /// playing never opens it. It closes a little after the palm turns away or the hand goes
    /// down, but never under a finger. Once it is open the limits are wider, so a hand that
    /// isn't quite steady doesn't close it.
    ///
    /// The numbers are first guesses, to be tuned in the headset.
    /// </summary>
    public sealed class PalmOpen
    {
        public const float OpenAfter = 0.3f, CloseAfter = 0.4f; // seconds
        const float FacingOpen = 45f, FacingClose = 65f;        // degrees between the palm and the way to the eyes
        const float ViewOpen = 35f, ViewClose = 45f;            // degrees off the middle of the view
        const float FingersOpen = 0.5f;
        /// <summary>It never opens with the hand nearer than this to a panel, meters.</summary>
        public const float ClearOfPanels = 0.05f;
        /// <summary>The menu stands still while the pressing finger is this close.</summary>
        public const float FreezeWithin = 0.08f;
        /// <summary>A palm held up this long without opening the menu is told why, seconds.</summary>
        public const float ExplainAfter = 0.8f;
        const float FreezeUntil = 0.095f; // further to leave than to enter, so it doesn't jerk at the limit

        public enum Reason { None, NearPanel, Busy, FingersBent, TurnedAway }

        public struct Reading
        {
            public bool Tracked;
            public float FacingDegrees, ViewDegrees, Fingers;
            /// <summary>From the hand to the nearest panel, meters.</summary>
            public float PanelDistance;
            /// <summary>The hand holds a fader, dial or move handle.</summary>
            public bool Busy;
            /// <summary>From the other hand's fingertip to the menu, meters. Only while it is open.</summary>
            public float FingerDistance;
            /// <summary>That fingertip is on the menu.</summary>
            public bool Touching;
        }

        public bool IsOpen { get; private set; }
        public bool Frozen { get; private set; }

        /// <summary>What keeps the menu closed although the user seems to be asking for it.</summary>
        public Reason Blocked { get; private set; }

        float _since = -1f, _heldAt, _askingSince = -1f;
        bool _turnAwayFirst;

        public bool Step(float now, in Reading r)
        {
            bool open = Decide(now, r);
            var why = open || _turnAwayFirst ? Reason.None : WhyNot(r);
            if (why == Reason.None) _askingSince = -1f;
            else if (_askingSince < 0f) _askingSince = now;
            Blocked = why != Reason.None && now - _askingSince >= ExplainAfter ? why : Reason.None;
            return open;
        }

        static Reason WhyNot(in Reading r)
        {
            if (!r.Tracked || r.FacingDegrees > FacingClose || r.ViewDegrees > ViewClose) return Reason.None; // not asking
            if (r.Busy) return Reason.Busy;
            if (r.PanelDistance < ClearOfPanels) return Reason.NearPanel;
            if (r.Fingers < FingersOpen) return Reason.FingersBent;
            return r.FacingDegrees > FacingOpen || r.ViewDegrees > ViewOpen ? Reason.TurnedAway : Reason.None;
        }

        bool Decide(float now, in Reading r)
        {
            bool wide = IsOpen || _turnAwayFirst;
            bool held = r.Tracked && r.FacingDegrees <= (wide ? FacingClose : FacingOpen) &&
                        r.ViewDegrees <= (wide ? ViewClose : ViewOpen) && (wide || r.Fingers >= FingersOpen);
            if (IsOpen)
            {
                Frozen = r.Touching || r.FingerDistance <= (Frozen ? FreezeUntil : FreezeWithin);
                // Two hands this close can hide each other from the cameras. That isn't turning the palm away.
                if (held || r.Touching || (!r.Tracked && Frozen)) _heldAt = now;
                else if (now - _heldAt >= CloseAfter) End();
                return IsOpen;
            }
            if (!held) _turnAwayFirst = false;
            if (!held || _turnAwayFirst || r.Busy || r.PanelDistance < ClearOfPanels)
            {
                _since = -1f;
                return false;
            }
            if (_since < 0f) _since = now;
            if (now - _since < OpenAfter) return false;
            IsOpen = true;
            _heldAt = now;
            return true;
        }

        /// <summary>Closes it now. The palm must turn away before it opens again.</summary>
        public void Close()
        {
            if (!IsOpen) return;
            End();
            _turnAwayFirst = true;
        }

        /// <summary>It may open again at once, for a palm that has stayed up since <see cref="Close"/>.</summary>
        public void Rearm() => _turnAwayFirst = false;

        void End()
        {
            IsOpen = Frozen = false;
            _since = -1f;
        }

        const float ClearOfPalm = 0.072f, ClearOfTip = 0.020f, FurthestOut = 0.110f, AbovePalm = 0.012f;

        /// <summary>
        /// Where the menu goes: its near edge just past the hand, or past the fingers if they lean that way,
        /// and its lower edge a little above the middle of the palm. Returns the way from there to the
        /// menu's middle, right and up as the user sees it, meters.
        /// </summary>
        /// <param name="toRight">To the right of the hand (a left hand) or to the left.</param>
        /// <param name="tipRight">How far to the right of the palm's middle the fingertips are.</param>
        public static (float right, float up) Place(bool toRight, float tipRight, float width, float height)
        {
            float lean = (toRight ? tipRight : -tipRight) + ClearOfTip;
            float across = Math.Min(FurthestOut, Math.Max(ClearOfPalm, lean)) + width / 2f;
            return (toRight ? across : -across, AbovePalm + height / 2f);
        }

        /// <summary>How far a point is from a flat rectangle around the origin, given its place on it and its height.</summary>
        public static float Distance(float x, float y, float height, float left, float right, float near, float far)
        {
            float dx = Math.Max(0f, Math.Max(left - x, x - right)), dy = Math.Max(0f, Math.Max(near - y, y - far));
            return (float)Math.Sqrt(dx * dx + dy * dy + height * height);
        }
    }
}
