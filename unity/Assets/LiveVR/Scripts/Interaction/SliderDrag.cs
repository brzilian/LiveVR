using System;
using System.Collections.Generic;

namespace LiveVR.Interaction
{
    /// <summary>
    /// The touch-and-drag gesture for one fingertip on one slider. Pure logic with no Unity
    /// calls, so tools/slider-check can run it against made-up finger paths.
    ///
    /// Touch the slider from above and slide. The value moves by how far the finger moves;
    /// it never jumps to where the finger landed, so touching a fader is safe on stage.
    /// There is nothing solid to stop the finger, so letting go must not nudge the value:
    ///  - Lifting: the value freezes a few millimeters up, before the touch ends at 10 mm.
    ///  - Dropping the hand down through the panel: the touch ends, and the last moment of
    ///    movement (the drop itself) is taken back.
    /// </summary>
    public sealed class SliderDrag
    {
        public enum Phase { Idle, Armed, Held }

        // Heights are the finger pad above the slider's surface, meters.
        public const float HoverHeight = 0.05f;
        public const float TouchDepth = 0.002f;
        public const float FreezeHeight = 0.004f;
        public const float LiftHeight = 0.010f;
        public const float DropDepth = 0.030f;
        /// <summary>Movement before the value starts to follow, so a touch alone changes nothing.</summary>
        public const float Slop = 0.002f;
        /// <summary>A bigger step in one frame is a tracking glitch, not a finger.</summary>
        public const float GlitchStep = 0.05f;
        public const float DropUndoSeconds = 0.15f;
        /// <summary>Hand tracking may lose the finger this long without ending the touch.</summary>
        public const float LostSeconds = 0.25f;

        public Phase State { get; private set; }

        float _anchor, _total, _lastSeen;
        bool _moving, _frozen;
        readonly Queue<KeyValuePair<float, float>> _recent = new Queue<KeyValuePair<float, float>>(); // time, total

        /// <summary>
        /// Feed one frame. <paramref name="along"/> is the finger's position on the slider's axis.
        /// Returns how far to move the value this frame, in meters along that axis.
        /// </summary>
        public float Step(float now, float height, bool inside, float along)
        {
            _lastSeen = now;
            switch (State)
            {
                case Phase.Idle:
                    // Only from above: a hand coming in from the side or from below never arms.
                    if (inside && height > 0f && height < HoverHeight) State = Phase.Armed;
                    return 0f;

                case Phase.Armed:
                    if (!inside || height >= HoverHeight) State = Phase.Idle;
                    else if (height <= -TouchDepth)
                    {
                        State = Phase.Held;
                        _anchor = along;
                        _total = 0f;
                        _moving = _frozen = false;
                        _recent.Clear();
                    }
                    return 0f;
            }

            if (height > LiftHeight)
            {
                State = Phase.Idle;
                return 0f;
            }
            if (height < -DropDepth)
            {
                State = Phase.Idle;
                float before = _recent.Count > 0 ? _recent.Peek().Value : 0f;
                return before - _total;
            }
            if (height > FreezeHeight)
            {
                _frozen = true;
                return 0f;
            }
            float delta = along - _anchor;
            if (_frozen || Math.Abs(delta) > GlitchStep)
            {
                // Pick up from here without a jump.
                _frozen = false;
                _anchor = along;
                delta = 0f;
            }
            else if (!_moving)
            {
                if (Math.Abs(delta) < Slop) return 0f;
                _moving = true;
                _anchor = along;
                delta = 0f;
            }
            _anchor = along;
            _total += delta;
            _recent.Enqueue(new KeyValuePair<float, float>(now, _total));
            // Keep the newest entry that is at least DropUndoSeconds old at the front.
            while (_recent.Count > 1 && now - SecondTime() >= DropUndoSeconds) _recent.Dequeue();
            return delta;
        }

        float SecondTime()
        {
            var e = _recent.GetEnumerator();
            e.MoveNext();
            e.MoveNext();
            return e.Current.Key;
        }

        /// <summary>Feed a frame in which the finger isn't tracked.</summary>
        public void Lost(float now)
        {
            if (State == Phase.Held && now - _lastSeen <= LostSeconds) _frozen = true;
            else State = Phase.Idle;
        }

        public void Cancel() => State = Phase.Idle;
    }
}
