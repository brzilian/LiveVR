using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;

namespace LiveVR.Interaction
{
    /// <summary>
    /// Where the user sat, and which way was ahead, when the panels were last put in front of them.
    /// Saved layouts are kept from here, so that after a recenter in another chair, or with another
    /// boundary, they open around the new spot. Meters and degrees, y up, yaw clockwise from above.
    /// </summary>
    public struct Front
    {
        public Vector3 Eyes;
        public float Yaw;

        public Front(Vector3 eyes, float yaw)
        {
            Eyes = eyes;
            Yaw = yaw;
        }

        Quaternion Turn => Quaternion.CreateFromAxisAngle(Vector3.UnitY, Yaw * (float)Math.PI / 180f);

        public (Vector3 at, Quaternion turn) ToRoom(Vector3 at, Quaternion turn) =>
            (Eyes + Vector3.Transform(at, Turn), Quaternion.Normalize(Turn * turn));

        public (Vector3 at, Quaternion turn) FromRoom(Vector3 at, Quaternion turn)
        {
            var back = Quaternion.Conjugate(Turn);
            return (Vector3.Transform(at - Eyes, back), Quaternion.Normalize(back * turn));
        }

        /// <summary>How far apart two places are on the floor. Standing up doesn't count.</summary>
        public float FloorDistance(Vector3 to) => new Vector2(to.X - Eyes.X, to.Z - Eyes.Z).Length();

        /// <summary>
        /// The front of someone who has never recentered. Looking at the palm menu they face to one
        /// side, so it goes by the panels: ahead is the one nearest the middle of them all.
        /// </summary>
        public static Front Guess(Vector3 eyes, float headYaw, IEnumerable<Vector3> panels)
        {
            var ways = panels.Select(p => new Vector2(p.X - eyes.X, p.Z - eyes.Z)).Where(w => w.Length() > 0.05f).Select(Vector2.Normalize).ToList();
            var middle = Vector2.Zero;
            foreach (var w in ways) middle += w;
            if (middle.Length() < 0.1f) return new Front(eyes, headYaw); // none, or all the way round
            middle = Vector2.Normalize(middle);
            var ahead = ways.OrderByDescending(w => Vector2.Dot(w, middle)).First();
            return new Front(eyes, (float)(Math.Atan2(ahead.X, ahead.Y) * 180 / Math.PI));
        }

        public override string ToString() => string.Join(",", new[] { Eyes.X, Eyes.Y, Eyes.Z, Yaw }.Select(PanelLayout.Num));

        public static Front? Parse(string s)
        {
            var v = PanelLayout.Numbers((s ?? "").Split(','));
            return v != null && v.Length == 4 ? new Front(new Vector3(v[0], v[1], v[2]), v[3]) : (Front?)null;
        }
    }

    /// <summary>One panel in a layout.</summary>
    public struct PanelSpot
    {
        /// <summary>As in its saved place, e.g. ClipLauncher.</summary>
        public string Id;
        /// <summary>From the user's <see cref="Front"/>.</summary>
        public Vector3 At;
        public Quaternion Turn;
        /// <summary>Of its glass, meters.</summary>
        public float Width, Depth;
        /// <summary>Not hidden in the dock.</summary>
        public bool Shown;
        /// <summary>The mixer is pinned, or the transport bar shows its other part.</summary>
        public bool Open;

        /// <summary>
        /// The point that stays put when the panel changes size: the middle, but for the pads, whose
        /// size is a setting, the left edge. So a layout still fits after the setting has changed.
        /// </summary>
        public Vector3 Anchor => At + ToAnchor(Width);

        /// <summary>Where the middle belongs if the panel is this wide now.</summary>
        public Vector3 AtFor(float width) => Anchor - ToAnchor(width);

        Vector3 ToAnchor(float width) => Id == "Pads" ? Vector3.Transform(new Vector3(-width / 2f, 0, 0), Turn) : Vector3.Zero;
    }

    /// <summary>An arrangement of all panels of a workspace.</summary>
    public sealed class PanelLayout
    {
        const float SameWithin = 0.004f, SameDegrees = 1.5f;

        public readonly List<PanelSpot> Spots = new List<PanelSpot>();

