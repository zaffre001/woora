// Layers that a game cuts while they play: what the rig says about it, and the mesh of a layer that has been cut.
using System;
using System.Collections.Generic;

namespace Woora
{
    /// <summary>A place in the mesh of a layer as the rig has it: in the triangle of three vertices, with the share of each. One share is 1 for a vertex itself.</summary>
    struct Spot3
    {
        public int A, B, C; public double U, V, W;
        public static Spot3 At(int i) => new Spot3 { A = i, B = i, C = i, U = 1 };
        /// <summary>All places with their shares together. They lie in one triangle, so no more than three vertices count.</summary>
        public static Spot3 Mix(Spot3 a, double p, Spot3 b, double q, Spot3 c = default, double r = 0)
        {
            Span<int> at = stackalloc int[9]; Span<double> w = stackalloc double[9]; int n = 0;
            Add(a, p, at, w, ref n); Add(b, q, at, w, ref n); if (r != 0) Add(c, r, at, w, ref n);
            for (int i = 0; i < Math.Min(3, n); i++) for (int k = i + 1; k < n; k++) if (w[k] > w[i]) { (w[i], w[k]) = (w[k], w[i]); (at[i], at[k]) = (at[k], at[i]); }
            double sum = w[0] + (n > 1 ? w[1] : 0) + (n > 2 ? w[2] : 0);
            return new Spot3 { A = at[0], U = w[0] / sum, B = n > 1 ? at[1] : at[0], V = n > 1 ? w[1] / sum : 0, C = n > 2 ? at[2] : at[0], W = n > 2 ? w[2] / sum : 0 };
        }
        static void Add(in Spot3 s, double by, Span<int> at, Span<double> w, ref int n) { Put(s.A, s.U * by, at, w, ref n); Put(s.B, s.V * by, at, w, ref n); Put(s.C, s.W * by, at, w, ref n); }
        static void Put(int i, double v, Span<int> at, Span<double> w, ref int n) { if (v < 1e-9) return; for (int k = 0; k < n; k++) if (at[k] == i) { w[k] += v; return; } at[n] = i; w[n++] = v; }
        public double Of(float[] v, int wide = 1, int of = 0) => U * v[A * wide + of] + V * v[B * wide + of] + W * v[C * wide + of];
    }

    public sealed partial class Rig
    {
        /// <summary>"cut": { "root": [x, y], "ink": [x, y], "width": 5 } of a layer.</summary>
        static void ReadCut(Layer l, Node n)
        {
            if (!n.Exists) return; if (!n.IsObj) { n.Error("expected { \"root\": [x, y], \"ink\": [x, y], \"width\": 5 }, all of which may be left out"); return; }
            l.Cuts = true; l.CutRoot = n["root"].Nums(2, "a point [x, y]"); l.Ink = n["ink"].Nums(2, "a point [x, y]"); l.InkWide = n["width"].Num(5, 0.5f, 200);
            if (n["width"].Exists && !n["ink"].Exists) n["width"].Error("width is that of the line along a cut, which needs ink", "\"ink\": [x, y] is a place in the layer's outline, whose colour the line takes"); n.Done();
        }

