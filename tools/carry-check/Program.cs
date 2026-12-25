using System;
using System.Numerics;
using LiveVR.Interaction;

// Made-up hands carrying the clip launcher, at 90 frames a second. Its bar is 212 mm from its
// middle, 12 mm below its surface; it opens 44 cm in front of the eyes and 26 cm below them.
static class Program
{
    const float Dt = 1f / 90f;
    static readonly Vector3 Head = new Vector3(0.3f, 1.2f, -0.2f);
    static readonly Vector3 Bar = new Vector3(0f, -0.012f, -0.212f);
    static int _failed;

    sealed class Sim
    {
        public readonly PanelCarry Carry = new PanelCarry();
        public Vector3 Eyes = Head, Left, Right, Position;
        public float Yaw, Lean, WorstStep, WorstSlip;
        bool _l, _r;
        Vector3 _gripL, _gripR;

        public Sim(float height = -0.26f, float lean = 50f, float yaw = 0f)
        {
            Yaw = yaw;
            Lean = lean;
            Position = Head + new Vector3((float)Math.Sin(yaw * Math.PI / 180) * 0.44f, height, (float)Math.Cos(yaw * Math.PI / 180) * 0.44f);
        }

        public float Height => Position.Y - Eyes.Y;
        public Vector3 OnBar(float x) => Position + PanelCarry.FromPanel(Bar + new Vector3(x, 0, 0), Yaw, Lean);

        /// <summary>The hands that hold the bar from now on, where on it they are.</summary>
        public Sim Hold(float? left, float? right)
        {
            // A hand that already holds it stays where it is.
            if (left != null && !_l) Left = OnBar(left.Value);
            if (right != null && !_r) Right = OnBar(right.Value);
            _l = left != null;
            _r = right != null;
            if (_l && _r) Carry.Hold(Position, Yaw, Lean, Eyes, Left, Right);
            else Carry.Hold(Position, Yaw, Lean, Eyes, _l ? Left : Right);
            _gripL = Position - Left;
            _gripR = Position - Right;
            return this;
        }

        /// <summary>Moves the hands in a straight line for some seconds.</summary>
        public Sim Go(float seconds, Vector3 left, Vector3 right)
        {
            Vector3 l0 = Left, r0 = Right;
            int n = Math.Max(1, (int)Math.Round(seconds / Dt));
            for (int i = 1; i <= n; i++)
            {
                Left = l0 + left * i / n;
                Right = r0 + right * i / n;
                Step();
            }
            return this;
        }

        public Sim Go(float seconds, float x, float y, float z) => Go(seconds, new Vector3(x, y, z), new Vector3(x, y, z));

        /// <summary>Turns both hands about the point midway between them. Positive is clockwise from above.</summary>
        public Sim Turn(float seconds, float degrees)
        {
            Vector3 mid = (Left + Right) / 2f, l0 = Left - mid, r0 = Right - mid;
            int n = (int)Math.Round(seconds / Dt);
            for (int i = 1; i <= n; i++)
            {
                Left = mid + PanelCarry.FromPanel(new Vector3(l0.X, -l0.Z, l0.Y), degrees * i / n, 0f);
                Right = mid + PanelCarry.FromPanel(new Vector3(r0.X, -r0.Z, r0.Y), degrees * i / n, 0f);
                Step();
            }
            return this;
        }

        public void Step()
        {
            float yaw = Yaw, lean = Lean;
            var held = _l && _r ? (Left + Right) / 2f : _l ? Left : Right;
            var grip = _l && _r ? (_gripL + _gripR) / 2f : _l ? _gripL : _gripR;
            if (_l && _r) Carry.Move(Eyes, Left, Right, Dt);
            else Carry.Move(Eyes, held, Dt);
            WorstStep = Math.Max(WorstStep, Math.Max(Math.Abs(Wrap(Carry.Yaw - yaw)), Math.Abs(Carry.Lean - lean)));
            // As long in the panel's space as when it was taken hold of: the hand is still on the bar.
            WorstSlip = Math.Max(WorstSlip, Math.Abs((Carry.Position - held).Length() - grip.Length()));
            Position = Carry.Position;
            Yaw = Carry.Yaw;
            Lean = Carry.Lean;
        }

        /// <summary>How far the panel points away from the user, as seen from its bar.</summary>
        public float FromFacing(float x = 0f)
        {
            var p = OnBar(x) - Eyes;
            return Wrap(Yaw - (float)(Math.Atan2(p.X, p.Z) * 180 / Math.PI));
        }

