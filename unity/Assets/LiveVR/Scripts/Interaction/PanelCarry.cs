using System;
using System.Numerics;

namespace LiveVR.Interaction
{
    /// <summary>
    /// Where a panel goes while one or two hands hold its bar. Pure logic with no Unity calls,
    /// so tools/carry-check can run it against made-up hands.
    ///
    ///  - The held point stays in the hand (with two hands, the point midway between them).
    ///  - Height sets the tilt: leaning back low down, upright at eye level, leaning forward
    ///    high up. The panel turns about the bar, so its own tilt changes how high its middle
    ///    is; <see cref="Move"/> solves for the two together.
    ///  - One hand carries the panel round the user and it keeps facing them, or keeps the turn
    ///    it had. Two hands turn it about the vertical axis, like a steering wheel lying flat.
    ///  - It never rolls.
    ///
    /// Taking hold or letting go never makes the panel jump. A tilt that doesn't fit the height
    /// (a panel placed by an older version, or one that opened above another) is corrected
    /// over the first few centimeters the hand moves.
    ///
    /// Meters and degrees, y up. Yaw is clockwise seen from above. Lean is 0 upright, positive
    /// with the top edge away from the user.
    /// </summary>
    public sealed class PanelCarry
    {
        /// <summary>Lean at and below <see cref="BelowEyes"/>, and at and above <see cref="AboveEyes"/>.</summary>
        public float BackDegrees = 50f, ForwardDegrees = 30f;
        /// <summary>Heights of the panel's middle from the eyes where the lean stops growing.</summary>
        public float BelowEyes = 0.26f, AboveEyes = 0.26f;

        /// <summary>Two hands turn a panel at most this far from facing the user.</summary>
        public const float MaxTurn = 60f;
        /// <summary>Two hands leave a panel facing the user when it is turned less than this.</summary>
        public const float Detent = 4f;
        /// <summary>Two hands closer together than this carry the panel but don't turn it: jitter would swing it.</summary>
        public const float MinApart = 0.06f;
        /// <summary>The hand's way over which a tilt that doesn't fit the height is corrected.</summary>
        public const float CorrectOver = 0.06f;
        // The eyes bob when the head nods; the panel should follow only when the user sits down or stands up.
        const float EyeSmoothing = 0.5f;

        public Vector3 Position { get; private set; }
        public float Yaw { get; private set; }
        public float Lean { get; private set; }
        /// <summary>How far two hands have turned the panel since they took hold, degrees.</summary>
        public float TurnedByHands { get; private set; }

        Vector3 _grip;             // the held point in the panel's own space
        Vector3 _from;             // where that point was when the hands took hold
        float _way;                // the farthest the hands have been from there
        float _eyes, _leanError;   // of the tilt at that moment, against the rule
        float _face;               // the yaw that faces the user
        float _turn;               // away from facing the user, before the limits
        float _handsYaw;
        bool _apart;               // _handsYaw is known
        float _limits;             // 0 to 1: how much of the turn limits applies

        /// <summary>The lean for a height of the panel's middle, measured from the eyes.</summary>
        public float LeanAt(float height) =>
            height <= 0f ? BackDegrees * Clamp01(-height / Math.Max(BelowEyes, 0.01f)) : -ForwardDegrees * Clamp01(height / Math.Max(AboveEyes, 0.01f));

        /// <summary>One hand takes hold, or is the one left holding.</summary>
        public void Hold(Vector3 position, float yaw, float lean, Vector3 head, Vector3 hand) =>
            Begin(position, yaw, lean, head, hand);

        /// <summary>Both hands hold it.</summary>
        public void Hold(Vector3 position, float yaw, float lean, Vector3 head, Vector3 left, Vector3 right)
        {
            Begin(position, yaw, lean, head, (left + right) / 2f);
            _apart = Apart(left, right, out _handsYaw);
        }

        void Begin(Vector3 position, float yaw, float lean, Vector3 head, Vector3 held)
        {
            Position = position;
            Yaw = yaw;
            Lean = lean;
            _grip = ToPanel(held - position, yaw, lean);
            _from = held;
            _way = 0f;
            _eyes = head.Y;
            _leanError = lean - LeanAt(position.Y - _eyes);
            _face = Facing(head, held, yaw);
            _turn = Wrap(yaw - _face);
            _apart = false;
            _limits = 0f;
            TurnedByHands = 0f;
        }

        public void Move(Vector3 head, Vector3 hand, float dt)
        {
            Follow(head, hand, dt);
            Place(hand, _face + _turn);
        }