        /// <summary>Where the picture is to be seen, in squares of 2 pixels, row by row.</summary>
        internal static bool[] SolidOf(AlphaImage img)
        {
            if (img.A == null) return img.Solid; int nx = (img.W + 1) / 2, ny = (img.H + 1) / 2; var s = new bool[nx * ny];
            for (int y = 0; y < img.H; y++) for (int x = 0; x < img.W; x++) if (img.A[y * img.W + x] > 127) s[y / 2 * nx + x / 2] = true; return s;
        }
        internal static bool Solid(Layer l, double u, double v)
        {
            if (l.Solid == null) return true; if (!(u >= 0 && v >= 0 && u < l.W && v < l.H)) return false; return l.Solid[(int)v / 2 * ((l.W + 1) / 2) + (int)u / 2];
        }
        /// <summary>The convex outline of what is to be seen in these triangles, with each vertex at its place in p. Null if nothing is.</summary>
        internal static float[] Seen(Layer l, List<Spot3> v, List<int> tris, float[] p)
        {
            var all = new List<(float x, float y)>(); if (l.Solid == null) for (int i = 0; i < v.Count; i++) all.Add((p[2 * i], p[2 * i + 1]));
            else for (int t = 0; t < tris.Count; t += 3)
            {
                int i0 = tris[t], i1 = tris[t + 1], i2 = tris[t + 2]; Spot3 a = v[i0], b = v[i1], c = v[i2]; double ax = a.Of(l.Uv, 2), ay = a.Of(l.Uv, 2, 1), bx = b.Of(l.Uv, 2) - ax, by = b.Of(l.Uv, 2, 1) - ay, cx = c.Of(l.Uv, 2) - ax, cy = c.Of(l.Uv, 2, 1) - ay;
                int n = (int)Math.Min(200, 1 + Math.Sqrt(Math.Max(bx * bx + by * by, cx * cx + cy * cy)) / 2);
                for (int i = 0; i < n; i++) for (int k = 0; k < n - i; k++)
                {
                    double q = (i + 1 / 3.0) / n, r = (k + 1 / 3.0) / n, o = 1 - q - r; if (Solid(l, ax + q * bx + r * cx, ay + q * by + r * cy)) all.Add(((float)(o * p[2 * i0] + q * p[2 * i1] + r * p[2 * i2]), (float)(o * p[2 * i0 + 1] + q * p[2 * i1 + 1] + r * p[2 * i2 + 1])));
                }
            }
            if (all.Count == 0) return null; all.Sort(); var hull = new List<(float x, float y)>();
            for (int side = 0; side < 2; side++, all.Reverse())
            {
                int from = hull.Count; foreach (var q in all) { while (hull.Count >= from + 2 && Turn(hull[hull.Count - 2], hull[hull.Count - 1], q) <= 0) hull.RemoveAt(hull.Count - 1); hull.Add(q); } hull.RemoveAt(hull.Count - 1);
            }
            if (hull.Count == 0) hull.Add(all[0]); var r2 = new float[2 * hull.Count]; for (int i = 0; i < hull.Count; i++) { r2[2 * i] = hull[i].x; r2[2 * i + 1] = hull[i].y; } return r2;
            static double Turn((float x, float y) a, (float x, float y) b, (float x, float y) c) => ((double)b.x - a.x) * ((double)c.y - a.y) - ((double)b.y - a.y) * ((double)c.x - a.x);
        }

        internal Rig With(List<Layer> layers) { var r = (Rig)MemberwiseClone(); r.Layers = layers; return r; }

        static long Edge(int a, int b) => a < b ? (long)a << 32 | (uint)b : (long)b << 32 | (uint)a;

