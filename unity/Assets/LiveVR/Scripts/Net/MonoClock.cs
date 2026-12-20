using System.Diagnostics;

namespace LiveVR.Net
{
    /// <summary>Monotonic microseconds since some fixed point. Never jumps with wall-clock changes.</summary>
    public static class MonoClock
    {
        static readonly double TicksToMicros = 1_000_000.0 / Stopwatch.Frequency;

        public static long NowMicros => (long)(Stopwatch.GetTimestamp() * TicksToMicros);
    }
}
