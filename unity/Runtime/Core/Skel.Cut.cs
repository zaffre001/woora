// Cutting layers while they play. A stroke goes through the mesh as it is bent now, its vertices are doubled along it, and what hangs on nothing any more falls off.
using System;
using System.Collections.Generic;

namespace Woora
{
    public sealed partial class Skel
    {
        /// <summary>What a layer is made of now. Never changed once it is made, so that undoing is going back to the one before.</summary>
        sealed class Slice { public List<Spot3> At; public List<int> Tris; public List<Bit> Bits = new List<Bit>(); public float[] Rest; /* of the whole layer it was cut from */ public Layer Held, HeldOf; }
        /// <summary>A piece that has come off, frozen in the bend it had: Rest is in canvas pixels, as it was then.</summary>
        sealed class Bit { public float[] Rest, Uv; public int[] Tris; public Fall Fall; }
        /// <summary>How a piece falls. Pieces that lie on one another and were cut by one stroke share one.</summary>
        sealed class Fall { public int Slot; public float Px, Py, X, Y, Vy, Angle, Spin, Long; public float[] Shape; /* its convex outline */ public bool Down, Still, Gone, Held; /* by a hand or a weld */ public float X0, Y0, X1, Y1; public Mat Now; /* where it is */ }

        const double Near = 0.5; // a stroke that passes a vertex this close goes through it
        const int MostCuts = 64; // that can be undone
        Rig whole; Dictionary<string, Slice> slices = new Dictionary<string, Slice>(); readonly List<Dictionary<string, Slice>> past = new List<Dictionary<string, Slice>>(); readonly List<Fall> falls = new List<Fall>();

        /// <summary>Goes up whenever the layers of Rig have other meshes: after a cut, after undoing one, and after Sweep. Rig is another object then.</summary>
        public int MeshVersion { get; private set; }
        /// <summary>The height at which pieces that fall come to lie, in canvas pixels. The lower edge of the canvas, unless the game says otherwise.</summary>
        public float Floor { get => floor ?? Rig.Height; set => floor = value; }
        float? floor;
        /// <summary>How many cuts Uncut can take back.</summary>
        public int Cuts => past.Count;

        /// <summary>Cuts a layer along a stroke: x, y pairs in canvas pixels, through the figure as it is now. What is clipped into the layer is cut along.
        /// A stroke that ends inside makes a slit, and strokes that meet cut through together. What comes off falls to Floor. Gives the number of pieces that came off.</summary>
        public int Cut(string layer, params float[] stroke) => Cut(new[] { layer }, stroke);
        /// <summary>Cuts several layers with one stroke, which Uncut takes back as one.</summary>
        public int Cut(IReadOnlyList<string> layers, params float[] stroke)
        {
            if (stroke == null || stroke.Length < 4 || stroke.Length % 2 != 0) throw new ArgumentException("a stroke needs at least two places: x, y, x, y"); foreach (float f in stroke) if (float.IsNaN(f) || float.IsInfinity(f)) throw new ArgumentException("a stroke is made of finite numbers");
            var which = new List<int>(); foreach (var name in layers) { int i = LayerAt(name); if (!which.Contains(i)) which.Add(i); }
            for (int k = 0; k < which.Count; k++) foreach (var o in Rig.Layers) if (o.Clip == which[k] && !o.Outside && !which.Contains(o.Index)) which.Add(o.Index);
            var line = Straighten(stroke); var next = new Dictionary<string, Slice>(slices); var made = new List<(int layer, Fall fall)>(); int off = 0; bool any = false;
            foreach (int i in which) { var s = CutLayer(i, line, made, ref off); if (s != null) { next[Rig.Layers[i].Name] = s; any = true; } }
            if (!any) return 0; if (past.Count == MostCuts) past.RemoveAt(0); past.Add(slices); slices = next; Slices(); return off;
        }
        int LayerAt(string name)
        {
            int i = Rig.Layers.FindIndex(l => l.Name == name); if (i >= 0) return i; var all = new List<string>(); foreach (var l in Rig.Layers) all.Add(l.Name); throw new ArgumentException($"no layer named \"{name}\". {Names.Hint(name ?? "", all)}");
        }

