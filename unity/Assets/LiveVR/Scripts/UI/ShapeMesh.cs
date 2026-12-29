using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace LiveVR.UI
{
    /// <summary>
    /// Small flat meshes for icons and outlines, built in code so the panels need no art
    /// assets. All lie in the XZ plane facing +Y, centered on the origin, sizes in meters.
    /// Cached by their parameters, except the progress arc, which is rebuilt in place.
    /// </summary>
    public static class ShapeMesh
    {
        // Kept between runs in the Editor: a shape never changes, and one that Unity has destroyed is made again.
        [NoAutoStaticsCleanup]
        static readonly Dictionary<string, Mesh> Cache = new Dictionary<string, Mesh>();

        static Mesh Cached(string key, System.Func<Mesh> make)
        {
            if (!Cache.TryGetValue(key, out var m) || m == null) Cache[key] = m = make();
            return m;
        }

        static Mesh Build(List<Vector3> v, List<int> t, string name) => Fill(new Mesh { name = name }, v, t);

        static Mesh Fill(Mesh m, List<Vector3> v, List<int> t)
        {
            m.Clear();
            m.SetVertices(v);
            m.SetTriangles(t, 0);
            var n = new Vector3[v.Count];
            for (int i = 0; i < n.Length; i++) n[i] = Vector3.up;
            m.normals = n;
            m.RecalculateBounds();
            return m;
        }

        static void Quad(List<Vector3> v, List<int> t, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            // a b c d clockwise seen from +Y, so the face points up.
            int i = v.Count;
            v.Add(a); v.Add(b); v.Add(c); v.Add(d);
            t.Add(i); t.Add(i + 1); t.Add(i + 2);
            t.Add(i); t.Add(i + 2); t.Add(i + 3);
        }

        static void Rect(List<Vector3> v, List<int> t, float x0, float z0, float x1, float z1) =>
            Quad(v, t, new Vector3(x0, 0, z0), new Vector3(x0, 0, z1), new Vector3(x1, 0, z1), new Vector3(x1, 0, z0));

        /// <summary>A solid rectangle.</summary>
        public static Mesh Box(float w, float d) => Cached($"box{w}:{d}", () =>
        {
            var v = new List<Vector3>(); var t = new List<int>();
            Rect(v, t, -w / 2, -d / 2, w / 2, d / 2);
            return Build(v, t, "Box");
        });

        /// <summary>A rectangular outline of the given line width.</summary>
        public static Mesh Frame(float w, float d, float line) => Cached($"frame{w}:{d}:{line}", () =>
        {
            var v = new List<Vector3>(); var t = new List<int>();
            float x = w / 2, z = d / 2;
            Rect(v, t, -x, z - line, x, z);          // far
            Rect(v, t, -x, -z, x, -z + line);        // near
            Rect(v, t, -x, -z + line, -x + line, z - line);
            Rect(v, t, x - line, -z + line, x, z - line);
            return Build(v, t, "Frame");
        });

        /// <summary>The outline of a rectangle in dashes: nothing here yet.</summary>
        public static Mesh DashedFrame(float w, float d, float line, float dash) => Cached($"dashed{w}:{d}:{line}:{dash}", () =>
        {
            var v = new List<Vector3>(); var t = new List<int>();
            float x = w / 2, z = d / 2;
            int across = Mathf.Max(1, (int)(w / (2f * dash))), up = Mathf.Max(1, (int)(d / (2f * dash)));
            for (int i = 0; i < across; i++)
            {
                float from = -x + w * (i + 0.25f) / across, to = from + w * 0.5f / across;
                Rect(v, t, from, z - line, to, z);
                Rect(v, t, from, -z, to, -z + line);
            }
            for (int i = 0; i < up; i++)
            {
                float from = -z + d * (i + 0.25f) / up, to = from + d * 0.5f / up;
                Rect(v, t, -x, from, -x + line, to);
                Rect(v, t, x - line, from, x, to);
            }
            return Build(v, t, "Dashed frame");
        });

        /// <summary>A triangle pointing along <paramref name="dir"/> (in the XZ plane), e.g. a play mark or an arrow.</summary>
        public static Mesh Triangle(float size, Vector2 dir) => Cached($"tri{size}:{dir.x}:{dir.y}", () =>
        {
            var f = new Vector3(dir.x, 0, dir.y).normalized;
            var side = new Vector3(f.z, 0, -f.x);
            var tip = f * size * 0.5f;
            var a = -f * size * 0.5f + side * size * 0.5f;
            var b = -f * size * 0.5f - side * size * 0.5f;
            var v = new List<Vector3> { tip, a, b };
            // Wind so the face points up whichever way it points.
            var t = Vector3.Cross(a - tip, b - tip).y > 0 ? new List<int> { 0, 1, 2 } : new List<int> { 0, 2, 1 };
            return Build(v, t, "Triangle");
        });

        /// <summary>Two triangles nose to tail: "move by a bank".</summary>
        public static Mesh DoubleTriangle(float size, Vector2 dir) => Cached($"tri2{size}:{dir.x}:{dir.y}", () =>
        {
            var one = Triangle(size * 0.7f, dir);
            var f = new Vector3(dir.x, 0, dir.y).normalized * size * 0.28f;
            var src = one.vertices;
            var tris = one.triangles;
            var v = new List<Vector3>(); var t = new List<int>();
            foreach (var off in new[] { -f, f })
            {
                int i = v.Count;
                foreach (var p in src) v.Add(p + off);
                foreach (var k in tris) t.Add(i + k);
            }
            return Build(v, t, "DoubleTriangle");
        });

        /// <summary>A filled circle.</summary>
        public static Mesh Disc(float radius, int segments = 24) => Cached($"disc{radius}:{segments}", () =>
        {
            var v = new List<Vector3> { Vector3.zero }; var t = new List<int>();
            for (int i = 0; i <= segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                v.Add(new Vector3(Mathf.Sin(a) * radius, 0, Mathf.Cos(a) * radius));
                if (i > 0) { t.Add(0); t.Add(i); t.Add(i + 1); }
            }
            return Build(v, t, "Disc");
        });

        /// <summary>A bar with round ends, <paramref name="w"/> long in all.</summary>
        public static Mesh Pill(float w, float d, int segments = 32) =>
            Cached($"pill{w}:{d}:{segments}", () => PillInto(new Mesh { name = "Pill" }, w, d, segments));

        /// <summary>Fills <paramref name="mesh"/> with a <see cref="Pill"/>, for one that changes its length.</summary>
        public static Mesh PillInto(Mesh mesh, float w, float d, int segments = 32)
        {
            var v = new List<Vector3> { Vector3.zero }; var t = new List<int>();
            for (int i = 0; i < PillPoints(segments); i++)
            {
                v.Add(PillPoint(w, d, i, segments));
                t.Add(0); t.Add(i + 1); t.Add((i + 1) % PillPoints(segments) + 1);
            }
            return Fill(mesh, v, t);
        }

        /// <summary>Fills <paramref name="mesh"/> with the outline of a <see cref="Pill"/>, drawn inside its edge.</summary>
        public static Mesh PillFrameInto(Mesh mesh, float w, float d, float line, int segments = 32)
        {
            var v = new List<Vector3>(); var t = new List<int>();
            int n = PillPoints(segments);
            for (int i = 0; i < n; i++)
            {
                v.Add(PillPoint(w - 2f * line, d - 2f * line, i, segments));
                v.Add(PillPoint(w, d, i, segments));
                int k = i * 2, next = (i + 1) % n * 2;
                t.Add(k); t.Add(k + 1); t.Add(next + 1);
                t.Add(k); t.Add(next + 1); t.Add(next);
            }
            return Fill(mesh, v, t);
        }

        // Clockwise seen from +Y: the right end's half circle, then the left end's.
        static int PillPoints(int segments) => segments + 2;

        static Vector3 PillPoint(float w, float d, int i, int segments)
        {
            int half = segments / 2;
            bool right = i <= half;
            float a = (right ? i : i - 1) * Mathf.PI / half;
            float r = d / 2f, middle = (w - d) / 2f;
            return new Vector3(Mathf.Sin(a) * r + (right ? middle : -middle), 0, Mathf.Cos(a) * r);
        }

        // -- Icons, drawn on a 24 x 24 grid with y down, as in the design mockups --------

        delegate void Draw(Icon icon);

        /// <summary>Collects the strokes and areas of one icon.</summary>
        sealed class Icon
        {
            public readonly List<Vector3> V = new List<Vector3>();
            public readonly List<int> T = new List<int>();
            public float Scale, Turn; // Turn in degrees, clockwise

            Vector3 At(float x, float y)
            {
                float a = Turn * Mathf.PI / 180f, dx = x - 12f, dy = 12f - y;
                return new Vector3(dx * Mathf.Cos(a) + dy * Mathf.Sin(a), 0, dy * Mathf.Cos(a) - dx * Mathf.Sin(a)) * Scale;
            }

            /// <summary>A straight stroke with square ends, half a line longer at each end so corners close.</summary>
            public void Line(float x0, float y0, float x1, float y1, float line)
            {
                float dx = x1 - x0, dy = y1 - y0, n = Mathf.Sqrt(dx * dx + dy * dy), h = line / 2f;
                dx *= h / n;
                dy *= h / n;
                Area(x0 - dx + dy, y0 - dy - dx, x1 + dx + dy, y1 + dy - dx, x1 + dx - dy, y1 + dy + dx, x0 - dx - dy, y0 - dy + dx);
            }

            /// <summary>A stroke along a circle, clockwise between two angles in degrees from 12 o'clock.</summary>
            public void Arc(float x, float y, float r, float from, float to, float line)
            {
                int steps = System.Math.Max(1, (int)System.Math.Ceiling((to - from) / 15f));
                float r0 = r - line / 2f, r1 = r + line / 2f;
                for (int k = 0; k < steps; k++)
                {
                    float a = (from + (to - from) * k / steps) * Mathf.PI / 180f, b = (from + (to - from) * (k + 1) / steps) * Mathf.PI / 180f;
                    Area(x + r1 * Mathf.Sin(a), y - r1 * Mathf.Cos(a), x + r1 * Mathf.Sin(b), y - r1 * Mathf.Cos(b),
                        x + r0 * Mathf.Sin(b), y - r0 * Mathf.Cos(b), x + r0 * Mathf.Sin(a), y - r0 * Mathf.Cos(a));
                }
            }

            public void Dot(float x, float y, float r) => Arc(x, y, r / 2f, 0f, 360f, r);

            /// <summary>A filled four-sided area. Corners go clockwise as seen on the screen.</summary>
            public void Area(float ax, float ay, float bx, float by, float cx, float cy, float dx, float dy) =>
                Quad(V, T, At(ax, ay), At(bx, by), At(cx, cy), At(dx, dy));
        }

        static Mesh Drawn(string name, float size, float turn, Draw draw) => Cached($"icon{name}:{size}:{turn}", () =>
        {
            var icon = new Icon { Scale = size / 24f, Turn = turn };
            draw(icon);
            return Build(icon.V, icon.T, name);
        });

        /// <summary>Three faders.</summary>
        public static Mesh MixerIcon(float size) => Drawn("Mixer icon", size, 0f, i =>
        {
            for (int k = 0; k < 3; k++)
            {
                float x = 6f + 6f * k, cap = k == 0 ? 15f : k == 1 ? 8f : 12f;
                i.Line(x, 4f, x, 20f, 1.2f);
                i.Line(x - 1.2f, cap, x + 1.2f, cap, 3.2f);
            }
        });

        /// <summary>A grid of clips, one of them playing.</summary>
        public static Mesh SessionIcon(float size) => Drawn("Session icon", size, 0f, i =>
        {
            for (int k = 0; k < 9; k++)
            {
                float x = 2.75f + 7f * (k % 3), y = 4.2f + 6f * (k / 3), w = 4.5f, h = 3.6f;
                if (k == 4)
                {
                    i.Area(x - 0.6f, y - 0.6f, x + w + 0.6f, y - 0.6f, x + w + 0.6f, y + h + 0.6f, x - 0.6f, y + h + 0.6f);
                    continue;
                }
                i.Line(x, y, x + w, y, 1.2f);
                i.Line(x, y + h, x + w, y + h, 1.2f);
                i.Line(x, y, x, y + h, 1.2f);
                i.Line(x + w, y, x + w, y + h, 1.2f);
            }
        });

        /// <summary>A dial with its pointer.</summary>
        public static Mesh MacrosIcon(float size) => Drawn("Macros icon", size, 0f, i =>
        {
            const int steps = 24;
            for (int k = 0; k < steps; k++)
            {
                float a = (-138f + 276f * k / steps) * Mathf.PI / 180f, b = (-138f + 276f * (k + 1) / steps) * Mathf.PI / 180f;
                const float r0 = 8.2f, r1 = 9.9f;
                i.Area(12f + r1 * Mathf.Sin(a), 12.5f - r1 * Mathf.Cos(a), 12f + r1 * Mathf.Sin(b), 12.5f - r1 * Mathf.Cos(b),
                    12f + r0 * Mathf.Sin(b), 12.5f - r0 * Mathf.Cos(b), 12f + r0 * Mathf.Sin(a), 12.5f - r0 * Mathf.Cos(a));
            }
            i.Line(12f, 12.5f, 15.6f, 8f, 2.2f);
        });

        /// <summary>Four pads, two of them lit.</summary>
        public static Mesh PadsIcon(float size) => Drawn("Pads icon", size, 0f, i =>
        {
            for (int k = 0; k < 4; k++)
            {
                float x = k % 2 == 0 ? 3.5f : 13.1f, y = k < 2 ? 3.5f : 13.1f;
                const float w = 7.4f;
                if (k == 1 || k == 2)
                {
                    i.Area(x - 0.6f, y - 0.6f, x + w + 0.6f, y - 0.6f, x + w + 0.6f, y + w + 0.6f, x - 0.6f, y + w + 0.6f);
                    continue;
                }
                i.Line(x, y, x + w, y, 1.2f);
                i.Line(x, y + w, x + w, y + w, 1.2f);
                i.Line(x, y, x, y + w, 1.2f);
                i.Line(x + w, y, x + w, y + w, 1.2f);
            }
        });

        /// <summary>A play mark and two bars.</summary>
        public static Mesh TransportIcon(float size) => Drawn("Transport icon", size, 0f, i =>
        {
            i.Area(4f, 5.5f, 13f, 12f, 13f, 12f, 4f, 18.5f);
            i.Line(17f, 6f, 17f, 18f, 1.6f);
            i.Line(20.5f, 6f, 20.5f, 18f, 1.6f);
        });

        /// <summary>A record dot inside a clip.</summary>
        public static Mesh RecordClipIcon(float size) => Drawn("Record clip icon", size, 0f, i =>
        {
            i.Line(3f, 5f, 21f, 5f, 2f);
            i.Line(3f, 19f, 21f, 19f, 2f);
            i.Line(3f, 5f, 3f, 19f, 2f);
            i.Line(21f, 5f, 21f, 19f, 2f);
            i.Dot(12f, 12f, 4.2f);
        });

        /// <summary>A metronome with its arm to the right.</summary>
        public static Mesh MetronomeIcon(float size) => Drawn("Metronome icon", size, 0f, i =>
        {
            i.Line(8.5f, 3.5f, 15.5f, 3.5f, 2f);
            i.Line(15.5f, 3.5f, 19f, 20.5f, 2f);
            i.Line(19f, 20.5f, 5f, 20.5f, 2f);
            i.Line(5f, 20.5f, 8.5f, 3.5f, 2f);
            i.Line(12f, 15f, 18.5f, 6f, 2f);
        });

        /// <summary>A dot in a ring: tap here.</summary>
        public static Mesh TapIcon(float size) => Drawn("Tap icon", size, 0f, i =>
        {
            i.Dot(12f, 12f, 3.6f);
            i.Arc(12f, 12f, 8.5f, 0f, 360f, 2.2f);
        });

        /// <summary>An arrow that turns back to the left (undo), or on to the right.</summary>
        public static Mesh UndoIcon(float size, bool redo) => Drawn(redo ? "Redo icon" : "Undo icon", size, 0f, i =>
        {
            const float line = 2.4f;
            float X(float x) => redo ? 24f - x : x;
            i.Line(X(8f), 4.5f, X(3.5f), 9f, line);
            i.Line(X(3.5f), 9f, X(8f), 13.5f, line);
            i.Line(X(5f), 9f, X(14f), 9f, line);
            if (redo) i.Arc(10f, 14.5f, 5.5f, 180f, 360f, line);
            else i.Arc(14f, 14.5f, 5.5f, 0f, 180f, line);
            i.Line(X(14f), 20f, X(9f), 20f, line);
        });

        /// <summary>The corners of a frame around a dot: bring everything back to the middle.</summary>
        public static Mesh RecenterIcon(float size) => Drawn("Recenter icon", size, 0f, i =>
        {
            for (int k = 0; k < 4; k++)
            {
                float sx = k % 2 == 0 ? -1f : 1f, sy = k < 2 ? -1f : 1f;
                i.Line(12f + 9f * sx, 12f + 4f * sy, 12f + 9f * sx, 12f + 9f * sy, 2f);
                i.Line(12f + 4f * sx, 12f + 9f * sy, 12f + 9f * sx, 12f + 9f * sy, 2f);
            }
            i.Dot(12f, 12f, 2.6f);
        });

        /// <summary>An arrow into a tray: keep this.</summary>
        public static Mesh SaveIcon(float size) => Drawn("Save icon", size, 0f, i =>
        {
            i.Line(12f, 3.5f, 12f, 14f, 2.3f);
            i.Line(7.5f, 10.5f, 12f, 15f, 2.3f);
            i.Line(16.5f, 10.5f, 12f, 15f, 2.3f);
            i.Line(4f, 15.5f, 4f, 20f, 2f);
            i.Line(4f, 20f, 20f, 20f, 2f);
            i.Line(20f, 20f, 20f, 15.5f, 2f);
        });

        /// <summary>Two sliders.</summary>
        public static Mesh SettingsIcon(float size) => Drawn("Settings icon", size, 0f, i =>
        {
            i.Line(3f, 7f, 12f, 7f, 2f);
            i.Line(18f, 7f, 21f, 7f, 2f);
            i.Line(3f, 17f, 6f, 17f, 2f);
            i.Line(12f, 17f, 21f, 17f, 2f);
            i.Arc(15f, 7f, 2.8f, 0f, 360f, 2f);
            i.Arc(9f, 17f, 2.8f, 0f, 360f, 2f);
        });

        /// <summary>A cross: close this.</summary>
        public static Mesh CloseIcon(float size) => Drawn("Close icon", size, 0f, i =>
        {
            i.Line(5f, 5f, 19f, 19f, 2.8f);
            i.Line(19f, 5f, 5f, 19f, 2.8f);
        });

        /// <summary>A computer.</summary>
        public static Mesh MacIcon(float size) => Drawn("Mac icon", size, 0f, i =>
        {
            i.Line(2.5f, 4.5f, 21.5f, 4.5f, 1.8f);
            i.Line(2.5f, 16.5f, 21.5f, 16.5f, 1.8f);
            i.Line(3.4f, 4.5f, 3.4f, 16.5f, 1.8f);
            i.Line(20.6f, 4.5f, 20.6f, 16.5f, 1.8f);
            i.Line(8f, 20.5f, 16f, 20.5f, 1.8f);
        });

        /// <summary>A tick: it works.</summary>
        public static Mesh CheckIcon(float size) => Drawn("Check icon", size, 0f, i =>
        {
            i.Line(4f, 12.5f, 10f, 18.5f, 3f);
            i.Line(10f, 18.5f, 20.5f, 6f, 3f);
        });

        /// <summary>A broken circle, to turn while waiting.</summary>
        public static Mesh WaitIcon(float size) => Drawn("Wait icon", size, 0f, i =>
        {
            for (int k = 0; k < 4; k++) i.Arc(12f, 12f, 8.5f, k * 90f, k * 90f + 52f, 2.6f);
        });

        /// <summary>It leads to another page.</summary>
        public static Mesh NextIcon(float size) => Drawn("Next icon", size, 0f, i =>
        {
            i.Line(9f, 5.5f, 15.5f, 12f, 2f);
            i.Line(15.5f, 12f, 9f, 18.5f, 2f);
        });

        /// <summary>One sheet behind another.</summary>
        public static Mesh DuplicateIcon(float size) => Drawn("Duplicate icon", size, 0f, i =>
        {
            const float line = 2f;
            i.Line(8.5f, 8.5f, 20f, 8.5f, line);
            i.Line(20f, 8.5f, 20f, 20f, line);
            i.Line(20f, 20f, 8.5f, 20f, line);
            i.Line(8.5f, 20f, 8.5f, 8.5f, line);
            i.Line(16f, 4f, 4f, 4f, line);
            i.Line(4f, 4f, 4f, 16f, line);
        });

        /// <summary>Notes that start on the lines of a grid.</summary>
        public static Mesh QuantizeIcon(float size) => Drawn("Quantize icon", size, 0f, i =>
        {
            for (int k = 0; k < 3; k++)
            {
                float x = 4f + 7f * k;
                i.Line(x, 3f, x, 21f, 1.2f);
                i.Line(x + 1.6f, 7f + 5f * k, x + 3.6f, 7f + 5f * k, 3.4f);
            }
        });

        /// <summary>A bin: deletes a clip or a scene.</summary>
        public static Mesh BinIcon(float size) => Drawn("Bin icon", size, 0f, i =>
        {
            const float line = 1.9f;
            i.Line(4.5f, 7f, 19.5f, 7f, line);
            i.Line(9.5f, 6f, 9.5f, 4f, line);
            i.Line(9.5f, 4f, 14.5f, 4f, line);
            i.Line(14.5f, 4f, 14.5f, 6f, line);
            i.Line(6.5f, 9f, 7.5f, 20f, line);
            i.Line(7.5f, 20f, 16.5f, 20f, line);
            i.Line(16.5f, 20f, 17.5f, 9f, line);
            i.Line(10.4f, 11f, 10.4f, 16f, 1.6f);
            i.Line(13.6f, 11f, 13.6f, 16f, 1.6f);
        });

        /// <summary>A padlock: a macro holds this.</summary>
        public static Mesh LockIcon(float size) => Drawn("Lock icon", size, 0f, i =>
        {
            i.Line(8f, 11f, 8f, 7.5f, 2f);
            i.Line(16f, 11f, 16f, 7.5f, 2f);
            i.Arc(12f, 7.5f, 4f, -90f, 90f, 2f);
            i.Area(5.5f, 11f, 18.5f, 11f, 18.5f, 21f, 5.5f, 21f);
        });

        /// <summary>An open ring with a bar: on and off.</summary>
        public static Mesh PowerIcon(float size) => Drawn("Power icon", size, 0f, i =>
        {
            i.Line(12f, 4f, 12f, 10.5f, 2.4f);
            i.Arc(12f, 13f, 7f, 40f, 320f, 2.4f);
        });

        /// <summary>Lines with a dot before each: a list to choose from.</summary>
        public static Mesh ListIcon(float size) => Drawn("List icon", size, 0f, i =>
        {
            for (int k = 0; k < 3; k++)
            {
                float y = 7f + 5f * k;
                i.Line(10f, y, 20f, y, 2.2f);
                i.Dot(5f, y, 1.7f);
            }
        });

        /// <summary>Rubs out the last digit.</summary>
        public static Mesh DeleteIcon(float size) => Drawn("Delete icon", size, 0f, i =>
        {
            i.Line(8.5f, 5f, 21f, 5f, 1.8f);
            i.Line(21f, 5f, 21f, 19f, 1.8f);
            i.Line(21f, 19f, 8.5f, 19f, 1.8f);
            i.Line(8.5f, 19f, 2.5f, 12f, 1.8f);
            i.Line(2.5f, 12f, 8.5f, 5f, 1.8f);
            i.Line(12f, 9.5f, 17f, 14.5f, 1.8f);
            i.Line(17f, 9.5f, 12f, 14.5f, 1.8f);
        });

        /// <summary>An open arrowhead, up or down.</summary>
        public static Mesh ChevronIcon(float size, bool up) => Drawn(up ? "Up icon" : "Down icon", size, 0f, i =>
        {
            float tip = up ? 8.5f : 15.5f, ends = up ? 15.5f : 8.5f;
            i.Line(5f, ends, 12f, tip, 3f);
            i.Line(12f, tip, 19f, ends, 3f);
        });

        /// <summary>A push pin: a tilted outline, or upright and filled when <paramref name="pinned"/>.</summary>
        public static Mesh PinIcon(float size, bool pinned) => Drawn(pinned ? "Pinned icon" : "Pin icon", size, pinned ? 0f : 40f, i =>
        {
            const float line = 1.8f;
            i.Line(8.5f, 3f, 15.5f, 3f, line);
            i.Line(9.5f, 3f, 9.5f, 9.5f, line);
            i.Line(14.5f, 3f, 14.5f, 9.5f, line);
            i.Line(9.5f, 9.5f, 6.5f, 13.5f, line);
            i.Line(14.5f, 9.5f, 17.5f, 13.5f, line);
            i.Line(6.5f, 13.5f, 17.5f, 13.5f, line);
            i.Line(12f, 13.5f, 12f, 21f, line);
            if (!pinned) return;
            i.Area(9.5f, 3f, 14.5f, 3f, 14.5f, 9.5f, 9.5f, 9.5f);
            i.Area(9.5f, 9.5f, 14.5f, 9.5f, 17.5f, 13.5f, 6.5f, 13.5f);
        });

        /// <summary>A flat arc with an arrowhead at each end: "turn this left or right".</summary>
        public static Mesh TurnIcon(float size) => Drawn("Turn icon", size, 0f, i =>
        {
            const int steps = 12;
            const float half = 42f, middle = 24f, r = 15f, line = 1.1f; // the circle's middle lies below the icon
            for (int k = 0; k < steps; k++)
            {
                float a = (-half + 2f * half * k / steps) * Mathf.PI / 180f, b = (-half + 2f * half * (k + 1) / steps) * Mathf.PI / 180f;
                const float r0 = r - line, r1 = r + line;
                i.Area(12f + r1 * Mathf.Sin(a), middle - r1 * Mathf.Cos(a), 12f + r1 * Mathf.Sin(b), middle - r1 * Mathf.Cos(b),
                    12f + r0 * Mathf.Sin(b), middle - r0 * Mathf.Cos(b), 12f + r0 * Mathf.Sin(a), middle - r0 * Mathf.Cos(a));
            }
            for (int side = -1; side <= 1; side += 2)
            {
                // Out along the arc from its end, and to both sides of it.
                float a = side * half * Mathf.PI / 180f, s = Mathf.Sin(a), c = Mathf.Cos(a);
                float x = 12f + r * s, y = middle - r * c, ax = side * c * 5f, ay = side * s * 5f, bx = s * 3.6f, by = -c * 3.6f;
                // Clockwise on the screen whichever end it is; the tip is one corner twice.
                if (side > 0) i.Area(x + bx, y + by, x + ax, y + ay, x + ax, y + ay, x - bx, y - by);
                else i.Area(x - bx, y - by, x + ax, y + ay, x + ax, y + ay, x + bx, y + by);
            }
        });

        /// <summary>Rows of steps, some of them on.</summary>
        public static Mesh StepsIcon(float size) => Drawn("Steps icon", size, 0f, i =>
        {
            for (int k = 0; k < 12; k++)
            {
                float x = 2.6f + 5f * (k % 4), y = 4.2f + 5.6f * (k / 4);
                const float w = 3.8f;
                if (k == 0 || k == 3 || k == 5 || k == 10)
                {
                    i.Area(x - 0.4f, y - 0.4f, x + w + 0.4f, y - 0.4f, x + w + 0.4f, y + w + 0.4f, x - 0.4f, y + w + 0.4f);
                    continue;
                }
                i.Line(x, y, x + w, y, 0.9f);
                i.Line(x, y + w, x + w, y + w, 0.9f);
                i.Line(x, y, x, y + w, 0.9f);
                i.Line(x + w, y, x + w, y + w, 0.9f);
            }
        });

        /// <summary>
        /// Fills <paramref name="mesh"/> with slanted stripes inside a rectangle that stands on z = 0,
        /// with x = 0 in its middle.
        /// </summary>
        public static void StripesInto(Mesh mesh, float w, float d, float line, float gap)
        {
            var v = new List<Vector3>(); var t = new List<int>();
            var shape = new List<Vector2>(); var cut = new List<Vector2>();
            for (float at = 0f; at < w + d; at += line + gap)
            {
                shape.Clear();
                shape.Add(new Vector2(0, 0)); shape.Add(new Vector2(0, d)); shape.Add(new Vector2(w, d)); shape.Add(new Vector2(w, 0));
                CutSlant(shape, cut, at, 1f);
                CutSlant(cut, shape, at + line, -1f);
                int first = v.Count;
                foreach (var p in shape) v.Add(new Vector3(p.x - w / 2f, 0, p.y));
                for (int i = 2; i < shape.Count; i++) { t.Add(first); t.Add(first + i - 1); t.Add(first + i); }
            }
            Fill(mesh, v, t);
        }

        /// <summary>The part of a shape where x + y is above <paramref name="at"/>, or below it with side -1.</summary>
        static void CutSlant(List<Vector2> shape, List<Vector2> into, float at, float side)
        {
            into.Clear();
            for (int i = 0; i < shape.Count; i++)
            {
                Vector2 a = shape[i], b = shape[(i + 1) % shape.Count];
                float da = (a.x + a.y - at) * side, db = (b.x + b.y - at) * side;
                if (da >= 0f) into.Add(a);
                if (da >= 0f == db >= 0f) continue;
                float k = da / (da - db);
                into.Add(new Vector2(a.x + (b.x - a.x) * k, a.y + (b.y - a.y) * k));
            }
        }

        /// <summary>A plus sign.</summary>
        public static Mesh Plus(float size, float line) => Cached($"plus{size}:{line}", () =>
        {
            var v = new List<Vector3>(); var t = new List<int>();
            Rect(v, t, -size / 2, -line / 2, size / 2, line / 2);
            Rect(v, t, -line / 2, -size / 2, -line / 2 + line, -line / 2);
            Rect(v, t, -line / 2, line / 2, line / 2, size / 2);
            return Build(v, t, "Plus");
        });

        /// <summary>
        /// Fills <paramref name="mesh"/> with an arc of a ring from 12 o'clock clockwise,
        /// <paramref name="fraction"/> of the way round. Used for "fills once per loop".
        /// </summary>
        public static void Arc(Mesh mesh, float radius, float line, float fraction, int segments = 48)
        {
            var v = new List<Vector3>(); var t = new List<int>();
            int n = Mathf.Max(1, Mathf.CeilToInt(segments * Mathf.Clamp01(fraction)));
            float r0 = radius - line, r1 = radius;
            for (int i = 0; i <= n; i++)
            {
                float a = Mathf.Min(i / (float)segments, fraction) * Mathf.PI * 2f;
                float s = Mathf.Sin(a), c = Mathf.Cos(a);
                v.Add(new Vector3(s * r0, 0, c * r0));
                v.Add(new Vector3(s * r1, 0, c * r1));
                if (i > 0)
                {
                    int k = i * 2;
                    t.Add(k - 2); t.Add(k - 1); t.Add(k + 1);
                    t.Add(k - 2); t.Add(k + 1); t.Add(k);
                }
            }
            Fill(mesh, v, t);
        }
    }
}
