using System;
using System.Numerics;
using LiveVR.Interaction;

// Made-up hands in front of a user who looks along +Z with +X to the right and +Y up, as in Unity.
// Times are at 90 frames a second.
static class Program
{
    const float Dt = 1f / 90f;
    static int _failed;

    static void Check(string what, bool ok)
    {
        Console.WriteLine((ok ? "ok    " : "FAIL  ") + what);
        if (!ok) _failed++;
    }

    static bool Close(float a, float b, float by) => Math.Abs(a - b) <= by;

    /// <summary>A hand with its fingers up. <paramref name="little"/>: which way its little finger lies on the user's view, -1 left, 1 right.</summary>
    static Palm Hand(bool left, float little, float curl)
    {
        var wrist = new Vector3(0, 0, 0.4f);
        var knuckles = new Vector3[3];
        var tips = new Vector3[3];
        for (int i = 0; i < 3; i++)
        {
            knuckles[i] = wrist + new Vector3((-0.03f + 0.02f * i) * little, 0.09f, 0);
            tips[i] = knuckles[i] + new Vector3(0, 0.085f * (1f - 2f * curl), 0); // 0 straight, 1 folded down
        }
        var littleKnuckle = wrist + new Vector3(0.03f * little, 0.08f, 0);
        if (!Palm.TryRead(left, wrist, littleKnuckle, knuckles, tips, out var palm)) throw new Exception("not read");
        return palm;
    }

    static readonly PalmOpen.Reading Facing = new PalmOpen.Reading
    {
        Tracked = true, FacingDegrees = 10f, ViewDegrees = 15f, Fingers = 0.8f, PanelDistance = 0.3f, FingerDistance = float.MaxValue,
    };

    sealed class Sim
    {
        public readonly PalmOpen Menu = new PalmOpen();
        public float Now = 10f;

        /// <summary>The same reading for some seconds. Returns how long it took to open or close, or -1.</summary>
        public float Go(float seconds, PalmOpen.Reading r)
        {
            bool was = Menu.IsOpen;
            float changed = -1f;
            int n = (int)Math.Round(seconds / Dt);
            for (int i = 1; i <= n; i++)
            {
                Now += Dt;
                if (Menu.Step(Now, r) != was && changed < 0f) changed = i * Dt;
            }
            return changed;
        }

        public static Sim Opened()
        {
            var s = new Sim();
            s.Go(0.5f, Facing);
            return s;
        }
    }

    delegate void Change(ref PalmOpen.Reading r);

    static PalmOpen.Reading But(Change change)
    {
        var r = Facing;
        change(ref r);
        return r;
    }