        /// <summary>Takes back the last cut, and what came off by it. False when there is none.</summary>
        public bool Uncut() { if (past.Count == 0) return false; slices = past[past.Count - 1]; past.RemoveAt(past.Count - 1); Slices(); return true; }

        /// <summary>Makes a layer whole again, or with null every layer. This cannot be undone, and the cuts before it cannot either.</summary>
        public void Mend(string layer = null)
        {
            if (layer != null) LayerAt(layer); past.Clear(); if (slices.Count == 0) return;
            slices = layer == null ? new Dictionary<string, Slice>() : new Dictionary<string, Slice>(slices); if (layer != null) slices.Remove(layer); Slices();
        }

        /// <summary>Whether what still holds on of a layer is seen at a place of the canvas now. Layers in front of it do not count. A layer without "cut" counts as solid wherever its mesh is.</summary>
        public bool Covers(string layer, float x, float y) => Covers(Rig.Layers[LayerAt(layer)], -1, (x, y));
        /// <summary>How far down some layers reach now, for each x of the canvas: the lowest y where one of them is seen, without pieces that have come off, unless they are welded on again. NaN where there is nothing. To tell how long hair is after a cut.</summary>
        public float[] Reach(IReadOnlyList<string> layers, params float[] xs)
        {
            var low = new float[xs.Length]; for (int i = 0; i < low.Length; i++) low[i] = float.NaN;
            foreach (var name in layers)
            {
                var l = Rig.Layers[LayerAt(name)]; var p = Vertices(l); int end = l.Count - l.Loose;
                for (int t = 0; t < l.Tris.Length; t += 3)
                {
                    int a = l.Tris[t], b = l.Tris[t + 1], c = l.Tris[t + 2]; if (a >= end && !joints.Exists(j => j.Piece != null && j.Piece.Slot == l.BoneIx[4 * a])) continue; float ax = p[2 * a], ay = p[2 * a + 1], bx = p[2 * b] - ax, by = p[2 * b + 1] - ay, cx = p[2 * c] - ax, cy = p[2 * c + 1] - ay, d = bx * cy - by * cx; if (Math.Abs(d) < 1e-6f) continue;
                    float bottom = ay + Math.Max(0, Math.Max(by, cy)), top = ay + Math.Min(0, Math.Min(by, cy)), left = ax + Math.Min(0, Math.Min(bx, cx)), right = ax + Math.Max(0, Math.Max(bx, cx));
                    for (int i = 0; i < xs.Length; i++)
                    {
                        float x = xs[i]; if (!(x >= left && x <= right) || bottom <= low[i]) continue;
                        for (float y = bottom; y >= top && !(y <= low[i]); y -= 1)
                        {
                            float v = ((x - ax) * cy - (y - ay) * cx) / d, w = (bx * (y - ay) - by * (x - ax)) / d; if (v < 0 || w < 0 || v + w > 1) continue;
                            var s = new Spot { A = a, B = b, C = c, Wa = 1 - v - w, Wb = v, Wc = w }; if (Woora.Rig.Solid(l, s.In(l.Uv, 0), s.In(l.Uv, 1))) { low[i] = y; break; }
                        }
                    }
                }
            }
            return low;
        }

        /// <summary>Takes away every piece that has come off, wherever it is now, but for those that were welded on again.</summary>
        public void Sweep() { if (Pieces == 0) return; foreach (var f in falls) f.Gone = !welds.Exists(w => w.Piece == f); Slices(); }
        /// <summary>How many pieces have come off and were neither swept away nor welded on again.</summary>
        public int Pieces { get { int n = falls.Count; foreach (var w in welds) if (w.Piece != null) n--; return n; } }