        /// <summary>Whether it looks the same. A panel that only one of the two knows doesn't count, nor does the place of a hidden one.</summary>
        public bool SameAs(PanelLayout other)
        {
            if (other == null) return false;
            foreach (var a in Spots)
                foreach (var b in other.Spots)
                {
                    if (a.Id != b.Id) continue;
                    if (a.Shown != b.Shown) return false;
                    if (!a.Shown) continue;
                    if (a.Open != b.Open || Vector3.Distance(a.Anchor, b.Anchor) > SameWithin) return false;
                    float half = Math.Min(1f, Math.Abs(Quaternion.Dot(a.Turn, b.Turn)));
                    if (2 * Math.Acos(half) * 180 / Math.PI > SameDegrees) return false;
                }
            return true;
        }

        /// <summary>The panel in front of the user gives the layout its name.</summary>
        public string Name
        {
            get
            {
                int i = InFront();
                return i < 0 ? "Empty" : NameOf(Spots[i].Id);
            }
        }

        static string NameOf(string id) => id == "ClipLauncher" ? "Session" : id == "Sequencer" ? "Steps" : id;

        static (float across, float up) Seen(Vector3 at)
        {
            double floor = Math.Sqrt(at.X * at.X + at.Z * at.Z);
            return ((float)(Math.Atan2(at.X, at.Z) * 180 / Math.PI), (float)(Math.Atan2(at.Y, floor) * 180 / Math.PI));
        }

        int InFront()
        {
            int best = -1;
            float least = float.MaxValue;
            for (int i = 0; i < Spots.Count; i++)
            {
                if (!Spots[i].Shown || Spots[i].Id == "Dock") continue;
                var (across, up) = Seen(Spots[i].At);
                float off = Math.Abs(across) + 0.3f * Math.Abs(up + 30f);
                if (Spots[i].Id == "Transport") off += 1000f; // only if there is nothing else
                if (off >= least) continue;
                least = off;
                best = i;
            }
            return best;
        }

        /// <summary>One panel on the little map: its middle, right and up from the map's, and its size.</summary>
        public struct Mark
        {
            public float X, Y, Width, Height;
            public bool InFront;
        }

        /// <summary>The panels as the user sees them, fitted into a map of this size. The one in front comes last, on top.</summary>
        public List<Mark> Map(float width, float height)
        {
            var marks = new List<Mark>();
            int front = InFront();
            float x0 = float.MaxValue, x1 = float.MinValue, y0 = x0, y1 = x1;
            for (int i = 0; i < Spots.Count; i++)
            {
                var s = Spots[i];
                if (!s.Shown || s.Id == "Dock") continue;
                var (across, up) = Seen(s.At);
                float away = Math.Max(0.2f, s.At.Length());
                float facing = Math.Max(0.3f, Math.Abs(Vector3.Dot(Vector3.Transform(Vector3.UnitY, s.Turn), s.At / away)));
                var m = new Mark { X = across, Y = up, Width = Angle(s.Width, away), Height = Angle(s.Depth, away) * facing, InFront = i == front };
                x0 = Math.Min(x0, m.X - m.Width / 2f);
                x1 = Math.Max(x1, m.X + m.Width / 2f);
                y0 = Math.Min(y0, m.Y - m.Height / 2f);
                y1 = Math.Max(y1, m.Y + m.Height / 2f);
                marks.Add(m);
            }
            float scale = Math.Min(width / Math.Max(100f, x1 - x0), height / Math.Max(40f, y1 - y0));
            for (int i = 0; i < marks.Count; i++)
            {
                var m = marks[i];
                m.X = (m.X - (x0 + x1) / 2f) * scale;
                m.Y = (m.Y - (y0 + y1) / 2f) * scale;
                m.Width *= scale;
                m.Height *= scale;
                marks[i] = m;
            }
            return marks.OrderBy(m => m.InFront).ToList();
        }

        static float Angle(float size, float away) => (float)(2 * Math.Atan2(size / 2f, away) * 180 / Math.PI);

        // -- As text -----------------------------------------------------------

        internal static string Num(float v) => v.ToString("R", CultureInfo.InvariantCulture);

