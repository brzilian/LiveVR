namespace LiveVR.Interaction
{
    /// <summary>
    /// Two quick taps on a dial. A tap is a short press without any drag in it, so two short
    /// strokes in a row don't count. Pure logic with no Unity calls, checked by tools/device-check.
    /// </summary>
    public sealed class QuickTaps
    {
        /// <summary>The longest press that is a tap, and the longest time from one tap's end to the next one's start.</summary>
        public const float TapSeconds = 0.35f, GapSeconds = 0.40f;

        float _down, _lastTap = -100f;
        bool _second;

        public void Press(float now)
        {
            _down = now;
            _second = now - _lastTap <= GapSeconds;
        }

        /// <summary>True at the end of the second tap.</summary>
        public bool Release(float now, bool dragged)
        {
            bool tap = !dragged && now - _down <= TapSeconds, both = tap && _second;
            _lastTap = tap && !both ? now : -100f;
            return both;
        }
    }
}