        /// <summary>Puts the layers into Rig as they have been cut.</summary>
        void Slices()
        {
            var was = Rig; var all = new List<Layer>(whole.Layers); falls.Clear(); int n = whole.Bones.Count; bool any = false;
            foreach (var s in slices)
            {
                int i = all.FindIndex(l => l.Name == s.Key); if (i < 0) continue; var w = all[i]; // an outfit that is gone took it along
                if (w.Rest != s.Value.Rest && !Same(w.Rest, s.Value.Rest)) continue; if (s.Value.HeldOf != w) { s.Value.Held = Woora.Rig.PartOf(w, s.Value.At, s.Value.Tris); s.Value.HeldOf = w; }
                any = true; all[i] = s.Value.Held; var bits = s.Value.Bits.FindAll(b => !b.Fall.Gone); if (bits.Count == 0) continue;
                var l = s.Value.Held.Copy(); int at = l.Count, t = l.Tris.Length, count = at, tris = t; foreach (var b in bits) { count += b.Rest.Length / 2; tris += b.Tris.Length; }
                l.Rest = Grown(l.Rest, 2 * count); l.Uv = Grown(l.Uv, 2 * count); l.Tris = Grown(l.Tris, tris); l.BoneIx = Grown(l.BoneIx, 4 * count); l.Weight = Grown(l.Weight, 4 * count); l.Z = Grown(l.Z, 4 * count); l.Loose = count - at; l.Count = count;
                foreach (var b in bits)
                {
                    if (!falls.Contains(b.Fall)) { b.Fall.Slot = n + falls.Count; falls.Add(b.Fall); }
                    b.Rest.CopyTo(l.Rest, 2 * at); b.Uv.CopyTo(l.Uv, 2 * at); foreach (int k in b.Tris) l.Tris[t++] = at + k; for (int k = 0; k < b.Rest.Length / 2; k++, at++) { l.BoneIx[4 * at] = b.Fall.Slot; l.Weight[4 * at] = 1; }
                }
                all[i] = l;
            }
            Rig = any ? whole.With(all) : whole; World = Grown(World, n + falls.Count); balls = Grown(balls, n + falls.Count); foreach (var f in falls) Place(f); // what a weld holds is put there by Refresh
            for (int i = 0; i < verts.Length; i++) if (was.Layers[i] != Rig.Layers[i]) { var l = Rig.Layers[i]; verts[i] = new float[2 * l.Count]; runs[i] = Runs(l); dirty[i] = true; }
            if (dents.Count > 0 || welds.Count > 0 || holdings.Count > 0 || joints.Count > 0) { Rebind(); if (joints.Count > 0) PlaceWelds(); } MeshVersion++;
        }
        static T[] Grown<T>(T[] a, int n) { var r = new T[n]; Array.Copy(a, r, Math.Min(n, a.Length)); return r; }
        static bool Same(float[] a, float[] b) { if (a.Length != b.Length) return false; for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false; return true; }

        // ---- the stroke ----

        /// <summary>Leaves out the places of a stroke that lie within half a pixel of the line between others.</summary>
        static List<(double x, double y)> Straighten(float[] p)
        {
            var keep = new List<(double, double)> { (p[0], p[1]) }; Part(0, p.Length / 2 - 1); return keep;
            void Part(int a, int b)
            {
                double ax = p[2 * a], ay = p[2 * a + 1], dx = p[2 * b] - ax, dy = p[2 * b + 1] - ay, q = dx * dx + dy * dy, worst = Near; int at = -1;
                for (int i = a + 1; i < b; i++) { double x = p[2 * i] - ax, y = p[2 * i + 1] - ay, t = q == 0 ? 0 : Math.Min(1, Math.Max(0, (x * dx + y * dy) / q)), ex = x - t * dx, ey = y - t * dy, d = Math.Sqrt(ex * ex + ey * ey); if (d > worst) { worst = d; at = i; } }
                if (at >= 0) { Part(a, at); Part(at, b); } else keep.Add((p[2 * b], p[2 * b + 1]));
            }
        }