        /// <summary>Lifts or lowers the bar until the panel's middle is at this height from the eyes.</summary>
        public Sim To(float height)
        {
            for (int i = 0; i < 2000 && Math.Abs(Height - height) > 0.0005f; i++)
            {
                float y = Math.Max(-0.004f, Math.Min(0.004f, (height - Height) * 0.3f));
                Go(Dt, 0, y, 0);
            }
            return this;
        }
    }

    static float Wrap(float d) => d - 360f * (float)Math.Round(d / 360f);
    static bool Near(float a, float b, float by = 0.5f) => Math.Abs(a - b) <= by;

    static void Check(string what, bool ok, string saw = "")
    {
        Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}{(saw == "" ? "" : $" ({saw})")}");
        if (!ok) _failed++;
    }

    static int Main()
    {
        // -- Tilt ------------------------------------------------------------------
        var s = new Sim().Hold(null, 0f).Go(0.5f, 0, 0, 0);
        Check("taking hold where panels open moves nothing", Near(s.Lean, 50f, 0.05f) && Near(s.Height, -0.26f, 0.0005f) && s.WorstStep < 0.05f,
            $"{s.Lean:0.0} back");
        s.To(-0.40f);
        Check("lower than that it leans back no further", Near(s.Lean, 50f), $"{s.Lean:0.0}");
        s.To(-0.13f);
        Check("halfway up to the eyes it leans back half as much", Near(s.Lean, 25f), $"{s.Lean:0.0}");
        s.To(0f);
        Check("at eye level it is upright", Near(s.Lean, 0f), $"{s.Lean:0.0}");
        s.To(0.26f);
        Check("26 cm above the eyes it leans forward 30 degrees", Near(s.Lean, -30f), $"{s.Lean:0.0}");
        s.To(0.40f);
        Check("higher than that it leans forward no further", Near(s.Lean, -30f), $"{s.Lean:0.0}");
        s.To(-0.26f);
        Check("back down it has its first tilt again", Near(s.Lean, 50f), $"{s.Lean:0.0}");
        Check("the bar never leaves the hand on the way", s.WorstSlip < 0.0005f, $"{s.WorstSlip * 1000:0.00} mm");

        s = new Sim().Hold(null, 0f).Go(1.5f, 0, 0.55f, 0);
        Check("lifted fast, the tilt follows without a step", s.WorstStep < 3f, $"at most {s.WorstStep:0.0} degrees a frame");

        s = new Sim(0.10f, 50f).Hold(null, 0f).Go(0.5f, 0, 0, 0);
        Check("a panel with an old tilt keeps it when taken hold of", Near(s.Lean, 50f, 0.05f), $"{s.Lean:0.0}");
        s.Go(0.5f, 0.07f, 0, 0);
        Check("and has the tilt for its height after 7 cm", Near(s.Lean, s.Carry.LeanAt(s.Height)) && s.WorstStep < 5f,
            $"{s.Lean:0.0} at {s.Height * 100:0} cm, {s.WorstStep:0.0} a frame");

        s = new Sim(0f, 0f).Hold(null, 0f).Go(0.1f, 0.07f, 0, 0);
        float before = s.Lean;
        s.Eyes.Y -= 0.02f; // looks down for a moment
        s.Go(0.15f, 0, 0, 0);
        s.Eyes.Y += 0.02f;
        s.Go(0.15f, 0, 0, 0);
        Check("a nod while holding it hardly tilts it", Math.Abs(s.Lean - before) < 1.5f, $"{s.Lean - before:0.0}");
        s.Eyes.Y -= 0.4f;
        s.Go(4f, 0, 0, 0);
        Check("sitting down while holding it does", s.Lean < -25f, $"{s.Lean:0.0}");

        // -- One hand carries it round the user --------------------------------------
        s = new Sim().Hold(null, 0f).Go(1f, 0.3f, 0, -0.1f);
        Check("carried to the side it still faces the user", Near(s.FromFacing(), 0f), $"{s.Yaw:0} degrees round");
        s = new Sim().Hold(0.05f, null).Go(1f, -0.3f, 0, -0.1f);
        Check("held off the middle too", Near(s.FromFacing(0.05f), new Sim().FromFacing(0.05f)));

        // -- Two hands ---------------------------------------------------------------
        s = new Sim().Hold(null, 0.02f).Go(0.2f, 0, 0, 0);
        s.WorstStep = 0f;
        s.Hold(-0.135f, 0.02f).Go(0.2f, 0, 0, 0);
        Check("the second hand taking hold moves nothing", s.WorstStep < 0.05f && Near(s.Yaw, 0f, 0.05f), $"{s.WorstStep:0.00}");
        s.Turn(1f, 35f);
        Check("two hands turn it as far as they turn", Near(s.Yaw, 35f), $"{s.Yaw:0.0}");
        Check("turning does not change its tilt or height", Near(s.Lean, 50f) && Near(s.Height, -0.26f, 0.002f), $"{s.Lean:0.0}");
        s.WorstStep = 0f;
        s.Hold(null, 0.02f).Go(0.5f, 0, 0, 0);
        Check("letting one hand go moves nothing", s.WorstStep < 0.05f && Near(s.Yaw, 35f), $"{s.Yaw:0.0}");
        float turned = s.FromFacing(0.02f);
        s.Go(1f, 0.25f, 0, -0.05f);
        Check("the hand that is left carries it with the turn it has", Near(s.FromFacing(0.02f), turned), $"{turned:0.0}, then {s.FromFacing(0.02f):0.0}");
        s.To(0.26f);
        Check("and height still sets the tilt", Near(s.Lean, -30f), $"{s.Lean:0.0}");

        s = new Sim().Hold(-0.135f, 0.135f).Turn(1f, 80f);
        Check("they turn it 60 degrees at most", Near(s.Yaw, 60f), $"{s.Yaw:0.0}");
        s = new Sim().Hold(-0.135f, 0.135f).Turn(1f, -80f);
        Check("the other way too", Near(s.Yaw, -60f), $"{s.Yaw:0.0}");
        s = new Sim().Hold(-0.135f, 0.135f).Turn(1f, 40f).Turn(1f, -37f);
        Check("turned back to nearly straight, it faces the user", Near(s.Yaw, 0f, 0.05f), $"{s.Yaw:0.00}");
        Check("without a step on the way", s.WorstStep < 2f, $"at most {s.WorstStep:0.0} degrees a frame");

        s = new Sim { Yaw = 3f };
        s.Hold(-0.135f, 0.135f).Go(0.5f, 0, 0, 0);
        Check("taking hold of one that is a little off does not straighten it", Near(s.Yaw, 3f, 0.05f), $"{s.Yaw:0.0}");

        s = new Sim().Hold(-0.135f, 0.135f).Go(1f, 0, 0.45f, 0.2f);
        Check("two hands can lift it straight", Near(s.Yaw, 0f) && Near(s.Lean, s.Carry.LeanAt(s.Height)), $"{s.Lean:0.0} at {s.Height * 100:0} cm");

        s = new Sim().Hold(-0.135f, 0.135f).Turn(0.5f, 20f);
        var inward = (s.Right - s.Left) * 0.42f; // to 4 cm apart
        s.Go(0.3f, inward, -inward);
        before = s.Yaw;
        s.Go(0.1f, new Vector3(0, 0, 0.008f), new Vector3(0, 0, -0.008f));
        Check("hands that nearly touch don't swing it", Near(s.Yaw, before, 0.05f), $"{s.Yaw - before:0.0}");
        s.WorstStep = 0f;
        s.Go(0.3f, -inward, inward);
        Check("nor do they when they part again", s.WorstStep < 5f, $"at most {s.WorstStep:0.0} degrees a frame");

        // Facing backward in the room: angles there wrap from 180 to -180.
        s = new Sim(-0.26f, 50f, 179f).Hold(-0.135f, 0.135f).Turn(0.5f, 30f).Turn(0.5f, -60f);
        Check("it works all the way round the user", Near(Wrap(s.Yaw - 179f), -30f) && s.WorstStep < 3f, $"{Wrap(s.Yaw - 179f):0.0}");

        s = new Sim(0.26f, -30f).Hold(-0.135f, 0.135f).Turn(1f, 25f).To(-0.26f);
        Check("turned and brought down, it keeps the turn and leans back", Near(s.Lean, 50f) && Near(s.Yaw, 25f, 1f), $"{s.Yaw:0.0}, {s.Lean:0.0}");

        Console.WriteLine(_failed == 0 ? "All carry checks passed." : $"{_failed} carry checks failed.");
        return _failed == 0 ? 0 : 1;
    }
}
