using System.Collections.Generic;
using UnityEngine;

namespace LiveVR.Input
{
    /// <summary>
    /// The fingertips that can press pads this frame, in world space. Providers
    /// (hand tracking, test transforms) fill it early in the frame; PokeTargets read it.
    /// </summary>
    public static class Fingertips
    {
        public struct Tip
        {
            public int Id;          // stable per finger, e.g. 0 = left index, 1 = right index
            public Vector3 Position;
        }

        static readonly List<Tip> _tips = new List<Tip>();
        static int _frame = -1;

        public static IReadOnlyList<Tip> Current
        {
            get
            {
                if (_frame != Time.frameCount) _tips.Clear(); // providers stopped reporting
                return _tips;
            }
        }

        public static void Report(int id, Vector3 position)
        {
            if (_frame != Time.frameCount)
            {
                _tips.Clear();
                _frame = Time.frameCount;
            }
            _tips.Add(new Tip { Id = id, Position = position });
        }
    }
}
