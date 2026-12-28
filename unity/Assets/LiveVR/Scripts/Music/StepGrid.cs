using System;
using System.Globalization;

namespace LiveVR.Music
{
    /// <summary>
    /// The 32 steps that look at a <see cref="StepClip"/>: which part of it, how fine, and one pitch.
    /// A note belongs to the step it is nearest to, and changing how fine the steps are moves no notes.
    /// Pure logic with no Unity calls, so tools/steps-check can run it.
    /// </summary>
    public sealed class StepGrid
    {
        public const int Count = 32, Columns = 8, Rows = Count / Columns;
        public const int MaxBars = 16, MaxNoteSteps = 32;
        const float Eps = 1e-3f;

        public readonly StepClip Clip;
        public StepGrid(StepClip clip) { Clip = clip; }

        /// <summary>Beats in a step: 1, 0.5, 0.25 or 0.125.</summary>
        public float Step { get; private set; } = 0.25f;
        public int Page { get; private set; }
        public int Pitch;

        public float PageBeats => Count * Step;
        public int Pages => Math.Max(1, (int)Math.Ceiling(Clip.Length / PageBeats - Eps));

        public void SetStep(float beats)
        {
            float start = Page * PageBeats;
            Step = beats;
            Page = (int)((start + Eps) / PageBeats);
            Clamp();
        }

        public void Turn(int pages)
        {
            Page += pages;
            Clamp();
        }

        /// <summary>Goes to the page with this place in the clip.</summary>
        public void Show(float beats)
        {
            Page = (int)(Math.Max(0f, beats) / PageBeats);
            Clamp();
        }

        /// <summary>Call every frame: the clip may have got shorter.</summary>
        public void Clamp() => Page = Math.Max(0, Math.Min(Pages - 1, Page));

        public float StartOf(int i) => (Page * Count + i) * Step;

        /// <summary>The clip ends before this step.</summary>
        public bool IsPastEnd(int i) => StartOf(i) >= Clip.Length - Eps;

        /// <summary>The part of the clip whose notes count as this step's.</summary>
        void Span(int i, out float from, out float to)
        {
            float t = StartOf(i);
            from = t - Step / 2f;
            to = t + Step >= Clip.Length - Eps ? Clip.Length : t + Step / 2f; // the last step has them all up to the end
        }

        public bool TryNote(int i, out StepNote note)
        {
            note = default;
            if (IsPastEnd(i)) return false;
            Span(i, out float from, out float to);
            float t = StartOf(i), best = float.MaxValue;
            foreach (var n in Clip.Notes)
            {
                if (n.Pitch != Pitch || n.Start < from - 1e-5f || n.Start >= to - 1e-5f) continue;
                float off = Math.Abs(n.Start - t);
                if (off >= best) continue;
                best = off;
                note = n;
            }
            return best < float.MaxValue;
        }

        /// <summary>How much of a step without a note of its own an earlier note still sounds in, 0..1.</summary>
        public float Tail(int i, out StepNote of)
        {
            of = default;
            float t = StartOf(i), most = 0f;
            if (IsPastEnd(i)) return 0f;
            foreach (var n in Clip.Notes)
            {
                if (n.Pitch != Pitch || n.Start >= t || n.End <= t + Eps) continue;
                float share = Math.Min(1f, (n.End - t) / Step);
                if (share <= most) continue;
                most = share;
                of = n;
            }
            return most;
        }

        /// <summary>Another pitch has a note on this step.</summary>
        public bool HasOther(int i)
        {
            if (IsPastEnd(i)) return false;
            Span(i, out float from, out float to);
            foreach (var n in Clip.Notes)
                if (n.Pitch != Pitch && n.Start >= from - 1e-5f && n.Start < to - 1e-5f) return true;
            return false;
        }

        /// <summary>The clip has notes of this pitch.</summary>
        public bool Uses(int pitch)
        {
            foreach (var n in Clip.Notes) if (n.Pitch == pitch && n.Start < Clip.Length - Eps) return true;
            return false;
        }

        /// <summary>The step the playhead is on, or -1 if that isn't on this page.</summary>
        public int StepAt(float beats)
        {
            if (beats < 0f || beats >= Clip.Length) return -1;
            int i = (int)Math.Floor(beats / Step + 1e-4f) - Page * Count;
            return i >= 0 && i < Count ? i : -1;
        }