        public void Move(Vector3 head, Vector3 left, Vector3 right, float dt)
        {
            var middle = (left + right) / 2f;
            float was = _face;
            Follow(head, middle, dt);
            _turn = Wrap(_turn + was - _face); // the hands alone say where it points, also when they go round the user
            if (Apart(left, right, out float yaw))
            {
                if (_apart)
                {
                    float by = Wrap(yaw - _handsYaw);
                    _turn += by;
                    TurnedByHands += by;
                }
                _handsYaw = yaw;
                _apart = true;
            }
            else _apart = false;

            // The limits come in as the hands start to turn it, so taking hold of a panel that is
            // a little off doesn't snap it straight.
            _limits = Math.Max(_limits, Clamp01(Math.Abs(TurnedByHands) / (2f * Detent)));
            Place(middle, _face + _turn + (Limited(_turn) - _turn) * _limits);
        }

        void Follow(Vector3 head, Vector3 held, float dt)
        {
            _eyes += (head.Y - _eyes) * (1f - (float)Math.Exp(-dt / EyeSmoothing));
            _face = Facing(head, held, _face);
            _way = Math.Max(_way, Vector3.Distance(held, _from));
        }

        void Place(Vector3 held, float yaw)
        {
            float error = _leanError * (1f - Smooth(_way / CorrectOver));
            // The middle's height follows from the lean and the lean from the height. Going up, the
            // held point always goes up too (for any panel under about 60 cm deep), so halving finds it.
            float reach = _grip.Length() + 0.01f, low = held.Y - _eyes - reach, high = held.Y - _eyes + reach;
            for (int i = 0; i < 24; i++)
            {
                float mid = (low + high) / 2f;
                if (mid + FromPanel(_grip, 0f, LeanAt(mid) + error).Y < held.Y - _eyes) low = mid;
                else high = mid;
            }
            Lean = LeanAt((low + high) / 2f) + error;
            Yaw = Wrap(yaw);
            Position = held - FromPanel(_grip, Yaw, Lean);
        }

        /// <summary>Within the limit, and flat around facing the user, without a step where that ends.</summary>
        static float Limited(float turn)
        {
            float a = Math.Abs(turn);
            a = a < Detent ? 0f : a < 2f * Detent ? 2f * (a - Detent) : Math.Min(a, MaxTurn);
            return turn < 0f ? -a : a;
        }

        /// <summary>The direction from the left hand to the right one, as the yaw of a panel along it.</summary>
        static bool Apart(Vector3 left, Vector3 right, out float yaw)
        {
            float x = right.X - left.X, z = right.Z - left.Z;
            yaw = Degrees(Math.Atan2(-z, x));
            return x * x + z * z >= MinApart * MinApart;
        }

        static float Facing(Vector3 head, Vector3 held, float otherwise)
        {
            float x = held.X - head.X, z = held.Z - head.Z;
            return x * x + z * z > 1e-4f ? Degrees(Math.Atan2(x, z)) : otherwise; // right under the head: any way faces it
        }

        /// <summary>
        /// From the panel's own space (x right, y out of its face, z toward its top edge) to the room's.
        /// </summary>
        public static Vector3 FromPanel(Vector3 p, float yaw, float lean)
        {
            Sincos(lean, out float s, out float c);
            float y = p.Z * c + p.Y * s, z = p.Z * s - p.Y * c;
            Sincos(yaw, out s, out c);
            return new Vector3(p.X * c + z * s, y, z * c - p.X * s);
        }

        static Vector3 ToPanel(Vector3 p, float yaw, float lean)
        {
            Sincos(yaw, out float s, out float c);
            float x = p.X * c - p.Z * s, z = p.X * s + p.Z * c;
            Sincos(lean, out s, out c);
            return new Vector3(x, p.Y * s - z * c, p.Y * c + z * s);
        }

        static void Sincos(float degrees, out float s, out float c)
        {
            double a = degrees * Math.PI / 180.0;
            s = (float)Math.Sin(a);
            c = (float)Math.Cos(a);
        }

        static float Degrees(double radians) => (float)(radians * 180.0 / Math.PI);
        static float Wrap(float degrees) => degrees - 360f * (float)Math.Round(degrees / 360f);
        static float Clamp01(float v) => Math.Max(0f, Math.Min(1f, v));
        static float Smooth(float t)
        {
            t = Clamp01(t);
            return t * t * (3f - 2f * t);
        }
    }
}
