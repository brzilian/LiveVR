using System;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Threading;
using LiveVR.Interaction;

// Made-up panels around a user who looks along +Z with +X to the right and +Y up, as in Unity.
static class Program
{
    static int _failed;

    static void Check(string what, bool ok)
    {
        Console.WriteLine((ok ? "ok    " : "FAIL  ") + what);
        if (!ok) _failed++;
    }

    static bool Close(Vector3 a, Vector3 b) => Vector3.Distance(a, b) < 1e-4f;
    static bool Close(float a, float b, float by) => Math.Abs(a - b) <= by;

    static readonly Quaternion Tilted = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -0.7f);

    /// <summary>A panel this far round the user, 44 cm away and a bit below the eyes.</summary>
    static PanelSpot Panel(string id, float degrees, bool shown = true, bool open = false)
    {
        double a = degrees * Math.PI / 180;
        return new PanelSpot { Id = id, At = new Vector3(0.44f * (float)Math.Sin(a), -0.26f, 0.44f * (float)Math.Cos(a)), Turn = Tilted, Width = 0.4f, Depth = 0.3f, Shown = shown, Open = open };
    }

    static PanelLayout Of(params PanelSpot[] spots)
    {
        var layout = new PanelLayout();
        layout.Spots.AddRange(spots);
        return layout;
    }

    static PanelLayout Session(float mixerAt = 60f) => Of(Panel("ClipLauncher", 0f), Panel("Mixer", mixerAt), Panel("Transport", 5f), Panel("Dock", 0f));
    static PanelLayout Mixer() => Of(Panel("ClipLauncher", -60f, shown: false), Panel("Mixer", 0f, open: true), Panel("Transport", 5f), Panel("Dock", 0f));

    static int Main()
    {
        Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE"); // decimal commas must not get into what is saved

        // The front
        var front = new Front(new Vector3(1f, 1.2f, 2f), 90f); // looks along +X
        var (at, turn) = front.ToRoom(new Vector3(0, 0, 0.5f), Quaternion.Identity);
        Check("ahead of someone who looks right lies to the right", Close(at, new Vector3(1.5f, 1.2f, 2f)));
        Check("and a panel there is turned with them", Close(Vector3.Transform(Vector3.UnitZ, turn), Vector3.UnitX));
        var (back, backTurn) = front.FromRoom(at, turn);
        Check("there and back is the same place", Close(back, new Vector3(0, 0, 0.5f)) && Close(Math.Abs(backTurn.W), 1f, 1e-5f));
        var read = Front.Parse(front.ToString());
        Check("a front is read as it was written", read != null && Close(read.Value.Eyes, front.Eyes) && read.Value.Yaw == front.Yaw);
        Check("nothing saved is no front", Front.Parse("") == null && Front.Parse(null) == null && Front.Parse("1,2,x,4") == null);
        var eyes = new Vector3(0, 1.2f, 0);
        var around = new[] { new Vector3(-0.4f, 1f, 0.2f), new Vector3(0.05f, 1f, 0.5f), new Vector3(0.4f, 1f, 0.2f) };
        Check("a guessed front goes by the middle panel, not by where the head looks", Close(Front.Guess(eyes, 70f, around).Yaw, 5.71f, 0.1f));
        Check("without panels it goes by the head", Front.Guess(eyes, 70f, new Vector3[0]).Yaw == 70f);

        // Layouts
        var a = Session();
        var b = PanelLayout.Parse(a.ToString());
        Check("a layout is read as it was written", b != null && b.SameAs(a) && b.ToString() == a.ToString() && b.Spots.Count == 4);
        Check("broken text is no layout", PanelLayout.Parse("") == null && PanelLayout.Parse("Mixer,1,2") == null && PanelLayout.Parse(a + ";") == null);
        Check("a panel moved by 2 cm is a change", !a.SameAs(Session(mixerAt: 62.6f)));
        Check("a hair is not", a.SameAs(Session(mixerAt: 60.2f)));
        var turned = Session();
        var spot = turned.Spots[1];
        spot.Turn = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.1f) * spot.Turn);
        turned.Spots[1] = spot;
        Check("nor is it the same after a turn of 6 degrees", !a.SameAs(turned));
        Check("hiding a panel is a change", !a.SameAs(Of(Panel("ClipLauncher", 0f), Panel("Mixer", 60f, shown: false))));
        Check("pinning the mixer is a change", !a.SameAs(Of(Panel("Mixer", 60f, open: true))));
        Check("where a hidden panel would be is not", Of(Panel("Mixer", 0f, shown: false)).SameAs(Of(Panel("Mixer", 90f, shown: false, open: true))));
        Check("a panel only one of them knows doesn't count", a.SameAs(Of(Panel("ClipLauncher", 0f), Panel("Sequencer", 0f))));
        PanelSpot small = Panel("Pads", 20f), large = small;
        large.Width = 0.46f;
        large.At = small.AtFor(0.46f);
        Check("larger pads grow to the right and are no change", Of(small).SameAs(Of(large)) && Close(large.At - small.At, new Vector3(0.03f, 0, 0)));

        // Names and maps
        Check("the panel in front gives the name", a.Name == "Session" && Mixer().Name == "Mixer");
        Check("not the transport bar, unless it is alone", Of(Panel("Transport", 0f), Panel("Pads", 80f)).Name == "Pads" && Of(Panel("Transport", 0f)).Name == "Transport");
        Check("nor a hidden panel", Of(Panel("Pads", 0f, shown: false), Panel("Macros", 40f)).Name == "Macros");
        var map = a.Map(50f, 20f);
        Check("the map shows every panel but the dock, the one in front last", map.Count == 3 && map[2].InFront && map.Count(m => m.InFront) == 1);
        Check("it fits", map.All(m => Math.Abs(m.X) + m.Width / 2 <= 25.01f && Math.Abs(m.Y) + m.Height / 2 <= 10.01f));
        Check("right is right", map[0].X > map[2].X);
        Check("one panel doesn't fill it", Of(Panel("Pads", 0f)).Map(50f, 20f)[0].Width < 30f);
        Check("no panels, no map", Of(Panel("Dock", 0f)).Map(50f, 20f).Count == 0);

        // The buttons
        var book = new LayoutBook();
        Check("at first there is nothing", book.Current == -1 && book.Label(0, a) == "1 Save here" && book.StateOf(0, a) == LayoutBook.State.Empty);
        Check("an empty button saves at once", book.Press(0, a, out bool lost) == LayoutBook.Did.Saved && !lost && book.StateOf(0, a) == LayoutBook.State.Current);
        Check("and has the name", book.Label(0, a) == "1 Session");
        book.Press(1, Mixer(), out _);
        Check("a second one", book.Current == 1 && book.StateOf(0, Mixer()) == LayoutBook.State.Saved);
        Check("another layout loads, and nothing is lost", book.Press(0, Mixer(), out lost) == LayoutBook.Did.Load && !lost && book.Current == 0);
        Check("pressing it again does nothing", book.Press(0, a, out lost) == LayoutBook.Did.Nothing && !lost);
        var moved = Session(mixerAt: 80f);
        Check("a moved panel makes it Changed", book.StateOf(0, moved) == LayoutBook.State.Changed && book.Label(0, moved) == "1 Changed");
        Check("but the saved one stays", book[0].SameAs(a));
        Check("pressing it goes back, with Undo", book.Press(0, moved, out lost) == LayoutBook.Did.Load && lost && book[0].SameAs(a));
        book.Undo();
        Check("after the Undo it is Changed again", book.StateOf(0, moved) == LayoutBook.State.Changed);
        Check("leaving a changed one offers Undo, too", book.Press(1, moved, out lost) == LayoutBook.Did.Load && lost && book.Current == 1);
        book.Undo();
        Check("which goes back to the one it was", book.Current == 0);

        book.Saving = true;
        Check("Save asks where", book.Label(0, moved) == "1 Replace" && book.Label(1, moved) == "2 Replace" && book.Label(2, moved) == "3 Save here");
        Check("saving over a layout offers Undo", book.Press(1, moved, out lost) == LayoutBook.Did.Saved && lost && !book.Saving && book[1].SameAs(moved) && book.Current == 1);
        book.Undo();
        Check("which brings the old one back", book[1].SameAs(Mixer()) && book.Current == 0);
        book.Saving = true;
        Check("into an empty one there is nothing to undo", book.Press(2, moved, out lost) == LayoutBook.Did.Saved && !lost && book.Current == 2);

        var standard = Session(mixerAt: 45f);
        book.Recentered(standard);
        Check("after a recenter none is lit", book.Current == -1 && Enumerable.Range(0, 3).All(i => book.StateOf(i, standard) == LayoutBook.State.Saved));
        Check("leaving the standard layout loses nothing", book.Press(0, standard, out lost) == LayoutBook.Did.Load && !lost);
        book.Recentered(standard);
        book.Undo();
        Check("undoing a recenter lights the layout again", book.Current == 0);

        var next = new LayoutBook();
        for (int i = 0; i < 3; i++) next.Load(i, PanelLayout.Parse(i == 1 ? "" : book[i].ToString()));
        next.LoadCurrent(0);
        Check("the next start knows them", next.StateOf(0, a) == LayoutBook.State.Current && next[1] == null);
        next.LoadCurrent(1);
        Check("but not one that isn't there", next.Current == -1);

        Console.WriteLine(_failed == 0 ? "All saved layout checks passed." : $"{_failed} failed.");
        return _failed == 0 ? 0 : 1;
    }
}
