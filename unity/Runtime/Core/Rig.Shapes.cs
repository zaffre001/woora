// Named shapes that push parts of the picture: keys on single vertices, or on a few points with a soft surrounding.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Woora
{
    /// <summary>What one shape does to one layer. Holds only the vertices that move: their numbers, and how far each goes at 1.</summary>
    public sealed class ShapeUse { public int Channel; public int[] At; public float[] Dx, Dy; }

    public sealed partial class Rig
    {
        public const int MaxShapePoints = 256; // the solve grows with the cube of their number
        public readonly List<string> Shapes = new List<string>();
        List<KeyValuePair<string, Node>> shapeNodes;

        void NameShapes(Node rig) // before BuildTargets: the names in rig["shapes"], which become channels
        {
            shapeNodes = rig["shapes"].Fields().ToList(); rig["shapes"].Done(); // every name was read, so this only finds one that is there twice
            foreach (var f in shapeNodes) if (Name(f.Key, f.Value)) Shapes.Add(f.Key);
        }
        void ReadShapes(Node rig) { foreach (var f in shapeNodes) if (Shapes.Contains(f.Key)) ReadShape(f.Key, f.Value); } // after it: what each one moves

        void ReadShape(string name, Node n)
        {
            var points = n["points"]; var single = n["vertices"]; var moves = new Dictionary<Layer, float[]>(); // dx, dy of every vertex
            float[] Of(Layer l) => moves.TryGetValue(l, out var m) ? m : moves[l] = new float[2 * l.Count];
            if (!points.Exists && !single.Exists) n.Error("points or vertices is required", "points: [[x, y, dx, dy], ...] with layers: [...], or vertices: { layer: [[x, y, dx, dy], ...] }");
            bool any = ReadPoints(n, points, Of) | ReadVertices(single, Of); n.Done();
            if (!any && Ok) n.Warn("shape moves nothing: every dx and dy is 0");
            foreach (var l in Layers)
            {
                if (!moves.TryGetValue(l, out var m)) continue;
                var at = Enumerable.Range(0, l.Count).Where(i => Math.Abs(m[2 * i]) + Math.Abs(m[2 * i + 1]) > 1e-4f).ToArray();
                if (at.Length > 0) l.Shapes.Add(new ShapeUse { Channel = Targets[name], At = at, Dx = at.Select(i => m[2 * i]).ToArray(), Dy = at.Select(i => m[2 * i + 1]).ToArray() });
            }
        }

        static float[] ReadMove(Node n)
        {
            if (!n.Exists) n.Error("a place and how far it moves [x, y, dx, dy] is required"); return n.Nums(4, "a place and how far it moves [x, y, dx, dy]");
        }
        Layer ShapeLayer(string name, Node at)
        {
            var l = Layers.Find(x => x.Name == name);
            if (l == null) at.Error(name == null ? "a layer name is required" : $"no layer named \"{name}\"", name == null ? null : Names.Hint(name, Layers.Select(x => x.Name))); return l;
        }
        static float Away(Layer l, int i, float x, float y) => MathF.Sqrt(Sq(l.Rest[2 * i] - x) + Sq(l.Rest[2 * i + 1] - y));
        static float Cell(Layer l) => l.Written ? Spacing(l) : Math.Max((l.W + 2f) / l.GridX, (l.H + 2f) / l.GridY);

        /// <summary>True if anything moves.</summary>
        bool ReadVertices(Node n, Func<Layer, float[]> of)
        {
            bool any = false; int entries = 0;
            foreach (var f in n.Fields())
            {
                var l = ShapeLayer(f.Key, f.Value); var taken = new Dictionary<int, string>(); var items = f.Value.Items(); entries++;
                if (l != null && l.Written && items.Count > 0 && items[0].IsNum) // every vertex in the order of the mesh
                {
                    var d = Flat(f.Value, "how far each vertex goes [dx, dy, dx, dy, ...]"); if (d == null) continue;
                    if (d.Length != 2 * l.Count) { f.Value.Error($"layer \"{l.Name}\" has {l.Count} vertices, which takes {2 * l.Count} numbers, got {d.Length}"); continue; }
                    var m = of(l); for (int i = 0; i < d.Length; i++) { m[i] += d[i]; any |= d[i] != 0; } continue;
                }
                if (items.Count == 0 && (f.Value.IsArr || !f.Value.Exists)) f.Value.Error("lists no vertex", "[[x, y, dx, dy], ...]");
                foreach (var item in items)
                {
                    var p = ReadMove(item); if (p == null || l == null || l.Filled == null) continue; // no mesh: the picture could not be read, which is an error already
                    if (l.Count == 0) { item.Error($"layer \"{l.Name}\" has no vertices: its picture is fully transparent"); continue; }
                    int i = 0; for (int k = 1; k < l.Count; k++) if (Away(l, k, p[0], p[1]) < Away(l, i, p[0], p[1])) i = k;
                    string where = $"({l.Rest[2 * i]:0.#}, {l.Rest[2 * i + 1]:0.#})";
                    if (Away(l, i, p[0], p[1]) > Cell(l)) item.Error($"layer \"{l.Name}\" has no vertex near ({p[0]:0.#}, {p[1]:0.#})", $"the nearest one is at {where}; view --show vertices --layers \"{l.Name}\" shows them");
                    else if (taken.TryGetValue(i, out var other)) item.Error($"this is the same vertex as {other}, at {where}", "put both moves in one entry, or give the layer a smaller mesh");
                    else { taken[i] = item.Path; var m = of(l); m[2 * i] += p[2]; m[2 * i + 1] += p[3]; any |= p[2] != 0 || p[3] != 0; }
                }
            }
            if (n.IsObj && entries == 0) n.Error("vertices is empty", "{ layer: [[x, y, dx, dy], ...] }");
            n.Done(); return any;
        }

        /// <summary>True if anything moves.</summary>
        bool ReadPoints(Node n, Node points, Func<Layer, float[]> of)
        {
            var names = n["layers"]; float radius = n["radius"].Num(0, 1, 4000);
            if (!points.Exists)
            {
                foreach (var k in new[] { "layers", "radius" }) if (n[k].Exists) n[k].Error($"{k} is only for points", "vertices names its own layers and moves single vertices");
                return false;
            }
            if (!names.Exists) names.Error("layers is required: the layers that the points move");
            var layers = new List<(Layer l, Node at)>(); var p = new List<float[]>(); var paths = new List<string>(); bool bad = false;
            foreach (var item in names.Items())
            {
                string s = item.Str(); if (s == null && item.Exists) continue; var l = ShapeLayer(s, item); if (l == null) continue;
                if (layers.Any(x => x.l == l)) item.Error($"layer \"{s}\" is listed twice"); else layers.Add((l, item));
            }
            if (names.IsArr && names.Items().Count == 0) names.Error("layers is empty");
            foreach (var item in points.Items())
            {
                var q = ReadMove(item); if (q == null) { bad = true; continue; }
                int same = p.FindIndex(o => Gap(o, q) < 0.5f); if (same >= 0) { item.Error($"this is the same place as {paths[same]}", "one point says where a place goes"); bad = true; }
                p.Add(q); paths.Add(item.Path);
            }
            if (points.IsArr && p.Count == 0 && !bad) points.Error("points is empty", "[[x, y, dx, dy], ...]");
            if (p.Count > MaxShapePoints) { points.Error($"{p.Count} points are too many", $"a shape takes up to {MaxShapePoints}; split it, the parts add up"); bad = true; }
            if (bad || p.Count == 0) return false;
            float most = p.Max(Size); if (most == 0) return false;
            if (radius == 0) radius = DefaultRadius(p, layers.Where(x => x.l.Count > 0).Select(x => Cell(x.l)).DefaultIfEmpty(0).Max());
            var field = Field.Solve(p, radius); var moving = p.Where(q => Size(q) > 0).ToList();
            if (field == null) { points.Error($"the points are too close to each other for a radius of {radius:0.#}", TooClose(p)); return false; }

            float far = 0, off = 0; int worst = 0; Layer coarse = null;
            foreach (var (l, at) in layers)
            {
                if (l.Count == 0) continue; // transparent or unreadable: said already
                var m = of(l); var d = new float[2 * l.Count]; bool reached = false;
                for (int i = 0; i < l.Count; i++)
                {
                    field.At(l.Rest[2 * i], l.Rest[2 * i + 1], out float dx, out float dy); d[2 * i] = dx; d[2 * i + 1] = dy; m[2 * i] += dx; m[2 * i + 1] += dy;
                    float size = MathF.Sqrt(dx * dx + dy * dy); far = Math.Max(far, size); reached |= size > 1e-4f;
                }
                if (!reached)
                {
                    float near = moving.Min(q => Enumerable.Range(0, l.Count).Min(i => Away(l, i, q[0], q[1])));
                    at.Warn($"the shape moves no part of layer \"{l.Name}\": its nearest vertex is {near:0.#}px from a point that moves, and the radius is {radius:0.#}px", near < Cell(l) ? "use a larger radius or give the layer a smaller mesh" : "check the points, use a larger radius, or leave the layer out");
                }
                else for (int k = 0; k < p.Count; k++) { float e = Misses(l, d, p[k]); if (e > off) { off = e; worst = k; coarse = l; } }
            }
            if (far > 1.5f * most + 1) points.Warn($"places between the points move up to {far:0.#}px, but no point moves more than {most:0.#}px", TooClose(p));
            if (off > 0.25f * most + 1) points.Warn($"the mesh of layer \"{coarse.Name}\" is too coarse for a radius of {radius:0.#}px: {paths[worst]} ends up {off:0.#}px off", Finer(coarse, radius));
            return true;
        }
        static float Gap(float[] a, float[] b) => MathF.Sqrt(Sq(a[0] - b[0]) + Sq(a[1] - b[1]));
        static float Size(float[] p) => MathF.Sqrt(Sq(p[2]) + Sq(p[3]));

        /// <summary>Wide enough that neighbouring points flow into each other, that a lone move does not fold the picture, and that the mesh can follow.</summary>
        static float DefaultRadius(List<float[]> p, float cell)
        {
            var gaps = p.Select(a => p.Where(b => b != a).Select(b => Gap(a, b)).DefaultIfEmpty(0).Min()).OrderBy(x => x).ToList();
            return Math.Min(4000, Math.Max(Math.Max(1, 5 * cell), Math.Max(2 * gaps[gaps.Count / 2], 4 * p.Max(Size)))); // the middle one, so that one point far away does not decide
        }
        static string TooClose(List<float[]> p)
        {
            float best = float.MaxValue; float[] u = p[0], v = p[0];
            for (int i = 0; i < p.Count; i++) for (int j = 0; j < i; j++) if (Gap(p[i], p[j]) < best) { best = Gap(p[i], p[j]); u = p[j]; v = p[i]; }
            return $"({u[0]:0.#}, {u[1]:0.#}) and ({v[0]:0.#}, {v[1]:0.#}) are only {best:0.#}px apart; use a radius near {Math.Max(1, 3 * best):0}, or move them apart";
        }

        /// <summary>How far the mesh moves a place inside it, given how far its vertices go.</summary>
        static bool Drawn(Layer l, float[] d, float x, float y, out float dx, out float dy)
        {
            for (int t = 0; t < l.Tris.Length; t += 3)
            {
                int a = l.Tris[t], b = l.Tris[t + 1], c = l.Tris[t + 2]; float ax = l.Rest[2 * a], ay = l.Rest[2 * a + 1], ux = l.Rest[2 * b] - ax, uy = l.Rest[2 * b + 1] - ay, vx = l.Rest[2 * c] - ax, vy = l.Rest[2 * c + 1] - ay;
                float area = ux * vy - uy * vx, p = ((x - ax) * vy - (y - ay) * vx) / area, q = (ux * (y - ay) - uy * (x - ax)) / area, r = 1 - p - q; if (p < -1e-4f || q < -1e-4f || r < -1e-4f) continue;
                dx = r * d[2 * a] + p * d[2 * b] + q * d[2 * c]; dy = r * d[2 * a + 1] + p * d[2 * b + 1] + q * d[2 * c + 1]; return true;
            }
            dx = dy = 0; return false;
        }

        /// <summary>
        /// A smooth movement of the plane that takes each point exactly where it should go and is nothing farther than the radius from all of them.
        /// It is a sum of round bumps, one on each point (Wendland's C2 function). It depends on the place alone, not on the layer or its mesh.
        /// </summary>
        sealed class Field
        {
            List<float[]> p; double radius; double[] x, y; // the height of each bump
            static double Bump(double q) { if (q >= 1) return 0; double u = 1 - q; u *= u; return u * u * (4 * q + 1); }
            double Bump(double px, double py, float[] o) { double dx = px - o[0], dy = py - o[1], d = dx * dx + dy * dy; return d >= radius * radius ? 0 : Bump(Math.Sqrt(d) / radius); }

            /// <summary>Null when the points are so close, for this radius, that the numbers would be noise.</summary>
            public static Field Solve(List<float[]> p, double radius)
            {
                int n = p.Count; var f = new Field { p = p, radius = radius, x = p.Select(q => (double)q[2]).ToArray(), y = p.Select(q => (double)q[3]).ToArray() };
                var L = new double[n, n]; // Cholesky: the bumps make a symmetric positive definite matrix
                for (int i = 0; i < n; i++)
                    for (int j = 0; j <= i; j++)
                    {
                        double s = f.Bump(p[i][0], p[i][1], p[j]); for (int k = 0; k < j; k++) s -= L[i, k] * L[j, k];
                        if (i > j) L[i, j] = s / L[j, j]; else if (s < 1e-10) return null; else L[i, i] = Math.Sqrt(s);
                    }
                foreach (var v in new[] { f.x, f.y })
                {
                    for (int i = 0; i < n; i++) { for (int k = 0; k < i; k++) v[i] -= L[i, k] * v[k]; v[i] /= L[i, i]; }
                    for (int i = n - 1; i >= 0; i--) { for (int k = i + 1; k < n; k++) v[i] -= L[k, i] * v[k]; v[i] /= L[i, i]; }
                }
                return f;
            }
            public void At(float px, float py, out float dx, out float dy)
            {
                double a = 0, b = 0; for (int i = 0; i < x.Length; i++) { double w = Bump(px, py, p[i]); if (w > 0) { a += w * x[i]; b += w * y[i]; } }
                dx = (float)a; dy = (float)b;
            }
        }
    }
}
