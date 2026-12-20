using System.Collections.Generic;

namespace LiveVR.Net
{
    /// <summary>
    /// NTP-style estimate of (bridge clock - headset clock) from PING/PONG exchanges.
    /// The sample with the lowest round trip in a recent window is trusted, since its
    /// error is at most half its round trip. Same maths as bridge/livevr_bridge/clocksync.py.
    /// </summary>
    public class ClockSync
    {
        readonly Queue<(double offset, double rtt)> _samples = new Queue<(double, double)>();
        readonly int _window;

        public ClockSync(int window = 25) { _window = window; }

        public bool Valid => _samples.Count > 0;
        public long OffsetMicros { get; private set; }
        public double BestRttMicros { get; private set; }

        public void Add(long t0, long t1, long t2, long t3)
        {
            double offset = ((t1 - t0) + (double)(t2 - t3)) / 2.0;
            double rtt = (t3 - t0) - (double)(t2 - t1);
            _samples.Enqueue((offset, rtt));
            while (_samples.Count > _window) _samples.Dequeue();

            var best = (offset: 0.0, rtt: double.MaxValue);
            foreach (var s in _samples)
                if (s.rtt < best.rtt) best = s;
            OffsetMicros = (long)System.Math.Round(best.offset);
            BestRttMicros = best.rtt;
        }

        public void Reset()
        {
            _samples.Clear();
            OffsetMicros = 0;
            BestRttMicros = 0;
        }
    }
}
