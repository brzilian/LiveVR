using System.Collections.Generic;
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
        static readonly Dictionary<string, Mesh> Cache = new Dictionary<string, Mesh>();

        static Mesh Cached(string key, System.Func<Mesh> make)
        {
            if (!Cache.TryGetValue(key, out var m) || m == null) Cache[key] = m = make();
            return m;
        }

        static Mesh Build(List<Vector3> v, List<int> t, string name)
        {
            var m = new Mesh { name = name };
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
        public static Mesh Pill(float w, float d, int segments = 32) => Cached($"pill{w}:{d}:{segments}", () =>
        {
            var v = new List<Vector3> { Vector3.zero }; var t = new List<int>();
            for (int i = 0; i < PillPoints(segments); i++)
            {
                v.Add(PillPoint(w, d, i, segments));
                t.Add(0); t.Add(i + 1); t.Add((i + 1) % PillPoints(segments) + 1);
            }
            return Build(v, t, "Pill");
        });

        /// <summary>The outline of a <see cref="Pill"/>, drawn inside its edge.</summary>
        public static Mesh PillFrame(float w, float d, float line, int segments = 32) => Cached($"pillframe{w}:{d}:{line}:{segments}", () =>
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
            return Build(v, t, "PillFrame");
        });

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
            mesh.Clear();
            mesh.SetVertices(v);
            mesh.SetTriangles(t, 0);
            var nrm = new Vector3[v.Count];
            for (int i = 0; i < nrm.Length; i++) nrm[i] = Vector3.up;
            mesh.normals = nrm;
            mesh.RecalculateBounds();
        }
    }
}
