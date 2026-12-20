using System;
using System.Collections.Generic;

namespace LiveVR.Net
{
    /// <summary>Keeps the last N samples in milliseconds and reports median and p95.</summary>
    public class LatencyStats
    {
        readonly List<double> _values = new List<double>();
        readonly int _capacity;
        double[] _scratch = Array.Empty<double>();

        public LatencyStats(int capacity = 1000) { _capacity = capacity; }

        public int Count => _values.Count;
        public double Last { get; private set; } = double.NaN;

        public void Add(double ms)
        {
            if (_values.Count == _capacity) _values.RemoveAt(0);
            _values.Add(ms);
            Last = ms;
        }

        public void Clear()
        {
            _values.Clear();
            Last = double.NaN;
        }

        public double Median => Percentile(50);
        public double P95 => Percentile(95);

        /// <summary>Linear interpolation between closest ranks, like the Python side.</summary>
        public double Percentile(double p)
        {
            int n = _values.Count;
            if (n == 0) return double.NaN;
            if (_scratch.Length < n) _scratch = new double[_capacity];
            _values.CopyTo(_scratch);
            Array.Sort(_scratch, 0, n);
            double k = (n - 1) * p / 100.0;
            int lo = (int)Math.Floor(k), hi = (int)Math.Ceiling(k);
            return _scratch[lo] + (_scratch[hi] - _scratch[lo]) * (k - lo);
        }
    }
}
