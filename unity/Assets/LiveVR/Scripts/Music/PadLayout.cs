using System;
using System.Collections.Generic;

namespace LiveVR.Music
{
    /// <summary>A root note (0 = C) and a scale: how many semitones each step is above the root.</summary>
    public readonly struct MusicKey
    {
        public readonly int Root;
        public readonly string Name;
        public readonly int[] Steps;

        public MusicKey(int root, string name, int[] steps)
        {
            Root = root;
            Name = name;
            Steps = steps;
        }

        public bool Contains(int note) => Array.IndexOf(Steps, PadLayout.Mod(note - Root, 12)) >= 0;
        public bool IsRoot(int note) => PadLayout.Mod(note - Root, 12) == 0;
    }

    /// <summary>
    /// Which note each pad plays, and what it is called. Pads count from 0 at the bottom left,
    /// row by row upward, as on Push and Move. Notes are MIDI numbers with C3 = 60, as in Live.
    /// Pure logic with no Unity calls, so tools/pads-check can run it.
    /// </summary>
    public static class PadLayout
    {
        public const int MiddleC = 60, NoteColumns = 8;
        /// <summary>Choices for how many scale notes up each row starts from the row below, in key.</summary>
        public const int MinInterval = 3, MaxInterval = 8;
        /// <summary>In Chromatic each row starts a fourth above the row below, as on Push.</summary>
        public const int ChromaticRow = 5;
        /// <summary>An MPE pitch bend reaches this far from the drum's own pitch.</summary>
        public const int MaxBend = 48;

        /// <summary>
        /// The note on pad <paramref name="i"/> of the 8-wide note grid, with the root of
        /// <paramref name="octave"/> on pad 0. Can be above 127; such a pad has no note.
        /// </summary>
        public static int Note(int i, MusicKey key, int octave, bool chromatic, int interval)
        {
            int row = i / NoteColumns, column = i % NoteColumns, first = MiddleC + 12 * (octave - 3) + key.Root;
            return chromatic ? first + row * ChromaticRow + column : first + Degree(key, row * interval + column);
        }

        /// <summary>
        /// How many semitones pad <paramref name="i"/> of the 16 pitch pads moves the drum. In key
        /// it is Move's order: two rows are one octave, root to root, and the next two start again
        /// from the upper root. Chromatic is 16 semitones in a row.
        /// </summary>
        public static int Pitch(int i, MusicKey key, int octave, bool chromatic)
        {
            int first = 12 * (octave - 3) + key.Root;
            return chromatic ? first + i : first + 12 * (i / 8) + Degree(key, i % 8);
        }

        /// <summary>Semitones from the root to the n-th note up the scale, counting the root as 0.</summary>
        static int Degree(MusicKey key, int n) => 12 * (n / key.Steps.Length) + key.Steps[n % key.Steps.Length];

        static readonly string[] Names = { "C", "C#", "D", "Eb", "E", "F", "F#", "G", "Ab", "A", "Bb", "B" };
        const string Letters = "CDEFGAB";
        static readonly int[] LetterNotes = { 0, 2, 4, 5, 7, 9, 11 };

        public static string RootName(int root) => Names[Mod(root, 12)];

        /// <summary>
        /// The note's name without its octave. A seven-note scale uses each letter once, so
        /// F major has a Bb and not an A#. (Text uses # and b: the default font has no music signs.)
        /// </summary>
        public static string Name(int note, MusicKey key)
        {
            int pitch = Mod(note, 12), step = Array.IndexOf(key.Steps, Mod(pitch - key.Root, 12));
            if (key.Steps.Length == 7 && step >= 0)
            {
                int letter = (Letters.IndexOf(Names[key.Root][0]) + step) % 7;
                int off = Mod(pitch - LetterNotes[letter] + 6, 12) - 6;
                if (Math.Abs(off) < 2) return Letters[letter] + (off > 0 ? "#" : off < 0 ? "b" : "");
            }
            return Names[pitch];
        }

        /// <summary>The octave number Live shows: 60 is C3.</summary>
        public static int Octave(int note) => note / 12 - 2;

        public static int Mod(int a, int n) => (a % n + n) % n;

        /// <summary>Live 12's scales, the most used first.</summary>
        public static readonly IReadOnlyList<(string Name, int[] Steps)> Scales = new (string, int[])[]
        {
            ("Major", new[] { 0, 2, 4, 5, 7, 9, 11 }),
            ("Minor", new[] { 0, 2, 3, 5, 7, 8, 10 }),
            ("Dorian", new[] { 0, 2, 3, 5, 7, 9, 10 }),
            ("Mixolydian", new[] { 0, 2, 4, 5, 7, 9, 10 }),
            ("Minor Pentatonic", new[] { 0, 3, 5, 7, 10 }),
            ("Minor Blues", new[] { 0, 3, 5, 6, 7, 10 }),
            ("Phrygian", new[] { 0, 1, 3, 5, 7, 8, 10 }),
            ("Lydian", new[] { 0, 2, 4, 6, 7, 9, 11 }),
            ("Locrian", new[] { 0, 1, 3, 5, 6, 8, 10 }),
            ("Major Pentatonic", new[] { 0, 2, 4, 7, 9 }),
            ("Harmonic Minor", new[] { 0, 2, 3, 5, 7, 8, 11 }),
            ("Melodic Minor", new[] { 0, 2, 3, 5, 7, 9, 11 }),
            ("Harmonic Major", new[] { 0, 2, 4, 5, 7, 8, 11 }),
            ("Dorian #4", new[] { 0, 2, 3, 6, 7, 9, 10 }),
            ("Phrygian Dominant", new[] { 0, 1, 4, 5, 7, 8, 10 }),
            ("Lydian Augmented", new[] { 0, 2, 4, 6, 8, 9, 11 }),
            ("Lydian Dominant", new[] { 0, 2, 4, 6, 7, 9, 10 }),
            ("Super Locrian", new[] { 0, 1, 3, 4, 6, 8, 10 }),
            ("Whole Tone", new[] { 0, 2, 4, 6, 8, 10 }),
            ("Half-whole Dim.", new[] { 0, 1, 3, 4, 6, 7, 9, 10 }),
            ("Whole-half Dim.", new[] { 0, 2, 3, 5, 6, 8, 9, 11 }),
            ("8-Tone Spanish", new[] { 0, 1, 3, 4, 5, 6, 8, 10 }),
            ("Bhairav", new[] { 0, 1, 4, 5, 7, 8, 11 }),
            ("Hungarian Minor", new[] { 0, 2, 3, 6, 7, 8, 11 }),
            ("Hirajoshi", new[] { 0, 2, 3, 7, 8 }),
            ("In-Sen", new[] { 0, 1, 5, 7, 10 }),
            ("Iwato", new[] { 0, 1, 5, 6, 10 }),
            ("Kumoi", new[] { 0, 2, 3, 7, 9 }),
            ("Pelog Selisir", new[] { 0, 1, 3, 7, 8 }),
            ("Pelog Tembung", new[] { 0, 1, 5, 7, 8 }),
            ("Messiaen 3", new[] { 0, 2, 3, 4, 6, 7, 8, 10, 11 }),
            ("Messiaen 4", new[] { 0, 1, 2, 5, 6, 7, 8, 11 }),
            ("Messiaen 5", new[] { 0, 1, 5, 6, 7, 11 }),
            ("Messiaen 6", new[] { 0, 2, 4, 5, 6, 8, 10, 11 }),
            ("Messiaen 7", new[] { 0, 1, 2, 3, 5, 6, 7, 8, 9, 11 }),
        };
    }
}