        /// <summary>The triangles of a layer as they are bent now, while a stroke goes through them.</summary>
        sealed class Soup
        {
            public readonly List<double> X = new List<double>(), Y = new List<double>(); public readonly List<Spot3> At = new List<Spot3>(); public readonly List<int> T = new List<int>(); public readonly HashSet<long> Cut = new HashSet<long>();
            public static long Edge(int a, int b) => a < b ? (long)a << 32 | (uint)b : (long)b << 32 | (uint)a;
            int Add(double x, double y, Spot3 s) { X.Add(x); Y.Add(y); At.Add(s); return At.Count - 1; }
            bool Close(int v, double x, double y) { double dx = X[v] - x, dy = Y[v] - y; return dx * dx + dy * dy <= Near * Near; }

            /// <summary>Puts a vertex on an edge, in every triangle that has it.</summary>
            void Split(int u, int v, double t)
            {
                int w = Add(X[u] + t * (X[v] - X[u]), Y[u] + t * (Y[v] - Y[u]), Spot3.Mix(At[u], 1 - t, At[v], t)); if (Cut.Remove(Edge(u, v))) { Cut.Add(Edge(u, w)); Cut.Add(Edge(w, v)); }
                for (int i = 0, n = T.Count; i < n; i += 3)
                {
                    int a = -1, b = -1; for (int k = i; k < i + 3; k++) if (T[k] == u) a = k; else if (T[k] == v) b = k; if (a < 0 || b < 0) continue;
                    for (int k = i; k < i + 3; k++) T.Add(k == a ? w : T[k]); T[b] = w;
                }
            }

            /// <summary>Makes a place a vertex of every triangle that it lies in: several, where the layer is folded.</summary>
            public void Put(double x, double y)
            {
                for (int i = 0; i < T.Count; i += 3)
                {
                    int a = T[i], b = T[i + 1], c = T[i + 2]; if (Close(a, x, y) || Close(b, x, y) || Close(c, x, y)) continue;
                    double area = (X[b] - X[a]) * (Y[c] - Y[a]) - (Y[b] - Y[a]) * (X[c] - X[a]); if (Math.Abs(area) < 1e-9) continue;
                    double wb = ((x - X[a]) * (Y[c] - Y[a]) - (y - Y[a]) * (X[c] - X[a])) / area, wc = ((X[b] - X[a]) * (y - Y[a]) - (Y[b] - Y[a]) * (x - X[a])) / area, wa = 1 - wb - wc; if (wa < 0 || wb < 0 || wc < 0) continue;
                    bool on = false; for (int k = 0; k < 3 && !on; k++) // nearly on an edge, or all three would be thin
                    {
                        int u = T[i + k], v = T[i + (k + 1) % 3]; double dx = X[v] - X[u], dy = Y[v] - Y[u], q = dx * dx + dy * dy, t = ((x - X[u]) * dx + (y - Y[u]) * dy) / q, ex = x - X[u] - t * dx, ey = y - Y[u] - t * dy;
                        if (ex * ex + ey * ey < Near * Near / 4 && t > 0 && t < 1) { Split(u, v, t); on = true; }
                    }
                    if (on) continue; int w = Add(x, y, Spot3.Mix(At[a], wa, At[b], wb, At[c], wc)); T[i + 2] = w; T.Add(b); T.Add(c); T.Add(w); T.Add(c); T.Add(a); T.Add(w);
                }
            }