        /// <summary>A part of a layer, as a layer: its vertices lie somewhere in the mesh of the whole one, and everything that bends that bends them. A line of the layer's ink goes along what was cut.</summary>
        internal static Layer PartOf(Layer whole, List<Spot3> places, List<int> triangles)
        {
            var v = new List<Spot3>(places); var tris = new List<int>(triangles); int plain = v.Count; var off = new List<float>(); if (whole.Ink != null) DrawInk(whole, places, triangles, v, tris, off);
            int n = v.Count; var l = whole.Copy(); l.Sliced = true; l.Count = n; l.Tris = tris.ToArray(); l.Rest = new float[2 * n]; l.Uv = new float[2 * n]; l.BoneIx = new int[4 * n]; l.Weight = new float[4 * n]; l.Z = new float[4 * n];
            var bones = new int[12]; var share = new double[12]; var deep = new double[12];
            for (int i = 0; i < n; i++)
            {
                var s = v[i]; for (int k = 0; k < 2; k++) { l.Rest[2 * i + k] = (float)s.Of(whole.Rest, 2, k); l.Uv[2 * i + k] = (float)s.Of(whole.Uv, 2, k); }
                if (i >= plain) { l.Rest[2 * i] += off[2 * (i - plain)]; l.Rest[2 * i + 1] += off[2 * (i - plain) + 1]; l.Uv[2 * i] = whole.Ink[0] - whole.X + 0.5f; l.Uv[2 * i + 1] = whole.Ink[1] - whole.Y + 0.5f; }
                if (s.U == 1) { Array.Copy(whole.BoneIx, 4 * s.A, l.BoneIx, 4 * i, 4); Array.Copy(whole.Weight, 4 * s.A, l.Weight, 4 * i, 4); Array.Copy(whole.Z, 4 * s.A, l.Z, 4 * i, 4); continue; }
                int m = 0; Hold(s.A, s.U); Hold(s.B, s.V); Hold(s.C, s.W); double sum = 0; int most = Math.Min(4, m);
                for (int a = 0; a < most; a++) { for (int b = a + 1; b < m; b++) if (share[b] > share[a]) { (share[a], share[b]) = (share[b], share[a]); (bones[a], bones[b]) = (bones[b], bones[a]); (deep[a], deep[b]) = (deep[b], deep[a]); } sum += share[a]; }
                for (int a = 0; a < most; a++) { l.BoneIx[4 * i + a] = bones[a]; l.Weight[4 * i + a] = m == 1 ? 1 : (float)(share[a] / sum); l.Z[4 * i + a] = (float)(deep[a] / share[a]); }
                void Hold(int at, double by)
                {
                    if (by > 0) for (int k = 4 * at; k < 4 * at + 4 && whole.Weight[k] > 0; k++)
                    {
                        int j = Array.IndexOf(bones, whole.BoneIx[k], 0, m); if (j < 0) { j = m++; bones[j] = whole.BoneIx[k]; share[j] = deep[j] = 0; } double w = by * whole.Weight[k]; share[j] += w; deep[j] += w * whole.Z[k];
                    }
                }
            }
            float[] Spread(int[] at, float[] of, int wide) { var all = new float[wide * whole.Count]; for (int i = 0; i < at.Length; i++) for (int k = 0; k < wide; k++) all[wide * at[i] + k] = of[wide * i + k]; return all; }
            float[] Take(float[] all, int[] at, int wide) { var r = new float[wide * at.Length]; for (int i = 0; i < at.Length; i++) for (int k = 0; k < wide; k++) r[wide * i + k] = (float)v[at[i]].Of(all, wide, k); return r; }
            int[] Touched(int[] at) { var is_ = new bool[whole.Count]; foreach (int i in at) is_[i] = true; var r = new List<int>(); for (int i = 0; i < n; i++) if (is_[v[i].A] || is_[v[i].B] || is_[v[i].C]) r.Add(i); return r.ToArray(); }
            var every = new int[n]; for (int i = 0; i < n; i++) every[i] = i;
            l.Warps = whole.Warps.ConvertAll(w => new WarpUse { Channel = w.Channel, Dy = Take(w.Dy, every, 1) });
            l.Shapes = whole.Shapes.ConvertAll(s => { var at = Touched(s.At); return new ShapeUse { Channel = s.Channel, At = at, Dx = Take(Spread(s.At, s.Dx, 1), at, 1), Dy = Take(Spread(s.At, s.Dy, 1), at, 1) }; });
            l.Tucks = whole.Tucks.ConvertAll(s => { var at = Touched(s.At); return new TuckUse { Index = s.Index, At = at, Dx = Take(Spread(s.At, s.Dx, 1), at, 1), Dy = Take(Spread(s.At, s.Dy, 1), at, 1) }; });
            l.Forms = whole.Forms.ConvertAll(f => { var at = Touched(f.At); return new FormUse { Form = f.Form, Fill = f.Fill, At = at, Move = Array.ConvertAll(f.Move, m => m == null ? null : Take(Spread(f.At, m, 2), at, 2)) }; });
            return l;
        }