    static int Main()
    {
        // Seen from its palm side with the fingers up, a left hand has its little finger on the right.
        Check("left palm to the user: points at the user", Hand(true, 1f, 0f).Normal.Z < -0.99f);
        Check("back of the left hand: points away", Hand(true, -1f, 0f).Normal.Z > 0.99f);
        Check("right palm to the user: points at the user", Hand(false, -1f, 0f).Normal.Z < -0.99f);
        Check("back of the right hand: points away", Hand(false, 1f, 0f).Normal.Z > 0.99f);
        Check("straight fingers count as open", Hand(true, 1f, 0f).Fingers > 0.7f);
        Check("a fist does not", Hand(true, 1f, 1f).Fingers < 0f);
        var one = new Vector3(1, 1, 1);
        Check("joints all in one spot are no hand", !Palm.TryRead(true, one, one, new[] { one, one, one }, new[] { one, one, one }, out _));

        Check("opens after 0.3 s", Close(new Sim().Go(1f, Facing), PalmOpen.OpenAfter, 2 * Dt));
        Check("not on a passing palm", new Sim().Go(0.25f, Facing) < 0f);
        var twice = new Sim();
        twice.Go(0.2f, Facing);
        twice.Go(0.05f, But((ref PalmOpen.Reading r) => r.FacingDegrees = 90f));
        Check("two short looks don't add up", twice.Go(0.2f, Facing) < 0f);
        Check("not with the palm down", new Sim().Go(2f, But((ref PalmOpen.Reading r) => r.FacingDegrees = 80f)) < 0f);
        Check("not at the edge of the view", new Sim().Go(2f, But((ref PalmOpen.Reading r) => r.ViewDegrees = 40f)) < 0f);
        Check("not with a fist", new Sim().Go(2f, But((ref PalmOpen.Reading r) => r.Fingers = 0.1f)) < 0f);
        Check("not 4 cm from a panel", new Sim().Go(2f, But((ref PalmOpen.Reading r) => r.PanelDistance = 0.04f)) < 0f);
        Check("but at 6 cm", new Sim().Go(2f, But((ref PalmOpen.Reading r) => r.PanelDistance = 0.06f)) > 0f);
        Check("not while the hand holds a fader", new Sim().Go(2f, But((ref PalmOpen.Reading r) => r.Busy = true)) < 0f);
        Check("not without a hand", new Sim().Go(2f, But((ref PalmOpen.Reading r) => r.Tracked = false)) < 0f);

        var away = But((ref PalmOpen.Reading r) => r.FacingDegrees = 90f);
        Check("closes 0.4 s after the palm turns away", Close(Sim.Opened().Go(1f, away), PalmOpen.CloseAfter, 2 * Dt));
        Check("closes when the hand goes down", Sim.Opened().Go(1f, But((ref PalmOpen.Reading r) => r.ViewDegrees = 60f)) > 0f);
        Check("closes when the hand is gone", Sim.Opened().Go(1f, But((ref PalmOpen.Reading r) => r.Tracked = false)) > 0f);
        Check("stays for a palm a little off", Sim.Opened().Go(3f, But((ref PalmOpen.Reading r) => { r.FacingDegrees = 50f; r.ViewDegrees = 40f; r.Fingers = 0.2f; })) < 0f);
        Check("stays near a panel once open", Sim.Opened().Go(3f, But((ref PalmOpen.Reading r) => r.PanelDistance = 0.02f)) < 0f);
        Check("never closes under a finger", Sim.Opened().Go(5f, But((ref PalmOpen.Reading r) => { r.FacingDegrees = 90f; r.Touching = true; })) < 0f);
        Check("stays if a finger close by hides the hand", Sim.Opened().Go(3f, But((ref PalmOpen.Reading r) => { r.Tracked = false; r.FingerDistance = 0.05f; })) < 0f);

        var frozen = Sim.Opened();
        Check("moves with no finger near", !frozen.Menu.Frozen);
        frozen.Go(0.1f, But((ref PalmOpen.Reading r) => r.FingerDistance = 0.085f));
        Check("moves with a finger at 8.5 cm", !frozen.Menu.Frozen);
        frozen.Go(0.1f, But((ref PalmOpen.Reading r) => r.FingerDistance = 0.075f));
        Check("stands still at 7.5 cm", frozen.Menu.Frozen);
        frozen.Go(0.1f, But((ref PalmOpen.Reading r) => r.FingerDistance = 0.085f));
        Check("still does at 8.5 cm on the way out", frozen.Menu.Frozen);
        frozen.Go(0.1f, But((ref PalmOpen.Reading r) => r.FingerDistance = 0.12f));
        Check("moves again further out", !frozen.Menu.Frozen);

        var pressed = Sim.Opened();
        pressed.Menu.Close();
        Check("pressing Settings closes it", !pressed.Menu.IsOpen);
        Check("and it stays closed until the palm turns away", pressed.Go(3f, Facing) < 0f);
        pressed.Go(0.1f, away);
        Check("then opens again", pressed.Go(1f, Facing) > 0f);

        var again = Sim.Opened();
        again.Menu.Close();
        again.Go(2f, Facing);
        again.Menu.Rearm();
        Check("closing the settings lets a palm that stayed up open it", Close(again.Go(1f, Facing), PalmOpen.OpenAfter, 2 * Dt));

        PalmOpen.Reason Why(float seconds, PalmOpen.Reading r)
        {
            var s = new Sim();
            s.Go(seconds, r);
            return s.Menu.Blocked;
        }
        var near = But((ref PalmOpen.Reading r) => r.PanelDistance = 0.02f);
        Check("says when a panel is in the way", Why(1f, near) == PalmOpen.Reason.NearPanel);
        Check("but not at once", Why(0.5f, near) == PalmOpen.Reason.None);
        Check("says when the hand holds something", Why(1f, But((ref PalmOpen.Reading r) => r.Busy = true)) == PalmOpen.Reason.Busy);
        Check("says when the fingers are bent", Why(1f, But((ref PalmOpen.Reading r) => r.Fingers = 0.3f)) == PalmOpen.Reason.FingersBent);
        Check("says when the palm is a little off", Why(1f, But((ref PalmOpen.Reading r) => r.FacingDegrees = 55f)) == PalmOpen.Reason.TurnedAway);
        Check("says nothing to a palm that faces down", Why(3f, But((ref PalmOpen.Reading r) => { r.FacingDegrees = 90f; r.PanelDistance = 0.02f; })) == PalmOpen.Reason.None);
        Check("says nothing once it is open", Why(1f, Facing) == PalmOpen.Reason.None);
        Check("says nothing after Settings was pressed", pressed.Menu.Blocked == PalmOpen.Reason.None);

        // 142 x 126 mm, high and to the side of the hand.
        var place = PalmOpen.Place(true, 0f, 0.142f, 0.126f);
        Check("left hand: 72 mm to the right, starting just above the middle of the palm", Close(place.right - 0.071f, 0.072f, 1e-4f) && Close(place.up - 0.063f, 0.012f, 1e-4f));
        var mirrored = PalmOpen.Place(false, 0f, 0.142f, 0.126f);
        Check("right hand: the same to the left", Close(mirrored.right, -place.right, 1e-5f) && Close(mirrored.up, place.up, 1e-5f));
        Check("fingers that lean toward it push it out", Close(PalmOpen.Place(true, 0.07f, 0.142f, 0.126f).right - 0.071f, 0.09f, 1e-4f));
        Check("the same on the right hand", Close(PalmOpen.Place(false, -0.07f, 0.142f, 0.126f).right + 0.071f, -0.09f, 1e-4f));
        Check("but not beyond 11 cm", Close(PalmOpen.Place(true, 0.2f, 0.142f, 0.126f).right - 0.071f, 0.11f, 1e-4f));
        Check("fingers that lean away don't pull it in", Close(PalmOpen.Place(true, -0.07f, 0.142f, 0.126f).right, place.right, 1e-5f));
        Check("over a panel only the height counts", Close(PalmOpen.Distance(0.1f, 0f, 0.05f, -0.2f, 0.2f, -0.1f, 0.1f), 0.05f, 1e-5f));
        Check("past its corner both ways count", Close(PalmOpen.Distance(0.23f, 0.14f, 0f, -0.2f, 0.2f, -0.1f, 0.1f), 0.05f, 1e-5f));

        Console.WriteLine(_failed == 0 ? "All palm menu checks passed." : $"{_failed} failed.");
        return _failed == 0 ? 0 : 1;
    }
}
