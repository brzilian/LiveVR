using System;
using System.Collections.Generic;

// The transport bar's logic: pure C# with no Unity calls, so tools/transport-check can run it
// against made-up presses. Times are in seconds.
namespace LiveVR.Interaction
{
    /// <summary>
    /// A button that acts only after it has been held for <see cref="HoldSeconds"/>, so a stray
    /// touch can't stop the music.
    /// </summary>
    public sealed class HoldButton
    {
        public const float HoldSeconds = 0.5f, HintSeconds = 1.4f;

        float _since = -1f, _hintUntil = -1f;

        /// <summary>0..1 while held.</summary>
        public float Fill { get; private set; }

        public void Press(float now)
        {
            _since = now;
            _hintUntil = -1f;
        }

        public void Release(float now)
        {
            if (_since >= 0f) _hintUntil = now + HintSeconds; // too short: say how it works
            _since = -1f;
            Fill = 0f;
        }

        /// <summary>True once, when it has been held long enough.</summary>
        public bool Step(float now)
        {
            if (_since < 0f) return false;
            Fill = Math.Min(1f, (now - _since) / HoldSeconds);
            if (Fill < 1f) return false;
            _since = -1f; // done; letting go now is not a short press
            Fill = 0f;
            return true;
        }

        /// <summary>Whether to say "Keep holding".</summary>
        public bool Hint(float now) => _since >= 0f || now < _hintUntil;
    }

    /// <summary>
    /// The tempo the user is setting. Live reports back up to a tenth of a second later, so
    /// until it does the new tempo counts here, and quick presses add up.
    /// </summary>
    public sealed class TempoControl
    {
        public const double Min = 20, Max = 999;
        public const float RepeatAfter = 0.5f, RepeatEvery = 0.1f;
        const float TrustFor = 1f;       // Live didn't take it: go back to what it says
        const float ResendAfter = 0.15f; // UDP may drop the last one
        const float ShowChange = 0.7f;

        readonly Action<float> _send;
        double? _target;
        float _targetUntil, _repeatAt, _resendAt = -1f, _changedUntil = -1f;
        int _direction;

        public TempoControl(Action<float> send) => _send = send;

        /// <summary>Tempo buttons and tapping go in whole BPM or in tenths.</summary>
        public bool Tenths;

        double StepSize => Tenths ? 0.1 : 1;

        public double Tempo(float liveTempo) => _target ?? Math.Round(liveTempo, 2);

        /// <summary>It changed here a moment ago.</summary>
        public bool Changed(float now) => now < _changedUntil;

        /// <summary>One step up (1) or down (-1), and more of them until <see cref="Release"/>.</summary>
        public void Press(float now, int direction, float liveTempo)
        {
            _direction = direction;
            _repeatAt = now + RepeatAfter;
            Set(now, Next(Tempo(liveTempo), direction, StepSize));
        }

        public void Release() => _direction = 0;

        public void SetRounded(float now, double bpm) => Set(now, Math.Round(bpm / StepSize) * StepSize);

        /// <summary>Call every frame.</summary>
        public void Step(float now, float liveTempo)
        {
            if (_direction != 0 && now >= _repeatAt)
            {
                _repeatAt = now + RepeatEvery;
                Set(now, Next(Tempo(liveTempo), _direction, StepSize));
            }
            if (_target == null) return;
            if (Math.Abs(liveTempo - _target.Value) < 0.005)
            {
                _target = null;
                _resendAt = -1f;
            }
            else if (_resendAt >= 0f && now >= _resendAt)
            {
                _resendAt = -1f;
                _send((float)_target.Value);
            }
            else if (now >= _targetUntil) _target = null;
        }

        void Set(float now, double bpm)
        {
            bpm = Math.Round(Math.Max(Min, Math.Min(Max, bpm)), 2);
            _target = bpm;
            _targetUntil = now + TrustFor;
            _resendAt = now + ResendAfter;
            _changedUntil = now + ShowChange;
            _send((float)bpm);
        }

        /// <summary>The next whole step in that direction: 120.4 goes up to 121 and down to 120.</summary>
        public static double Next(double tempo, int direction, double step)
        {
            double q = tempo / step;
            const double e = 1e-6;
            return (direction > 0 ? Math.Floor(q + e) + 1 : Math.Ceiling(q - e) - 1) * step;
        }
    }

    /// <summary>
    /// Tempo from taps. The fourth tap sets it and more make it steadier. Hand tracking sees
    /// every tap late by about the same, which doesn't change the time between them.
    /// </summary>
    public sealed class TapTempo
    {
        public const int Needed = 4, Used = 8;
        public const float ForgetAfter = 2f;
        const float MissedTap = 1.6f; // a gap this much longer than the others: a new count

        readonly List<float> _taps = new List<float>();

        public int Count => _taps.Count;

        /// <summary>The tempo once there are enough taps, else 0.</summary>
        public double Tap(float now)
        {
            int n = _taps.Count;
            if (n > 0)
            {
                float gap = now - _taps[n - 1];
                if (gap > ForgetAfter || (n > 1 && gap > MissedTap * (_taps[n - 1] - _taps[0]) / (n - 1))) _taps.Clear();
            }
            _taps.Add(now);
            if (_taps.Count > Used) _taps.RemoveAt(0);
            float all = now - _taps[0];
            return _taps.Count >= Needed && all > 0f ? 60.0 * (_taps.Count - 1) / all : 0;
        }

        /// <summary>Call every frame.</summary>
        public void Step(float now)
        {
            if (_taps.Count > 0 && now - _taps[_taps.Count - 1] > ForgetAfter) _taps.Clear();
        }
    }

    /// <summary>
    /// Live's launch quantization: how long a launched clip waits. Like the tempo, a new choice
    /// counts here until Live reports it.
    /// </summary>
    public sealed class LaunchQuantization
    {
        // In Live's own order and numbering.
        static readonly string[] Names =
            { "None", "8 Bars", "4 Bars", "2 Bars", "1 Bar", "1/2", "1/2T", "1/4", "1/4T", "1/8", "1/8T", "1/16", "1/16T", "1/32" };

        int _chosen = -1;
        float _until;

        public static string Name(int value) => value >= 0 && value < Names.Length ? Names[value] : "";

        public int Value(float now, int live)
        {
            if (_chosen == live || now >= _until) _chosen = -1;
            return _chosen >= 0 ? _chosen : live;
        }

        /// <summary>The next value: launches more often (1) or less often (-1), or -1 at the end. None comes after 1/32.</summary>
        public static int Next(int value, int step)
        {
            int last = Names.Length - 1, at = (value == 0 ? last + 1 : value) + step;
            return at < 1 || at > last + 1 ? -1 : at > last ? 0 : at;
        }

        /// <summary>Returns the value to send, or -1 at the end.</summary>
        public int Move(float now, int live, int step)
        {
            int next = Next(Value(now, live), step);
            if (next < 0) return -1;
            _chosen = next;
            _until = now + 1f;
            return next;
        }
    }
}