            /// <summary>Lays a line between two places along edges, which it makes where there are none, and marks them as cut.</summary>
            public void Draw(double ax, double ay, double bx, double by)
            {
                double dx = bx - ax, dy = by - ay, far = Math.Sqrt(dx * dx + dy * dy); if (far < 1e-6) return; dx /= far; dy /= far;
                double D(int v) => (X[v] - ax) * dy - (Y[v] - ay) * dx; double S(int v) => (X[v] - ax) * dx + (Y[v] - ay) * dy; bool On(int v) { double s = S(v); return Math.Abs(D(v)) <= Near && s >= -Near && s <= far + Near; }
                for (int i = 0; i < T.Count; i += 3)
                {
                    for (int k = 0; k < 3; k++)
                    {
                        int u = T[i + k], v = T[i + (k + 1) % 3]; double du = D(u), dv = D(v); if (du > 0 == dv > 0 || On(u) || On(v)) continue;
                        double t = du / (du - dv), s = S(u) + t * (S(v) - S(u)); if (s < 0 || s > far) continue; Split(u, v, t); k = -1; // and look at what is left of this triangle
                    }
                }
                for (int i = 0; i < T.Count; i += 3) for (int k = 0; k < 3; k++) { int u = T[i + k], v = T[i + (k + 1) % 3]; if (On(u) && On(v)) Cut.Add(Edge(u, v)); }
            }

            /// <summary>For each triangle the number of its part, counting parts that share a vertex as one.</summary>
            public static int[] Parts(List<int> t, int vertices, out int count)
            {
                var up = new int[vertices]; for (int i = 0; i < vertices; i++) up[i] = i; int Top(int i) { while (up[i] != i) i = up[i] = up[up[i]]; return i; }
                for (int i = 0; i < t.Count; i += 3) { up[Top(t[i + 1])] = Top(t[i]); up[Top(t[i + 2])] = Top(t[i]); }
                var number = new Dictionary<int, int>(); var of = new int[t.Count / 3]; for (int i = 0; i < of.Length; i++) { int r = Top(t[3 * i]); if (!number.TryGetValue(r, out int k)) number[r] = k = number.Count; of[i] = k; }
                count = number.Count; return of;
            }

            /// <summary>Gives each side of a cut vertices of its own. Where a cut ends inside, both sides still meet.</summary>
            public void Open()
            {
                var ends = new Dictionary<int, List<int>>(); foreach (long e in Cut) { ends[(int)(e >> 32)] = new List<int>(); ends[(int)e] = new List<int>(); }
                for (int i = 0; i < T.Count; i++) if (ends.TryGetValue(T[i], out var l)) l.Add(i); var to = T.ToArray();
                foreach (var p in ends)
                {
                    int v = p.Key; var around = p.Value; var group = new int[around.Count]; int groups = 0; var todo = new Stack<int>();
                    for (int s = 0; s < group.Length; s++)
                    {
                        if (group[s] != 0) continue; group[s] = ++groups; todo.Push(s); int now = groups == 1 ? v : Add(X[v], Y[v], At[v]);
                        while (todo.Count > 0)
                        {
                            int i = todo.Pop(), tri = around[i] / 3 * 3; to[around[i]] = now;
                            for (int k = tri; k < tri + 3; k++) { int o = T[k]; if (o == v || Cut.Contains(Edge(v, o))) continue; for (int j = 0; j < group.Length; j++) { int q = around[j] / 3 * 3; if (group[j] == 0 && (T[q] == o || T[q + 1] == o || T[q + 2] == o)) { group[j] = groups; todo.Push(j); } } }
                        }
                    }
                }
                T.Clear(); T.AddRange(to);
            }
        }