        /// <summary>Adds a strip of one colour on the inner side of every edge that a cut has made, where the picture is to be seen.
        /// An edge is one of those if only one triangle has it, while in the whole mesh there is cloth on both sides of it.</summary>
        static void DrawInk(Layer l, List<Spot3> v, List<int> tris, List<Spot3> into, List<int> to, List<float> off)
        {
            var whole = new Dictionary<long, int>(); void Count(Dictionary<long, int> d, int a, int b) { d.TryGetValue(Edge(a, b), out int k); d[Edge(a, b)] = k + 1; }
            for (int t = 0; t < l.Tris.Length; t += 3) for (int k = 0; k < 3; k++) Count(whole, l.Tris[t + k], l.Tris[t + (k + 1) % 3]);
            var now = new Dictionary<long, int>(); for (int t = 0; t < tris.Count; t += 3) for (int k = 0; k < 3; k++) Count(now, tris[t + k], tris[t + (k + 1) % 3]);
            double X(int i) => v[i].Of(l.Rest, 2); double Y(int i) => v[i].Of(l.Rest, 2, 1);
            var edges = new List<(int a, int b, double nx, double ny)>(); var lean = new Dictionary<int, (double x, double y)>();
            for (int t = 0; t < tris.Count; t += 3) for (int k = 0; k < 3; k++)
            {
                int a = tris[t + k], b = tris[t + (k + 1) % 3], c = tris[t + (k + 2) % 3]; if (now[Edge(a, b)] != 1) continue;
                var mid = Spot3.Mix(v[a], 0.5, v[b], 0.5); if (mid.W == 0 && !(whole.TryGetValue(Edge(mid.A, mid.B), out int sides) && sides > 1)) continue;
                double dx = X(b) - X(a), dy = Y(b) - Y(a), far = Math.Sqrt(dx * dx + dy * dy); if (far < 1e-6) continue; double nx = -dy / far, ny = dx / far; if (nx * (X(c) - X(a)) + ny * (Y(c) - Y(a)) < 0) { nx = -nx; ny = -ny; }
                edges.Add((a, b, nx, ny)); foreach (int i in new[] { a, b }) { lean.TryGetValue(i, out var o); lean[i] = (o.x + nx, o.y + ny); }
            }
            int rows = Math.Max(1, (int)Math.Ceiling(l.InkWide / 2));
            foreach (var (a, b, nx, ny) in edges)
            {
                (double x, double y) In(int i) { var s = lean[i]; double far = Math.Sqrt(s.x * s.x + s.y * s.y); if (far < 0.3) return (nx, ny); double by = 1 / Math.Max(0.5, (s.x * nx + s.y * ny) / far) / far; return (s.x * by, s.y * by); } // so that strips meet at a corner
                var ia = In(a); var ib = In(b); double ux = v[b].Of(l.Uv, 2) - v[a].Of(l.Uv, 2), uy = v[b].Of(l.Uv, 2, 1) - v[a].Of(l.Uv, 2, 1), dx = X(b) - X(a), dy = Y(b) - Y(a); int n = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(dx * dx + dy * dy) / 1.5));
                for (int r = 0; r < rows; r++)
                {
                    double near = l.InkWide * r / rows, far = l.InkWide * (r + 1) / rows, mid = (near + far) / 2; int from = -1;
                    for (int i = 0; i <= n; i++)
                    {
                        double s = (i + 0.5) / n; bool on = i < n && Solid(l, v[a].Of(l.Uv, 2) + s * ux + mid * (ia.x + s * (ib.x - ia.x)), v[a].Of(l.Uv, 2, 1) + s * uy + mid * (ia.y + s * (ib.y - ia.y)));
                        if (on && from < 0) from = i; if (on || from < 0) continue;
                        int first = into.Count; foreach (int e in new[] { from, i }) foreach (double w in new[] { near, far }) { double p = (double)e / n; into.Add(e == 0 ? v[a] : e == n ? v[b] : Spot3.Mix(v[a], 1 - p, v[b], p)); off.Add((float)(w * (ia.x + p * (ib.x - ia.x)))); off.Add((float)(w * (ia.y + p * (ib.y - ia.y)))); }
                        to.AddRange(new[] { first, first + 1, first + 2, first + 1, first + 3, first + 2 }); from = -1;
                    }
                }
            }
        }
    }
}
