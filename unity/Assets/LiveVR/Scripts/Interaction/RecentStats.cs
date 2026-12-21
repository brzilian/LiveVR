using System;

namespace LiveVR.Interaction
{
    /// <summary>The last N values of a measurement, with last and median, for the readout.</summary>
    public sealed class RecentStats
    {
        readonly float[] _values;
        readonly float[] _sorted;
        int _next, _count;

        public RecentStats(int capacity)
        {
            _values = new float[capacity];
            _sorted = new float[capacity];
        }

        public int Count => _count;
        public float Last { get; private set; } = float.NaN;

        public void Add(float v)
        {
            _values[_next] = v;
            _next = (_next + 1) % _values.Length;
            if (_count < _values.Length) _count++;
            Last = v;
        }

        public float Median
        {
            get
            {
                if (_count == 0) return float.NaN;
                Array.Copy(_values, _sorted, _count);
                Array.Sort(_sorted, 0, _count);
                return _count % 2 == 1 ? _sorted[_count / 2] : 0.5f * (_sorted[_count / 2 - 1] + _sorted[_count / 2]);
            }
        }
    }
}
