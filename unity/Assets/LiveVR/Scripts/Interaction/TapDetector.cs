using System;

namespace LiveVR.Interaction
{
    /// <summary>
    /// Tunable tap detection, shown in the Inspector on every <see cref="PokeTarget"/>
    /// (and copied to the pads from SpikeRig). Distances in meters, times in seconds.
    /// </summary>
    [Serializable]
    public class TapSettings
    {
        [UnityEngine.Tooltip("How far past the surface the fingertip must go to press by contact, meters. 0 = at the surface.")]
        public float pressDepth = 0.006f;
        [UnityEngine.Tooltip("A fingertip this far above the surface arms the target and shows hover, meters.")]
        public float hoverDistance = 0.05f;

        [UnityEngine.Tooltip("Fire early when the fingertip is moving down fast enough to reach the press depth within Lead Time.")]
        public bool predict = true;
        [UnityEngine.Tooltip("How far ahead to predict the fingertip, seconds. More = earlier notes, but more notes from fingers that stop just above the pad.")]
        public float leadTime = 0.065f;
        [UnityEngine.Tooltip("Slowest downward fingertip speed that can fire early, m/s. Lower = more early notes, more false ones.")]
        public float minSpeed = 0.1f;
        [UnityEngine.Tooltip("Early firing only happens this close above the surface, meters.")]
        public float predictWindow = 0.02f;

        [UnityEngine.Tooltip("Re-arm: after a press, the fingertip only has to rise this far from its lowest point to allow the next tap, meters. " +
                             "It doesn't need to clear the surface, so fast taps that tracking smooths out still count.")]
        public float rearmDistance = 0.005f;
        [UnityEngine.Tooltip("Shortest time between two presses of one fingertip, seconds. 16th notes at 120 BPM are 0.125 s apart.")]
        public float retriggerTime = 0.06f;
        [UnityEngine.Range(0.05f, 1f)]
        [UnityEngine.Tooltip("Weight of the newest hand sample in the speed estimate. 1 = raw (noisy), lower = smoother but slower to react.")]
        public float speedSmoothing = 1f;

        public TapSettings Clone() => (TapSettings)MemberwiseClone();
    }

    public enum TapEvent { None, Press, Release }

    /// <summary>
    /// Tap state for one fingertip over one target. Pure C#, no Unity calls, so the
    /// simulator in tools/tap-sim can run the exact same code.
    ///
    /// Input each frame: the fingertip's height above the target surface (finger pad,
    /// not joint), whether it is over the footprint, and the time. Hand tracking often
    /// updates slower than the display, so a frame whose height is unchanged is treated
    /// as "no new sample" and the speed estimate is kept, not zeroed.
    /// </summary>
    public sealed class TapTracker
    {
        public enum Phase { Away, Armed, Down }

        public Phase State { get; private set; }
        /// <summary>Downward is negative, m/s, smoothed over hand-tracking samples.</summary>
        public float Speed { get; private set; }
        /// <summary>True if the last press fired from prediction, before the fingertip reached the press depth.</summary>
        public bool LastPressPredicted { get; private set; }
        /// <summary>Lowest height reached during the last finished press, meters. Above the surface means the finger may never have touched.</summary>
        public float LastPressLowest { get; private set; }

        /// <summary>Downward speed when the last press fired, m/s (positive = down).</summary>
        public float LastPressSpeed { get; private set; }

        float _height = float.NaN;
        float _awaitContactSince = -1f; // time of a predicted press still waiting for the tracked finger to reach the press depth
        float _gain = float.NaN;

        /// <summary>
        /// After a predicted press, once the tracked fingertip actually reaches the press depth:
        /// how long before that the note fired, in seconds. Returns true once per press.
        /// </summary>
        public bool TakeEarlyGain(out float seconds)
        {
            seconds = _gain;
            if (float.IsNaN(_gain)) return false;
            _gain = float.NaN;
            return true;
        }
        float _sampleTime;
        float _extreme;          // highest point while armed, lowest while down
        float _lastPressAt = float.NegativeInfinity;

        public void Reset()
        {
            State = Phase.Away;
            Speed = 0;
            _height = float.NaN;
        }

        public TapEvent Step(float time, float height, bool inside, bool wide, TapSettings s)
        {
            // Speed from new samples only.
            if (float.IsNaN(_height))
            {
                _height = height;
                _sampleTime = time;
            }
            else if (height != _height)
            {
                float dt = time - _sampleTime;
                if (dt > 0.15f) Speed = 0; // tracking gap: start over
                else if (dt > 1e-4f)
                {
                    float raw = (height - _height) / dt;
                    Speed += (raw - Speed) * Clamp01(s.speedSmoothing);
                }
                _height = height;
                _sampleTime = time;
            }

            switch (State)
            {
                case Phase.Away:
                    // Arm only from above, inside the footprint: no presses from the side or below.
                    if (inside && height > 0f && height <= s.hoverDistance)
                    {
                        State = Phase.Armed;
                        _extreme = height;
                    }
                    return TapEvent.None;

                case Phase.Armed:
                {
                    if (!inside || height > s.hoverDistance) { State = Phase.Away; return TapEvent.None; }
                    if (height > _extreme) _extreme = height;

                    // Came down from above the surface, or fell far enough after a re-arm.
                    bool travelled = _extreme > 0f || _extreme - height >= s.rearmDistance;
                    bool rested = time - _lastPressAt >= s.retriggerTime;
                    bool contact = height <= -s.pressDepth;
                    bool predicted = false;
                    if (!contact && s.predict && Speed <= -s.minSpeed && height <= s.predictWindow)
                    {
                        // Extrapolate from the last sample, counting how stale it already is.
                        float ahead = (time - _sampleTime) + s.leadTime;
                        predicted = height + Speed * ahead <= -s.pressDepth;
                    }
                    if (travelled && rested && (contact || predicted))
                    {
                        State = Phase.Down;
                        _extreme = height;
                        _lastPressAt = time;
                        LastPressPredicted = !contact;
                        LastPressSpeed = -Speed;
                        _awaitContactSince = contact ? -1f : time;
                        return TapEvent.Press;
                    }
                    return TapEvent.None;
                }

                case Phase.Down:
                    if (height < _extreme) _extreme = height;
                    if (_awaitContactSince >= 0f && height <= -s.pressDepth)
                    {
                        _gain = time - _awaitContactSince;
                        _awaitContactSince = -1f;
                    }
                    if (!wide || height > s.hoverDistance)
                    {
                        LastPressLowest = _extreme;
                        _awaitContactSince = -1f;
                        State = Phase.Away;
                        return TapEvent.Release;
                    }
                    // Re-arm on the way back up, measured from the lowest point.
                    if (height - _extreme >= s.rearmDistance)
                    {
                        LastPressLowest = _extreme;
                        _awaitContactSince = -1f;
                        State = Phase.Armed;
                        _extreme = height;
                        return TapEvent.Release;
                    }
                    return TapEvent.None;
            }
            return TapEvent.None;
        }

        static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
    }
}
