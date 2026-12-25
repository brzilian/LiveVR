// What each pad plays. See pads-check.csproj for what it is and how to run it.
using System;
using System.Linq;
using LiveVR.Music;
using LiveVR.Net;

static class Program
{
    static bool _ok = true;

    static void Same(string what, string expected, string got)
    {
        bool same = expected == got;
        _ok &= same;
        Console.WriteLine($"{(same ? "ok  " : "FAIL")} {what}: {got}{(same ? "" : $"   expected {expected}")}");
    }

    static MusicKey Key(int root, string scale)
    {
        var s = PadLayout.Scales.Single(x => x.Name == scale);
        return new MusicKey(root, s.Name, s.Steps);
    }

    static string Full(int note, MusicKey key) => PadLayout.Name(note, key) + PadLayout.Octave(note);
    static string Row(MusicKey key, int row, int interval, bool chromatic = false, int octave = 3) =>
        string.Join(" ", Enumerable.Range(row * 8, 8).Select(i => Full(PadLayout.Note(i, key, octave, chromatic, interval), key)));

    static int Main()
    {
        var cMinor = Key(0, "Minor");
        Same("first row, any interval", "C3 D3 Eb3 F3 G3 Ab3 Bb3 C4", Row(cMinor, 0, 5));
        // The first note of the second row is the interval's next scale note: at 4, the 5th note.
        string[] second = { "F3", "G3", "Ab3", "Bb3", "C4", "D4" };
        for (int n = PadLayout.MinInterval; n <= PadLayout.MaxInterval; n++)
            Same($"second row at interval {n}", second[n - 3], Full(PadLayout.Note(8, cMinor, 3, false, n), cMinor));
        Same("top row at interval 8", "F6 G6 Ab6 Bb6 C7 D7 Eb7 F7", Row(cMinor, 3, 8));
        Same("top row at interval 4", "Ab4 Bb4 C5 D5 Eb5 F5 G5 Ab5", Row(cMinor, 3, 4));
        Same("no note twice at interval 8", "32", Enumerable.Range(0, 32).Select(i => PadLayout.Note(i, cMinor, 3, false, 8)).Distinct().Count().ToString());
        Same("chromatic ignores the interval", "F3 F#3 G3 Ab3 A3 Bb3 B3 C4", Row(cMinor, 1, 8, chromatic: true));
        Same("five notes, interval 5", "C4 Eb4 F4 G4 Bb4 C5 Eb5 F5", Row(Key(0, "Minor Pentatonic"), 1, 5));
        Same("another root", "A2 B2 C3 D3 E3 F3 G3 A3", Row(Key(9, "Minor"), 0, 8, octave: 2));

        string Pitches(MusicKey key, bool chromatic, int octave = 3) =>
            string.Join(" ", Enumerable.Range(0, 16).Select(i => PadLayout.Pitch(i, key, octave, chromatic)));
        Same("16 pitches in key", "0 2 3 5 7 8 10 12 12 14 15 17 19 20 22 24", Pitches(cMinor, false));
        Same("16 pitches chromatic", "0 1 2 3 4 5 6 7 8 9 10 11 12 13 14 15", Pitches(cMinor, true));
        Same("16 pitches an octave down", "-12 -10 -9 -7 -5 -4 -2 0 0 2 3 5 7 8 10 12", Pitches(cMinor, false, 2));

        Same("F major has a Bb", "F3 G3 A3 Bb3 C4 D4 E4 F4", Row(Key(5, "Major"), 0, 8));
        Same("F# major has an E#", "F#3 G#3 A#3 B3 C#4 D#4 E#4 F#4", Row(Key(6, "Major"), 0, 8));
        Same("scales are in order from the root", "True", PadLayout.Scales.All(s =>
            s.Steps[0] == 0 && s.Steps.Zip(s.Steps.Skip(1), (a, b) => a < b).All(x => x) && s.Steps.Last() < 12).ToString());

        var channels = new MpeChannels();
        int first = channels.Take(), next = channels.Take();
        channels.Release(first);
        var rest = Enumerable.Range(0, 14).Select(_ => channels.Take()).ToArray();
        Same("channels start at 2", "1 2", $"{first} {next}");
        Same("a channel just freed is used last", "1", rest.Last().ToString());
        Same("no channel left", "-1", channels.Take().ToString());
        return _ok ? 0 : 1;
    }
}