        internal static float[] Numbers(IReadOnlyList<string> words)
        {
            var v = new float[words.Count];
            for (int i = 0; i < v.Length; i++)
                if (!float.TryParse(words[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v[i]) || float.IsNaN(v[i]) || float.IsInfinity(v[i])) return null;
            return v;
        }

        public override string ToString() => string.Join(";", Spots.Select(s => s.Id + "," + string.Join(",", new[]
        {
            s.At.X, s.At.Y, s.At.Z, s.Turn.X, s.Turn.Y, s.Turn.Z, s.Turn.W, s.Width, s.Depth, s.Shown ? 1f : 0f, s.Open ? 1f : 0f,
        }.Select(Num))));

        /// <summary>Null if the text isn't a layout.</summary>
        public static PanelLayout Parse(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            var layout = new PanelLayout();
            foreach (string part in text.Split(';'))
            {
                var words = part.Split(',');
                var v = Numbers(words.Skip(1).ToList());
                if (v == null || v.Length != 11) return null;
                var turn = new Quaternion(v[3], v[4], v[5], v[6]);
                if (turn.Length() < 0.5f) return null;
                layout.Spots.Add(new PanelSpot
                {
                    Id = words[0], At = new Vector3(v[0], v[1], v[2]), Turn = Quaternion.Normalize(turn),
                    Width = v[7], Depth = v[8], Shown = v[9] > 0.5f, Open = v[10] > 0.5f,
                });
            }
            return layout;
        }
    }

    /// <summary>
    /// The three saved layouts of one workspace. A saved layout stays as it is until the user saves
    /// over it: moving panels only makes its button say so. Pure logic with no Unity calls, so
    /// tools/layout-check can run it.
    /// </summary>
    public sealed class LayoutBook
    {
        public const int Count = 3;

        public enum State { Empty, Saved, Current, Changed }
        public enum Did { Nothing, Saved, Load }

        readonly PanelLayout[] _slots = new PanelLayout[Count];
        PanelLayout _standard; // as the last recenter left the panels
        PanelLayout[] _slotsBefore;
        int _currentBefore = -1;

        /// <summary>The layout the user is in, also after they have moved something; -1 for none.</summary>
        public int Current { get; private set; } = -1;
        /// <summary>Save was pressed: the next layout button keeps what the user sees.</summary>
        public bool Saving { get; set; }

        public PanelLayout this[int i] => _slots[i];

        /// <summary>What was remembered. Call before anything else.</summary>
        public void Load(int i, PanelLayout layout) => _slots[i] = layout;

        public void LoadCurrent(int i) => Current = i >= 0 && i < Count && _slots[i] != null ? i : -1;

        public State StateOf(int i, PanelLayout now) =>
            _slots[i] == null ? State.Empty : i != Current ? State.Saved : _slots[i].SameAs(now) ? State.Current : State.Changed;

        public string Label(int i, PanelLayout now)
        {
            var state = StateOf(i, now);
            string words = state == State.Empty ? "Save here" : Saving ? "Replace" : state == State.Changed ? "Changed" : _slots[i].Name;
            return (i + 1) + " " + words;
        }

        /// <summary>A layout button was pressed. The app moves the panels if it says Load.</summary>
        /// <param name="now">What the user sees.</param>
        /// <param name="lost">Something the user hasn't saved elsewhere goes away, so offer Undo.</param>
        public Did Press(int i, PanelLayout now, out bool lost)
        {
            lost = false;
            var there = _slots[i];
            bool same = there != null && there.SameAs(now);
            if (Saving || there == null)
            {
                Keep();
                lost = there != null && !same;
                _slots[i] = now;
                Current = i;
                Saving = false;
                return Did.Saved;
            }
            if (same)
            {
                Current = i;
                return Did.Nothing;
            }
            Keep();
            lost = !now.SameAs(_standard) && !_slots.Any(now.SameAs);
            Current = i;
            return Did.Load;
        }

        /// <summary>The panels went back to the standard layout, which belongs to no button.</summary>
        public void Recentered(PanelLayout now)
        {
            Keep();
            _standard = now;
            Current = -1;
            Saving = false;
        }

        void Keep()
        {
            _slotsBefore = (PanelLayout[])_slots.Clone();
            _currentBefore = Current;
        }

        /// <summary>Takes back the last press or recenter, as far as the buttons go.</summary>
        public void Undo()
        {
            if (_slotsBefore == null) return;
            Array.Copy(_slotsBefore, _slots, Count);
            Current = _currentBefore;
            _slotsBefore = null;
            Saving = false;
        }
    }
}
