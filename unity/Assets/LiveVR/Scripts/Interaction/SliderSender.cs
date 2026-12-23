using System;
using UnityEngine;

namespace LiveVR.Interaction
{
    /// <summary>
    /// Sends a slider's moves to Live: at most 30 a second, always the last one, and that
    /// one twice, because UDP may drop it and the fader would then spring back.
    /// </summary>
    public sealed class SliderSender
    {
        public readonly TouchSlider Slider;
        const float SendInterval = 1f / 30f, ResendAfter = 0.1f;

        readonly Func<int> _currentTarget;
        readonly Action<int, float> _send;
        int _target;
        bool _dirty, _moved;
        float _next, _resendAt = -1f;

        public SliderSender(TouchSlider slider, Func<int> currentTarget, Action<int, float> send)
        {
            Slider = slider;
            _currentTarget = currentTarget;
            _send = send;
            slider.Grabbed += () =>
            {
                _target = _currentTarget(); // stays this track (or rack) until let go
                _dirty = _moved = false;
                _resendAt = -1f;
            };
            slider.Changed += v => _dirty = _moved = true;
            slider.Released += () =>
            {
                if (!_moved) return;
                _dirty = false;
                _send(_target, Slider.Value);
                _resendAt = Time.unscaledTime + ResendAfter;
            };
        }

        public void Update()
        {
            float now = Time.unscaledTime;
            if (_dirty && now >= _next)
            {
                _dirty = false;
                _next = now + SendInterval;
                _send(_target, Slider.Value);
            }
            if (_resendAt > 0f && now >= _resendAt)
            {
                _resendAt = -1f;
                _send(_target, Slider.Value);
            }
        }

        /// <summary>The control now stands for something else: let go, and send nothing more.</summary>
        public void Cancel()
        {
            _dirty = _moved = false;
            _resendAt = -1f;
            Slider.Cancel();
        }
    }
}
