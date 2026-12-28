using System;

namespace LiveVR.Interaction
{
    /// <summary>What doesn't answer. Everything: neither the bridge nor Live, so most likely the network.</summary>
    public enum Missing { Nothing, Everything, Live, Bridge }

    /// <summary>
    /// Decides what to say when the connection drops: nothing for a moment, then a banner, then a
    /// panel with what to check. When all is well again it says so briefly and the panel goes.
    ///
    /// The bridge and Live are noticed to be gone, and come back, one shortly after the other. So
    /// that the words don't change under the reader's eyes, it settles before it names another part.
    /// </summary>
    public sealed class ConnectionWatch
    {
        public const float BannerAfter = 0.4f; // s after a part went quiet, which itself takes 1.5 s (Live: up to 3 s)
        public const float PanelAfter = 3.5f;  // so about 5 s after the last answer
        /// <summary>At the start, where connecting takes a moment anyway.</summary>
        public const float FirstBannerAfter = 1.2f;
        const float SettleFor = 2.5f, BackFor = 1.8f;

        /// <summary>What to name now.</summary>
        public Missing Shown { get; private set; }
        public bool Banner { get; private set; }
        /// <summary>"Connected again".</summary>
        public bool Back { get; private set; }
        public bool Panel { get; private set; }
        /// <summary>It was connected at least once since the start.</summary>
        public bool WasUp { get; private set; }

        bool _closed, _noticed;
        float _since = -1f, _otherSince = -1f, _backUntil = -1f;

        public void Step(float now, bool bridge, bool live)
        {
            var missing = bridge ? live ? Missing.Nothing : Missing.Live : live ? Missing.Bridge : Missing.Everything;
            if (missing == Missing.Nothing)
            {
                if (_noticed && WasUp) _backUntil = now + BackFor;
                WasUp = true;
                Shown = Missing.Nothing;
                Banner = Panel = _closed = _noticed = false;
                _since = _otherSince = -1f;
                Back = now < _backUntil;
                return;
            }
            Back = false;
            _backUntil = -1f;
            if (_since < 0f) _since = now;

            if (Shown == Missing.Nothing || missing == Shown) _otherSince = -1f;
            else if (_otherSince < 0f) _otherSince = now;
            if (Shown == Missing.Nothing || missing == Missing.Everything || _otherSince >= 0f && now - _otherSince >= SettleFor)
            {
                Shown = missing;
                _otherSince = -1f;
            }

            _noticed |= now - _since >= (WasUp ? BannerAfter : FirstBannerAfter);
            Panel = !_closed && now - _since >= PanelAfter;
            Banner = _noticed && !Panel;
        }

        /// <summary>The user closed the panel: it stays away until the next drop. The banner goes on.</summary>
        public void Close() => _closed = true;
    }
}
