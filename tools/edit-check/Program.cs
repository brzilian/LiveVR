using System;
using System.Collections.Generic;
using LiveVR.Interaction;

// Made-up presses at 90 frames a second.
static class Program
{
    const float Dt = 1f / 90f;
    static int _failed;
    static readonly EditTarget Clip = new EditTarget(1, 4, "Line"), Other = new EditTarget(2, 4, "Pad"), Scene = new EditTarget(-1, 4, "Drop");

    static void Same(string what, string expected, string got)
    {
        bool same = expected == got;
        if (!same) _failed++;
        Console.WriteLine($"{(same ? "ok  " : "FAIL")} {what}: {got}{(same ? "" : $"   expected {expected}")}");
    }

    /// <summary>Holds something with Delete lit. Returns how often it was deleted, whether letting go was early, and what is lit after.</summary>
    static string Hold(EditTarget target, float seconds)
    {
        var tool = new EditTool();
        float now = 5f, end = now + seconds;
        int deleted = 0;
        tool.Toggle(EditAction.Delete, now);
        bool atOnce = tool.Press(target, now);
        for (; now < end; now += Dt) if (tool.Step(now, true, out var t) && t.Equals(target)) deleted++;
        bool early = tool.Release();
        for (float t = now; t < now + 2f; t += Dt) if (tool.Step(t, true, out _)) deleted++;
        return $"{(atOnce ? "at once " : "")}{deleted} {(early ? "early" : "-")} {tool.Armed}";
    }

    static string Press(EditAction action)
    {
        var tool = new EditTool();
        tool.Toggle(action, 1f);
        return $"{tool.Press(Clip, 2f)} {tool.Armed} {tool.Press(Clip, 2.1f)}";
    }

    /// <summary>When the action goes out, with the hand near for some seconds and then away.</summary>
    static string Away(float near)
    {
        var tool = new EditTool();
        tool.Toggle(EditAction.Duplicate, 0f);
        for (float t = 0f; t < 60f; t += Dt)
        {
            tool.Step(t, t < near, out _);
            if (tool.Armed == EditAction.None) return Math.Round(t).ToString();
        }
        return "never";
    }

    /// <summary>A Live that hears the question only at some tries, and whose answer arrives 0.1 s later unless it is lost.</summary>
    static string Ask(int lostQuestions, int lostAnswers)
    {
        var requests = new EditRequests(100);
        var arriving = new List<(float at, int number)>();
        var done = new HashSet<int>();
        int asked = 0, copies = 0, told = 0;
        float now = 0f;
        string got = "";
        requests.Ask(now, number =>
        {
            if (asked++ < lostQuestions) return;
            if (done.Add(number)) copies++;
            if (lostAnswers-- <= 0) arriving.Add((now + 0.1f, number));
        }, (answer, value) => { told++; got = $"{answer} {value}"; });
        for (; now < 6f; now += Dt)
        {
            foreach (var a in arriving.FindAll(a => a.at <= now)) requests.Answer(a.number, 1, 7);
            arriving.RemoveAll(a => a.at <= now);
            requests.Step(now);
        }
        return $"{got}, told {told}x, copies {copies}";
    }

    static int Main()
    {
        Same("Duplicate acts at once and goes out", "True None False", Press(EditAction.Duplicate));
        Same("Quantize acts at once and goes out", "True None False", Press(EditAction.Quantize));
        Same("Nothing lit: a press is not taken", "False None False", Press(EditAction.None));

        Same("Delete, a brush", "0 early Delete", Hold(Clip, 0.05f));
        Same("Delete, clip held 0.4 s", "0 early Delete", Hold(Clip, 0.4f));
        Same("Delete, clip held 0.6 s", "1 - None", Hold(Clip, 0.6f));
        Same("Delete, clip held 3 s deletes once", "1 - None", Hold(Clip, 3f));
        Same("Delete, scene held 0.9 s", "0 early Delete", Hold(Scene, 0.9f));
        Same("Delete, scene held 1.1 s", "1 - None", Hold(Scene, 1.1f));

        var tool = new EditTool();
        tool.Toggle(EditAction.Delete, 0f);
        tool.Press(Clip, 0f);
        tool.Press(Other, 0.4f);
        Same("A second finger doesn't change what is deleted", "True Line", $"{tool.Step(0.51f, true, out var t)} {t.Name}");
        tool.Toggle(EditAction.Delete, 1f);
        tool.Press(Clip, 1f);
        tool.Toggle(EditAction.Duplicate, 1.2f);
        Same("Another action ends the hold", "False Duplicate", $"{tool.Step(2f, true, out _)} {tool.Armed}");
        tool.Toggle(EditAction.Duplicate, 3f);
        Same("The same button again puts it out", "None", tool.Armed.ToString());

        Same("Hand away from the start", "10", Away(0f));
        Same("Hand away after 25 s", "35", Away(25f));

        Same("Live hears and answers", "Done 7, told 1x, copies 1", Ask(0, 0));
        Same("The first question is lost", "Done 7, told 1x, copies 1", Ask(1, 0));
        Same("Two answers are lost", "Done 7, told 1x, copies 1", Ask(0, 2));
        Same("Live never answers", "Silence 0, told 1x, copies 0", Ask(99, 0));

        Console.WriteLine(_failed == 0 ? "\nAll as designed." : $"\n{_failed} failed.");
        return _failed == 0 ? 0 : 1;
    }
}
