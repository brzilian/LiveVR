using System;
using System.Numerics;

namespace LiveVR.Interaction
{
    /// <summary>
    /// Where a panel goes that has to open straight ahead at eye level, whatever the head did just then.
    ///
    /// When the app starts the headset may not be on yet, or not know where it is and report the
    /// floor. So the panel comes along with the head until it has been looked at for a moment, or a
    /// finger comes near it. Then it stays, so that it isn't in the way of the Mac's screen. If the
    /// head jumps, which means the headset has only now found its place, it starts over.
    /// </summary>
    public sealed class EyeLevel
    {
        public const float SeenFor = 1.5f;                     // s
        const float InView = 25f, TurnedAway = 10f;            // degrees
        const float MovedAway = 0.04f, Jump = 0.3f;            // m
        const float Tremble = 0.0002f;                         // m; a head is never quite still, a headset on a desk is

        readonly float _distance;
        bool _started;
        Vector3 _last, _from, _seenFrom;
        float _seenSince = -1f;
        bool _alive;

        public EyeLevel(float distance) => _distance = distance;

        /// <summary>The panel's middle.</summary>
        public Vector3 Position { get; private set; }
        /// <summary>The way you look at it, degrees round the vertical axis. 0 is +Z.</summary>
        public float Yaw { get; private set; }
        /// <summary>It stays where it is.</summary>
        public bool Settled { get; private set; }
        /// <summary>This frame it has to go there at once, not glide.</summary>
        public bool Snap { get; private set; }

        /// <param name="touched">A finger is near the panel, or a hand holds it.</param>
        public void Step(float now, Vector3 head, Vector3 gaze, bool touched)
        {
            Snap = !_started || Vector3.Distance(head, _last) > Jump;
            _last = head;
            if (Snap)
            {
                _started = true;
                Settled = false;
                Ahead(head, gaze);
                return;
            }
            if (Settled) return;
            if (touched)
            {
                Settled = true;
                return;
            }
            if (Vector3.Distance(head, _from) > MovedAway || Math.Abs(Turn(YawOf(gaze) - Yaw)) > TurnedAway) Ahead(head, gaze);

            var to = Vector3.Normalize(Position - head);
            float off = MathF.Acos(Math.Clamp(Vector3.Dot(to, Vector3.Normalize(gaze)), -1f, 1f)) * 180f / MathF.PI;
            if (off > InView)
            {
                _seenSince = -1f;
                return;
            }
            if (_seenSince < 0f)
            {
                _seenSince = now;
                _seenFrom = head;
                _alive = false;
            }
            _alive |= Vector3.Distance(head, _seenFrom) > Tremble;
            Settled = _alive && now - _seenSince >= SeenFor;
        }

        void Ahead(Vector3 head, Vector3 gaze)
        {
            _from = head;
            _seenSince = -1f;
            Yaw = YawOf(gaze);
            float a = Yaw * MathF.PI / 180f;
            Position = head + new Vector3(MathF.Sin(a), 0, MathF.Cos(a)) * _distance;
        }

        /// <summary>Looking straight up or down says nothing about the direction: keep the one there was.</summary>
        float YawOf(Vector3 gaze) =>
            gaze.X * gaze.X + gaze.Z * gaze.Z < 0.03f ? Yaw : MathF.Atan2(gaze.X, gaze.Z) * 180f / MathF.PI;

        static float Turn(float degrees) => degrees - 360f * MathF.Floor((degrees + 180f) / 360f);
    }
}
