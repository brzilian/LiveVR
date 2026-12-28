// The step sequencer's logic. See steps-check.csproj for what it is and how to run it.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using LiveVR.Music;

static class Program
{
    static bool _ok = true;

    static void Same(string what, object expected, object got)
    {
        string e = Convert.ToString(expected, CultureInfo.InvariantCulture), g = Convert.ToString(got, CultureInfo.InvariantCulture);
        _ok &= e == g;
        Console.WriteLine($"{(e == g ? "ok  " : "FAIL")} {what}: {g}{(e == g ? "" : $"   expected {e}")}");
    }

    static StepNote N(float start, float length = 0.25f, int pitch = 36, int velocity = 100, int chance = 100) =>
        new StepNote { Pitch = pitch, Start = start, Length = length, Velocity = velocity, Chance = chance };

    static readonly List<string> Sent = new List<string>();

    static StepClip Clip(float length, params StepNote[] notes) => Clip(length, 4f, 1f, notes);
    static StepClip Clip(float length, float bar, float beat, params StepNote[] notes)
    {
        var c = new StepClip();
        Sent.Clear();
        c.Send = (change, n, v) => Sent.Add(FormattableString.Invariant($"{change} {n.Pitch} {n.Start} {v}"));
        c.SendLength = v => Sent.Add(FormattableString.Invariant($"Clip {v}"));
        c.SendDouble = v => Sent.Add(FormattableString.Invariant($"Double {v}"));
        Info(c, 1, length, bar, beat);
        Live(c, notes);
        return c;
    }

    static void Info(StepClip c, int id, float length, float bar = 4f, float beat = 1f) => c.SetInfo(id, 0, "Drums", 1, "Beat", length, bar, beat, 0, 0);
    static void Live(StepClip c, params StepNote[] notes)
    {
        for (int b = 0; b < Math.Ceiling(c.Length / 4f); b++)
            c.SetNotes(c.Id, b, 0, 1, notes.Where(n => (int)(n.Start / 4f) == b).ToArray());
    }

    static StepGrid Grid(StepClip c, int pitch = 36) => new StepGrid(c) { Pitch = pitch };
    static string Steps(StepGrid g) => string.Join(" ", Enumerable.Range(0, 32).Where(i => g.TryNote(i, out _)));
    static string Show(StepClip c) => string.Join(" ", c.Notes.Select(n => FormattableString.Invariant($"{n.Pitch}@{n.Start}+{n.Length}")));

    static void Steps()
    {
        var g = Grid(Clip(8f, N(0f), N(1f), N(1.1f, pitch: 38), N(2.13f), N(3.12f), N(7.99f)));
        Same("a note is on its nearest step, and the last step has those near the end", "0 4 9 12 31", Steps(g));
        Same("other sounds", "4", string.Join(" ", Enumerable.Range(0, 32).Where(g.HasOther)));
        g.SetStep(1f);
        Same("1/4 steps", "0 1 2 3 7", Steps(g));
        Same("past the end", "8", Enumerable.Range(0, 32).First(g.IsPastEnd));
        g.SetStep(0.125f);
        Same("1/32 steps, first page", "0 8 17 25", Steps(g));
        g.Turn(1);
        Same("1/32 steps, second page", "31", Steps(g));
        g.Turn(1);
        Same("no third page", "1", g.Page);
        g.SetStep(0.25f);
        Same("coarser steps show the same place", "0", g.Page);

        g = Grid(Clip(16f, N(7.9f), N(8f, 1.1f), N(15f)));
        g.Turn(1);
        Same("a note just before the page is on its first step, but the one right on it wins", "8", g.TryNote(0, out var n) ? n.Start : -1f);
        Same("tail", "1 1 1 0.4 0", string.Join(" ", Enumerable.Range(1, 5).Select(i => Math.Round(g.Tail(i, out _), 2).ToString(CultureInfo.InvariantCulture))));
        Same("playhead", "4 -1 -1", $"{g.StepAt(9.01f)} {g.StepAt(1f)} {g.StepAt(17f)}");
        g.Show(3f);
        Same("the page of the playhead", "0", g.Page);
        g = Grid(Clip(1.5f, N(1.4f)));
        Same("a clip of a beat and a half", "5", Steps(g));
    }

    static void Words()
    {
        var g = Grid(Clip(8f));
        Same("rows", "1 1.3 2 2.3", string.Join(" ", Enumerable.Range(0, 4).Select(g.RowText)));
        Same("page", "Bars 1-2 of 2, 2 bars", g.PageText() + ", " + g.LengthText());
        g.SetStep(0.125f);
        g.Turn(1);
        Same("1/32", "Bar 2 of 2: 2 2.2 2.3 2.4", g.PageText() + ": " + string.Join(" ", Enumerable.Range(0, 4).Select(g.RowText)));
        g.SetStep(1f);
        Same("1/4", "Bars 1-2 of 2", g.PageText());
        g = Grid(Clip(9f, 3f, 1f));
        Same("3/4", "Page 1 of 2, 3 bars: 1 1.3 2.2 3", g.PageText() + ", " + g.LengthText() + ": " + string.Join(" ", Enumerable.Range(0, 4).Select(g.RowText)));
        g = Grid(Clip(6f));
        Same("a bar and a half", "1.5 bars, 1 or 2", g.LengthText() + ", " + g.Resized(-1) / 4f + " or " + g.Resized(1) / 4f);
        Same("readout", "Step 5: velocity 90", g.Readout(4, StepChange.Velocity, N(1f, velocity: 90)));
        Same("readout", "Step 5: 60% chance", g.Readout(4, StepChange.Chance, N(1f, chance: 60)));
        Same("readout", "Step 5: 1.5 steps long", g.Readout(4, StepChange.Length, N(1f, 0.375f)));
        Same("one bar can't shrink", 0, Grid(Clip(4f)).Resized(-1));
        Same("16 bars can't grow", 0, Grid(Clip(64f)).Resized(1));
        Same("a longer one shrinks to 16 at most", 0, Grid(Clip(128f)).Resized(-1));
        Same("9 bars can't double, 8 can", "False True", Grid(Clip(36f)).CanDouble + " " + Grid(Clip(32f)).CanDouble);
    }