        /// <summary>What a stroke makes of a layer, or null if it does not touch it.</summary>
        Slice CutLayer(int index, List<(double x, double y)> line, List<(int layer, Fall fall)> made, ref int off)
        {
            var w = whole.Layers[index]; var now = Rig.Layers[index]; if (w.Count == 0) return null; slices.TryGetValue(w.Name, out var was); if (now == w) was = null;
            var soup = new Soup(); if (was != null) { soup.At.AddRange(was.At); soup.T.AddRange(was.Tris); } else { for (int i = 0; i < w.Count; i++) soup.At.Add(Spot3.At(i)); soup.T.AddRange(w.Tris); }
            var p = Vertices(now); for (int i = 0; i < soup.At.Count; i++) { soup.X.Add(p[2 * i]); soup.Y.Add(p[2 * i + 1]); }
            foreach (var (x, y) in line) soup.Put(x, y); for (int i = 1; i < line.Count; i++) soup.Draw(line[i - 1].x, line[i - 1].y, line[i].x, line[i].y);
            if (soup.Cut.Count == 0) return null;
            var before = Soup.Parts(soup.T, soup.At.Count, out int olds); soup.Open(); var parts = Soup.Parts(soup.T, soup.At.Count, out int count);
            var at = new List<int>[count]; var from = new int[count]; for (int i = 0; i < count; i++) at[i] = new List<int>(); for (int i = 0; i < parts.Length; i++) { from[parts[i]] = before[i]; for (int k = 0; k < 3; k++) at[parts[i]].Add(soup.T[3 * i + k]); }
            // of the parts that one has become, one stays: the one nearest the root
            var hangs = new float[w.Count]; if (w.CutRoot == null) for (int i = 0; i < w.Count; i++) for (int k = 4 * i; k < 4 * i + 4; k++) if (w.Weight[k] > 0) { int up = 0; for (int b = whole.Bones[w.BoneIx[k]].Parent; b >= 0; b = whole.Bones[b].Parent) up++; hangs[i] += w.Weight[k] * up; }
            var keep = new int[olds]; var best = new double[olds]; var size = new double[count]; for (int i = 0; i < olds; i++) keep[i] = -1; var pieces = new int[olds];
            for (int i = 0; i < count; i++)
            {
                double far = double.MaxValue; foreach (int v in at[i]) if (w.CutRoot == null) far = Math.Min(far, soup.At[v].Of(hangs));
                for (int t = 0; t < at[i].Count; t += 3)
                {
                    double ax = Of(0, 0), ay = Of(0, 1), bx = Of(1, 0), by = Of(1, 1), cx = Of(2, 0), cy = Of(2, 1); size[i] += Math.Abs((bx - ax) * (cy - ay) - (by - ay) * (cx - ax)) / 2; double Of(int k, int o) => soup.At[at[i][t + k]].Of(w.Rest, 2, o);
                    if (w.CutRoot != null) far = Math.Min(far, Away(w.CutRoot[0], w.CutRoot[1], ax, ay, bx, by, cx, cy));
                }
                int g = from[i]; pieces[g]++; double slack = w.CutRoot == null ? 0.25 : 1e-6; // hangs about as low: the larger one
                if (keep[g] < 0 || far < best[g] - slack || far < best[g] + slack && size[i] > size[keep[g]]) { keep[g] = i; best[g] = far; }
            }
            var s = new Slice { At = new List<Spot3>(), Tris = new List<int>(), Rest = w.Rest }; if (was != null) s.Bits.AddRange(was.Bits); var held = new List<int>();
            for (int i = 0; i < count; i++)
            {
                if (keep[from[i]] == i) { held.AddRange(at[i]); continue; }
                if (size[i] < 1) continue; var v = new List<Spot3>(); var t = new List<int>(); Gather(at[i], v, t); // less is a crumb
                var piece = Woora.Rig.PartOf(w, v, t); var rest = new float[2 * piece.Count]; Skin(piece, Before(piece, rest), rest, Runs(piece)); var shape = Woora.Rig.Seen(w, v, t, rest); if (shape == null) continue; // nothing but empty picture
                var fall = FallOf(shape, w.Clip, made, out bool fresh); if (fresh) { made.Add((index, fall)); off++; }
                s.Bits.Add(new Bit { Rest = rest, Uv = piece.Uv, Tris = piece.Tris, Fall = fall });
            }
            Gather(held, s.At, s.Tris); return s;

            void Gather(List<int> tris, List<Spot3> v, List<int> t)
            {
                var order = new List<int>(new HashSet<int>(tris)); order.Sort(); var number = new Dictionary<int, int>(); foreach (int i in order) { number[i] = v.Count; v.Add(soup.At[i]); } foreach (int i in tris) t.Add(number[i]);
            }
        }
        /// <summary>How far a place is from a triangle: 0 inside.</summary>
        static double Away(double x, double y, double ax, double ay, double bx, double by, double cx, double cy)
        {
            double Side(double px, double py, double qx, double qy) => (qx - px) * (y - py) - (qy - py) * (x - px); double p = Side(ax, ay, bx, by), q = Side(bx, by, cx, cy), r = Side(cx, cy, ax, ay); if (p >= 0 && q >= 0 && r >= 0 || p <= 0 && q <= 0 && r <= 0) return 0;
            double To(double px, double py, double qx, double qy) { double dx = qx - px, dy = qy - py, l = dx * dx + dy * dy, t = l == 0 ? 0 : Math.Min(1, Math.Max(0, ((x - px) * dx + (y - py) * dy) / l)), ex = x - px - t * dx, ey = y - py - t * dy; return Math.Sqrt(ex * ex + ey * ey); }
            return Math.Min(To(ax, ay, bx, by), Math.Min(To(bx, by, cx, cy), To(cx, cy, ax, ay)));
        }

