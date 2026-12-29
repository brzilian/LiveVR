namespace LiveVR.Interaction
{
    /// <summary>
    /// Two quick taps on a dial. <see cref="SliderDrag"/> tells a tap from a drag; this only counts
    /// them. Pure logic with no Unity calls, checked by tools/device-check.
    /// </summary>
    public sealed class QuickTaps
    {
        /// <summary>The longest time from the end of the first tap to the start of the second.</summary>
        public const float GapSeconds = 0.50f;

        float _lastTap = -100f;
        bool _second;

        public void Press(float now) => _second = now - _lastTap <= GapSeconds;

        /// <summary>True at the end of the second tap.</summary>
        public bool Release(float now, bool tap)
        {
            bool both = tap && _second;
            _lastTap = tap && !both ? now : -100f;
            return both;
        }
    }
}