    static void Changes()
    {
        var c = Clip(4f, N(0f, 2f), N(1.5f, pitch: 38));
        var g = Grid(c);
        c.Add(g.NewNote(4, 90), 0f);
        Same("an added note shows at once and cuts the one before", "36@0+1 36@1+0.25 38@1.5+0.25", Show(c));
        c.Update(0.2f);
        Same("sent once", "Add 36 1 0", string.Join(", ", Sent));
        c.Update(0.4f);
        Same("and again when Live says nothing", 2, Sent.Count);
        Live(c, N(0f, 1f), N(1f), N(1.5f, pitch: 38));
        c.Update(0.8f);
        c.Update(1.2f);
        Same("not once Live has it", 2, Sent.Count);
        Live(c, N(0f, 1f));
        Same("then Live's word counts", "36@0+1", Show(c));

        c = Clip(4f, N(1f));
        g = Grid(c);
        g.TryNote(4, out var n);
        c.Remove(n, 0f);
        Same("removed at once", "", Show(c));
        c.Add(g.NewNote(4, 90), 0.05f);
        c.Update(0.06f);
        Live(c); // Live has done the first, not yet the second
        Same("off and on again quickly doesn't flicker", "36@1+0.25", Show(c));
        c.Update(2f);
        Same("a change Live never makes is dropped", "", Show(c));

        c = Clip(4f, N(1f), N(2.125f));
        g = Grid(c);
        g.TryNote(4, out n);
        foreach (float steps in new[] { 1.4f, 2.6f, 40f }) c.Preview(StepChange.Length, n, g.LengthFor(n, steps));
        Same("a length stops at the next note of that sound", "36@1+1.125 36@2.125+0.25", Show(c));
        Same("a drag isn't sent before the finger lifts", 0, Sent.Count);
        c.Update(5f);
        Same("however long it takes", "36@1+1.125 36@2.125+0.25", Show(c));
        c.Commit(5f);
        Same("then once", "Length 36 1 1.125", string.Join(", ", Sent));
        c.Preview(StepChange.Velocity, n, 20);
        c.CancelPreview();
        Same("cancelled", 100, c.Notes[0].Velocity);
        Same("at least one step", 0.25f, g.LengthFor(n, 0f));

        Info(c, 2, 4f);
        Same("another clip starts clean", " False", Show(c) + " " + c.Complete);
        c.SetNotes(1, 0, 0, 1, new[] { N(0f) });
        Same("late notes of the old clip don't count", "", Show(c));
        c.SetNotes(2, 0, 1, 2, new[] { N(3f) });
        Same("half of the notes", "36@3+0.25 False", Show(c) + " " + c.Complete);
        c.SetNotes(2, 0, 0, 2, new[] { N(0f) });
        Same("all of them", "36@0+0.25 36@3+0.25 True", Show(c) + " " + c.Complete);
    }

    static void Lengths()
    {
        var c = Clip(4f, N(0f));
        var g = Grid(c);
        c.SetLength(g.Resized(1), 0f);
        c.SetLength(g.Resized(1), 0.05f);
        Same("two quick presses are two bars", "Clip 8, Clip 12", string.Join(", ", Sent));
        Info(c, 1, 8f);
        c.Update(0.1f);
        Same("still on its way", 12, c.Length);
        Info(c, 1, 12f);
        c.Update(0.2f);
        c.Update(3f);
        Same("there", "12, 2 sent", $"{c.Length}, {Sent.Count} sent");
        c.Double(4f);
        c.Double(4.01f);
        Same("doubling waits for Live", "Double 12, 24, 0", $"{Sent.Last()}, {c.Length}, {g.Resized(1)}");
        Same("and is sent once", 3, Sent.Count);
        c.Update(4.5f);
        Same("or again when it got lost", "Double 12", Sent[3]);
        c.Update(6f);
        Same("in the end Live's length counts", 12, c.Length);
    }

    static void Scale()
    {
        var minor = PadLayout.Scales.Single(s => s.Name == "Minor");
        var key = new MusicKey(9, minor.Name, minor.Steps);
        Same("16 notes of A Minor", "A2 B C D E F G A3 B C D E F G A4 B", string.Join(" ", Enumerable.Range(0, 16).Select(i =>
        {
            int note = StepScale.Note(i, key, 2);
            return PadLayout.Name(note, key) + (key.IsRoot(note) ? PadLayout.Octave(note).ToString() : "");
        })));
        foreach (int note in new[] { 0, 33, 56, 57, 60, 68, 127 })
        {
            int low = StepScale.Note(0, key, StepScale.OctaveOf(note, key));
            Same($"the octave for note {note}", "True", (note >= low || note < 9) && note < low + 12);
        }
    }

    static int Main()
    {
        Steps();
        Words();
        Changes();
        Lengths();
        Scale();
        return _ok ? 0 : 1;
    }
}