        // -- Changes -----------------------------------------------------------

        public StepNote NewNote(int i, int velocity) =>
            new StepNote { Pitch = Pitch, Start = StartOf(i), Length = Step, Velocity = velocity, Chance = 100 };

        /// <summary>A dragged note's length in beats: whole steps, up to the next note of that pitch.</summary>
        public float LengthFor(StepNote note, float steps)
        {
            int whole = Math.Max(1, Math.Min(MaxNoteSteps, (int)Math.Floor(steps + 0.5f)));
            return Math.Min(whole * Step, Clip.Room(note.Pitch, note.Start));
        }

        public float Bars => Clip.Length / Clip.Bar;

        /// <summary>The clip's length with a bar less or more, or 0 if it can't.</summary>
        public float Resized(int bars)
        {
            if (!Clip.Exists || Clip.Doubling) return 0f;
            int to = bars < 0 ? (int)Math.Ceiling(Bars - Eps) - 1 : (int)Math.Floor(Bars + Eps) + 1;
            return to >= 1 && to <= MaxBars ? to * Clip.Bar : 0f;
        }

        public bool CanDouble => Clip.Exists && !Clip.Doubling && Clip.Length > 0f && 2f * Bars <= MaxBars + Eps;

        // -- Words -------------------------------------------------------------

        static string Num(float v)
        {
            float whole = (float)Math.Round(v);
            return Math.Abs(v - whole) < 0.01f ? whole.ToString("0", CultureInfo.InvariantCulture) : v.ToString("0.0#", CultureInfo.InvariantCulture);
        }

        public string LengthText() => !Clip.Exists ? "" : Num(Bars) + (Math.Abs(Bars - 1f) < 0.01f ? " bar" : " bars");

        public string PageText()
        {
            if (!Clip.Exists) return "";
            float perPage = PageBeats / Clip.Bar;
            int whole = (int)Math.Round(perPage), bars = (int)Math.Ceiling(Bars - Eps);
            // In 3/4, say, a page doesn't hold whole bars.
            if (whole < 1 || Math.Abs(perPage - whole) > 0.01f) return $"Page {Page + 1} of {Pages}";
            int first = Page * whole + 1, last = Math.Min(bars, first + whole - 1);
            return last > first ? $"Bars {first}-{last} of {bars}" : $"Bar {first} of {Math.Max(1, bars)}";
        }

        /// <summary>Where a row starts, as Live writes it: 2 is a bar, 2.3 its third beat.</summary>
        public string RowText(int row)
        {
            int i = row * Columns;
            if (IsPastEnd(i)) return "";
            float t = StartOf(i) + Eps;
            int bar = (int)(t / Clip.Bar), beat = (int)((t - bar * Clip.Bar) / Clip.Beat);
            return beat == 0 ? (bar + 1).ToString(CultureInfo.InvariantCulture) : $"{bar + 1}.{beat + 1}";
        }

        /// <summary>What a step's note is set to, as it stands on the step.</summary>
        public string ValueText(StepChange what, StepNote n) =>
            what == StepChange.Velocity ? n.Velocity.ToString(CultureInfo.InvariantCulture)
            : what == StepChange.Chance ? n.Chance.ToString(CultureInfo.InvariantCulture) + "%"
            : Num(n.Length / Step);

        public string Readout(int i, StepChange what, StepNote n)
        {
            string value = ValueText(what, n);
            return $"Step {Page * Count + i + 1}: " + (what == StepChange.Velocity ? "velocity " + value
                : what == StepChange.Chance ? value + " chance"
                : value + (n.Length > Step + Eps ? " steps long" : " step long"));
        }
    }

    /// <summary>The 16 sounds beside the steps, for a clip that isn't drums: notes of the set's scale, from the bottom left.</summary>
    public static class StepScale
    {
        public const int Count = 16, MinOctave = -2, MaxOctave = 8;

        public static int Note(int place, MusicKey key, int octave) =>
            PadLayout.MiddleC + 12 * (octave - 3) + key.Root + PadLayout.Degree(key, place);

        /// <summary>The octave that has this note among its 16, low down.</summary>
        public static int OctaveOf(int note, MusicKey key) => Clamp((int)Math.Floor((note - key.Root) / 12f) - 2);

        public static int Clamp(int octave) => Math.Max(MinOctave, Math.Min(MaxOctave, octave));
    }
}
