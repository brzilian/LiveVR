using System;
using System.Collections.Generic;
using System.Linq;
using LiveVR.Interaction;
using LiveVR.Net;

static class Program
{
    static int _failed;
    static readonly List<string> Sent = new List<string>();

    static void Same(string what, object expected, object got)
    {
        bool same = expected.ToString() == got.ToString();
        if (!same) _failed++;
        Console.WriteLine($"{(same ? "ok  " : "FAIL")} {what}: {got}{(same ? "" : $"   expected {expected}")}");
    }

    static void Get(DeviceModel m, float now, string what, params object[] args) => m.Handle(what, args.ToList(), now);

    static string Took()
    {
        string s = string.Join(" | ", Sent);
        Sent.Clear();
        return s;
    }

    /// <summary>Device 5 with two sets: a dial, a switch, a list of 20, and a dial that a macro holds.</summary>
    static DeviceModel Filter()
    {
        var m = new DeviceModel { Send = (address, args) => Sent.Add(address.Substring("/livevr/device/".Length) + " " + string.Join(" ", args)) };
        Get(m, 1f, "place", 3, 0, "Bass", 2, 4, 0xFF, 2, 1, "");
        Get(m, 1f, "chip", 3, 0, "Wobble", 1, 1);
        Get(m, 1f, "chip", 2, 1, "Old", 1, 1); // of an earlier row
        Get(m, 1f, "shown", 5, "Filter", 0, 1, 1, 1, 0, 2);
        Get(m, 1f, "sets", 5, 0, "Main", "More");
        Get(m, 1f, "control", 5, 0, 0, 1, 1, 0.5f, "1 kHz", "Freq", 4, 0);
        Get(m, 1f, "control", 5, 0, 1, 4, 2, 1f, "24 dB", "Slope", 0, 2);
        Get(m, 1f, "control", 5, 0, 2, 6, 3, 15f, "Pluck", "Wave", 0, 20);
        Get(m, 1f, "control", 5, 0, 3, 7, 1, 0f, "0", "Drive", 3, 0);
        Get(m, 1f, "control", 4, 0, 4, 8, 1, 0f, "0", "Old", 0, 0); // of an earlier device
        m.Update(1f);
        Sent.Clear();
        return m;
    }

    static string Taps(params (float down, float up, bool dragged)[] presses)
    {
        var taps = new QuickTaps();
        return string.Join(" ", presses.Select(p =>
        {
            taps.Press(p.down);
            return taps.Release(p.up, p.dragged) ? "default" : "-";
        }));
    }

    static int Main()
    {
        var m = Filter();
        Same("devices", "Wobble,", string.Join(",", m.Chips.Select(c => c.Name)));
        Same("controls", "Freq Slope Wave Drive ", string.Join(" ", Enumerable.Range(0, 5).Select(i => m.At(i).Name)));
        Same("states", "True True True", $"{m.At(0).Automated} {m.At(3).Locked} {m.At(3).NoEffect}");

        m.Flip(1);
        Same("a flip is sent", "value 5 4 0", Took());
        Same("and shows at once", 0f, m.At(1).Value);
        Get(m, 1.05f, "control", 5, 0, 1, 4, 2, 1f, "24 dB", "Slope", 0, 2);
        Same("whatever an older report says", 0f, m.At(1).Value);
        m.Update(1.2f);
        Same("it is sent twice", "value 5 4 0", Took());
        m.Update(1.6f);
        Same("then Live's word counts", "1 ", m.At(1).Value + " " + Took());
        m.Flip(1);
        m.Update(1.65f);
        m.Flip(1);
        Took();
        m.Update(1.8f);
        Same("two quick flips: only the last is sent again", "value 5 4 1", Took());
        m.Flip(0);
        m.Flip(3);
        Same("a dial doesn't flip", "", Took());

        m = Filter();
        m.SetOn(false);
        Same("off", "False on 5 0", m.On + " " + Took());

        m = Filter();
        m.OpenList(0);
        m.OpenList(3);
        Same("only a list opens", -1, m.ListSlot);
        m.OpenList(2);
        Same("on the page of the choice", "1 of 2", m.ListPage + " of " + m.ListPages);
        m.Update(1f);
        m.Update(1.1f);
        Same("asks for its names", "choices 5 6 14", Took());
        m.Update(1.4f);
        Same("and again without an answer", "choices 5 6 14", Took());
        Get(m, 1.4f, "choices", 5, 6, 14, "a", "b", "c", "d", "e", "f");
        m.Update(2f);
        Same("then no more", "b ", m.Choice(15) + " " + Took());
        m.Choose(19);
        Same("choosing", "19 2 value 5 6 19", m.At(2).Value + " " + m.ListSlot + " " + Took());
        m.NextPage();
        m.Update(2.05f);
        Same("the other page", "choices 5 6 0", Took());
        Get(m, 2.1f, "shown", 6, "Other", 0, 1, 1, 1, 0, 1);
        m.Update(3f);
        Same("another device closes it, and nothing more is sent", "-1 ", m.ListSlot + " " + Took());
        Same("its controls are gone", "", m.At(0).Name ?? "");

        m = Filter();
        m.ShowSet(1);
        m.Update(1f);
        Same("another set", "set 5 1", Took());
        Same("shows none of the old controls", ControlKind.None, m.At(0).Kind);
        m.Update(1.4f);
        Same("asked again", "set 5 1", Took());
        Get(m, 1.5f, "shown", 5, "Filter", 0, 1, 1, 1, 1, 2);
        Get(m, 1.5f, "control", 5, 1, 0, 9, 1, 0f, "0", "Gain", 0, 0);
        m.Update(2f);
        Same("until it is there", "Gain ", m.At(0).Name + " " + Took());
        m.ShowSet(2);
        m.ShowSet(-1);
        Same("not past the ends", 1, m.Set);

        Same("two quick taps", "- default", Taps((0f, 0.1f, false), (0.3f, 0.4f, false)));
        Same("three don't make two pairs", "- default -", Taps((0f, 0.1f, false), (0.3f, 0.4f, false), (0.6f, 0.7f, false)));
        Same("too slow", "- -", Taps((0f, 0.1f, false), (0.6f, 0.7f, false)));
        Same("a long press", "- -", Taps((0f, 0.1f, false), (0.3f, 0.9f, false)));
        Same("two short strokes", "- -", Taps((0f, 0.1f, true), (0.3f, 0.4f, true)));
        Same("a tap, then a stroke", "- -", Taps((0f, 0.1f, false), (0.3f, 0.4f, true)));

        Console.WriteLine(_failed == 0 ? "All good." : _failed + " failed.");
        return _failed == 0 ? 0 : 1;
    }
}
