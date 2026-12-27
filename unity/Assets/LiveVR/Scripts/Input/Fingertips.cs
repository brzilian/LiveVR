using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace LiveVR.Input
{
    /// <summary>
    /// The fingertips that can press pads this frame, in world space. Providers
    /// (hand tracking, test transforms) fill it early in the frame; PokeTargets read it.
    /// </summary>
    [AutoStaticsCleanup]
    public static partial class Fingertips
    {
        public struct Tip
        {
            public int Id;          // stable per finger, e.g. 0 = left index, 1 = right index
            public Vector3 Position;
        }

        // Which control or panel holds each finger. A finger that drags a fader or carries a
        // panel must not also press buttons, or count as the recenter pinch, on the way.
        static readonly Dictionary<int, Object> _owners = new Dictionary<int, Object>();

        /// <summary>Takes a finger for one control. False if another control already holds it.</summary>
        public static bool Capture(int id, Object owner)
        {
            if (IsCapturedByOther(id, owner)) return false;
            _owners[id] = owner;
            return true;
        }

        public static void ReleaseCapture(int id, Object owner)
        {
            if (_owners.TryGetValue(id, out var o) && ReferenceEquals(o, owner)) _owners.Remove(id);
        }

        public static bool IsCapturedByOther(int id, Object owner) =>
            _owners.TryGetValue(id, out var o) && o != null && !ReferenceEquals(o, owner); // o == null: it was destroyed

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