        // ---- falling ----

        static Fall FallOf(float[] p, int onto, List<(int layer, Fall fall)> made, out bool fresh)
        {
            float x0 = float.MaxValue, y0 = x0, x1 = float.MinValue, y1 = x1; double mx = 0, my = 0; int n = p.Length / 2; for (int i = 0; i < n; i++) { float x = p[2 * i], y = p[2 * i + 1]; x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y); mx += x; my += y; }
            mx /= n; my /= n; fresh = false; foreach (var (layer, f) in made) if (layer == onto && mx >= f.X0 && mx <= f.X1 && my >= f.Y0 && my <= f.Y1) return f;
            double xx = 0, xy = 0, yy = 0; for (int i = 0; i < n; i++) { double dx = p[2 * i] - mx, dy = p[2 * i + 1] - my; xx += dx * dx; xy += dx * dy; yy += dy * dy; }
            double r = mx * 0.137 + my * 0.071; r -= Math.Floor(r); fresh = true; // as if by chance, and the same every time
            return new Fall { Px = (float)mx, Py = (float)my, Spin = (float)(r - 0.5) * 3, Long = (float)(0.5 * Math.Atan2(2 * xy, xx - yy)), Shape = p, X0 = x0, Y0 = y0, X1 = x1, Y1 = y1 };
        }

        void StepFalls(float dt)
        {
            foreach (var f in falls)
            {
                if (f.Still || f.Held) continue;
                for (float left = Math.Min(dt, 0.25f); left > 0; left -= Step)
                {
                    float t = Math.Min(left, Step);
                    if (!f.Down) { f.Vy += t * (1.6f * Rig.Height - 1.2f * f.Vy); f.Y += t * f.Vy; f.Angle += t * f.Spin; }
                    else { float to = MathF.PI * MathF.Round((f.Angle + f.Long) / MathF.PI) - f.Long, by = to - f.Angle; f.Angle += by * Math.Min(1, 10 * t); if (Math.Abs(by) < 0.002f) f.Still = true; } // lies down along its length
                    float s = MathF.Sin(f.Angle), c = MathF.Cos(f.Angle), low = float.MinValue; for (int i = 0; i < f.Shape.Length; i += 2) low = Math.Max(low, s * (f.Shape[i] - f.Px) + c * (f.Shape[i + 1] - f.Py));
                    float over = f.Py + f.Y + low - Floor; if (f.Down || over > 0) { f.Y -= over; f.Vy = 0; f.Down = true; } if (f.Still) break;
                }
                Place(f);
            }
        }
        void Place(Fall f)
        {
            float s = MathF.Sin(f.Angle), c = MathF.Cos(f.Angle); World[f.Slot] = f.Now = new Mat { A = c, B = s, C = -s, D = c, Tx = f.Px + f.X - c * f.Px + s * f.Py, Ty = f.Py + f.Y - s * f.Px - c * f.Py };
        }
    }
}
