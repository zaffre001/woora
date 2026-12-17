// Openings: mouths and eyes that open and close between two lines. The lines bend and keep their thickness, what is between them is filled, and what is inside is uncovered, not squashed.
// An opening becomes a Form, so what runs every frame is the same.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Woora
{
    public sealed partial class Rig
    {
        /// <summary>A line from left to right, as a curve through its points. Places on it are called by their share u of the way across, so that lines of any length and number of points can be matched.</summary>
        sealed class Lip
        {
            const int N = 64; readonly float[] x = new float[N + 1], y = new float[N + 1];
            Lip() { }
            public Lip(List<float[]> p, Node n) { var c = new Curve(p, n); float a = p.Min(q => q[0]), b = p.Max(q => q[0]); for (int i = 0; i <= N; i++) { x[i] = i == N ? b : a + (b - a) * i / N; y[i] = c.At(x[i]); } }
            public static Lip Mix(params (Lip l, float w)[] of) { var o = new Lip(); foreach (var (l, w) in of) for (int i = 0; i <= N; i++) { o.x[i] += w * l.x[i]; o.y[i] += w * l.y[i]; } return o; }

            public void At(float u, out float px, out float py) { Part(u, out int i, out float f); px = x[i] + f * (x[i + 1] - x[i]); py = y[i] + f * (y[i + 1] - y[i]); }
            /// <summary>The direction along the line, of length 1.</summary>
            public void Along(float u, out float tx, out float ty)
            {
                Part(u, out int i, out float f); Slope(i, out float ax, out float ay); Slope(i + 1, out float bx, out float by);
                tx = ax + f * (bx - ax); ty = ay + f * (by - ay); float s = MathF.Sqrt(tx * tx + ty * ty); tx /= s; ty /= s;
            }
            void Slope(int i, out float sx, out float sy) { int a = Math.Max(0, i - 1), b = Math.Min(N, i + 1); sx = x[b] - x[a]; sy = y[b] - y[a]; float s = MathF.Sqrt(sx * sx + sy * sy); if (s > 0) { sx /= s; sy /= s; } else sx = 1; }
            static void Part(float u, out int i, out float f) { u = Math.Min(1, Math.Max(0, u)) * N; i = Math.Min(N - 1, (int)u); f = u - i; }

            /// <summary>The place on the line nearest to a point, and where the point is from there: across the line, and past its end along it.</summary>
            public void Foot(float px, float py, out float u, out float across, out float past)
            {
                float best = float.MaxValue; u = 0;
                for (int i = 0; i < N; i++)
                {
                    float dx = x[i + 1] - x[i], dy = y[i + 1] - y[i], d = dx * dx + dy * dy, f = d > 0 ? Math.Min(1, Math.Max(0, ((px - x[i]) * dx + (py - y[i]) * dy) / d)) : 0, gx = px - x[i] - f * dx, gy = py - y[i] - f * dy, g = gx * gx + gy * gy;
                    if (g < best) { best = g; u = (i + f) / N; }
                }
                At(u, out float qx, out float qy); Along(u, out float tx, out float ty); across = (py - qy) * tx - (px - qx) * ty; past = (px - qx) * tx + (py - qy) * ty;
            }
            /// <summary>The other way round: this far across and past the place u of this line.</summary>
            public void Place(float u, float across, float past, out float px, out float py) { At(u, out float qx, out float qy); Along(u, out float tx, out float ty); px = qx + past * tx - across * ty; py = qy + past * ty + across * tx; }
        }
        /// <summary>Both lines at one place of the grid.</summary>
        sealed class Gap2 { public Lip Up, Low; public float A, B; public Node At; }

        Lip ReadLip(Node n, string what)
        {
            if (!n.Exists) { n.Error($"{what} is required: [[x, y], ...] from left to right"); return null; }
            var p = n.Points(2); if (p.Count < 2) return null; if (p.Count > MaxShapePoints) { n.Error($"{p.Count} points are too many", $"a line takes up to {MaxShapePoints}"); return null; }
            for (int i = 1; i < p.Count; i++) if (p[i][0] - p[i - 1][0] < 0.01f) { n.Error("the points of a line must go from left to right", "a line has one y for each x; where an outline stands upright, lean it a little"); return null; }
            return new Lip(p, n);
        }

        void ReadOpening(string name, Node n)
        {
            if (!Name(name, n)) return; int errors = Issues.Count(i => i.Level == "error"); bool Failed() => Issues.Count(i => i.Level == "error") > errors;
            var form = new Form { Name = name, Opening = true }; int wide = ReadAxes(n, form, 2); var used = new HashSet<Layer>();
            Layer Part(string layer, Node at) { var l = ShapeLayer(layer, at); if (l != null && !used.Add(l)) { at.Error($"layer \"{layer}\" is there twice", "each layer has one part to play in an opening"); return null; } return l; }

            // what each layer is, and where its lines run in its own picture
            var lines = new List<(Layer l, Lip drawn, bool low, Node at)>(); var fills = new List<(Layer l, Lip up, Lip low, Node at)>(); var inside = new List<(Layer l, bool low, Node at)>();
            foreach (bool low in new[] { false, true }) { var part = n[low ? "lower" : "upper"]; foreach (var f in part.Fields()) { var l = Part(f.Key, f.Value); var d = ReadLip(f.Value, "where the line runs in the picture as drawn"); if (l != null && d != null) lines.Add((l, d, low, f.Value)); } part.Done(); }
            foreach (var f in n["fill"].Fields())
            {
                var l = Part(f.Key, f.Value); var up = ReadLip(f.Value["upper"], "upper, the top edge in the picture as drawn,"); var low = ReadLip(f.Value["lower"], "lower, the bottom edge in the picture as drawn,"); f.Value.Done(); if (l == null || up == null || low == null) continue;
                if (Crossed(up, low, out float at)) f.Value.Error($"the bottom edge is above the top edge near x {at:0}"); fills.Add((l, up, low, f.Value));
            }
            n["fill"].Done();
            foreach (var f in n["inside"].Fields())
            {
                var l = Part(f.Key, f.Value); string with = f.Value.Str("lower"); if (with != "upper" && with != "lower") f.Value.Error($"expected \"upper\" or \"lower\", got \"{with}\"", "the line that it goes along with: teeth of the upper jaw with upper, the tongue with lower"); if (l == null) continue;
                if (l.Clip < 0 || l.Outside || !fills.Any(x => x.l.Index == l.Clip)) f.Value.Error($"layer \"{l.Name}\" must be clipped by a layer of fill, or it would show outside", fills.Count > 0 ? $"add \"clip\": \"{fills[0].l.Name}\" to the layer" : "name the layer between the lines under fill"); else inside.Add((l, with == "lower", f.Value));
            }
            n["inside"].Done();
            if (lines.Count + fills.Count == 0 && !Failed()) n.Error("an opening needs layers: upper, lower or fill", "\"upper\": { \"lip line\": [[x, y], ...] }, where the points say where the line runs in that picture");

            // where the lines are at each value
            var keys = new List<Gap2>(); if (!n["keys"].Exists) n["keys"].Error("keys is required: where the two lines are at each value", "[{ \"at\": 0, \"upper\": [[x, y], ...], \"lower\": [[x, y], ...] }, ...]");
            foreach (var k in n["keys"].Items())
            {
                var at = ReadAt(k["at"], form, wide); var up = ReadLip(k["upper"], "upper"); var same = k["lower"].Exists ? null : up; var low = same ?? ReadLip(k["lower"], "lower"); k.Done(); if (at == null || up == null || low == null) continue; // one line alone is shut
                var key = new Gap2 { A = at[0], B = wide == 2 ? at[1] : 0, Up = up, Low = low, At = k }; var twin = keys.Find(o => o.A == key.A && o.B == key.B); if (twin != null) { k["at"].Error($"{twin.At.Path} is for the same values"); continue; }
                if (Crossed(up, low, out float x)) k.Error($"the lower line is above the upper one near x {x:0}", "let them meet where the opening is shut"); keys.Add(key); InRange(k["at"], at, form, wide);
            }
            n.Done(); var zero = keys.Find(k => k.A == 0 && k.B == 0);
            if (zero == null && n["keys"].IsArr && !Failed()) n["keys"].Error($"a key at {(wide == 2 ? "[0, 0]" : "0")} is required", "the others are told from it, also when the picture is drawn at another value");
            form.Stops = new[] { keys.Select(k => k.A).Append(0).Distinct().OrderBy(v => v).ToArray(), keys.Select(k => k.B).Append(0).Distinct().OrderBy(v => v).ToArray(), new[] { 0f } }; int cols = form.Stops[0].Length, rows = form.Stops[1].Length;
            if (cols * rows > MaxFormNodes) n["keys"].Error($"{cols} x {rows} looks are too many", $"an opening has up to {MaxFormNodes}, counting those that are put together from a row and a column"); if (Failed()) return;

            // every node of the grid: as written, or its column plus its row. Adding up the lines and not the vertices keeps the thickness in these too
            (Lip, Lip) Edge(int axis, float v)
            {
                var on = keys.Where(k => axis == 0 ? k.B == 0 : k.A == 0).OrderBy(k => axis == 0 ? k.A : k.B).ToList(); float Of(Gap2 k) => axis == 0 ? k.A : k.B; int i = on.FindLastIndex(k => Of(k) <= v);
                if (i < 0) return (on[0].Up, on[0].Low); if (i == on.Count - 1) return (on[i].Up, on[i].Low); float u = (v - Of(on[i])) / (Of(on[i + 1]) - Of(on[i])); return (Lip.Mix((on[i].Up, 1 - u), (on[i + 1].Up, u)), Lip.Mix((on[i].Low, 1 - u), (on[i + 1].Low, u)));
            }
            form.Nodes = new FormNode[cols * rows]; var nodes = new (Lip up, Lip low)[cols * rows];
            for (int r = 0; r < rows; r++) for (int c = 0; c < cols; c++)
                {
                    float a = form.Stops[0][c], b = form.Stops[1][r]; int at = c + r * cols; var k = keys.Find(q => q.A == a && q.B == b); form.Nodes[at] = k == null ? FormNode.Sum : FormNode.Written; if (k != null) { nodes[at] = (k.Up, k.Low); continue; }
                    var (xu, xl) = Edge(0, a); var (yu, yl) = Edge(1, b); nodes[at] = (Lip.Mix((xu, 1), (yu, 1), (zero.Up, -1)), Lip.Mix((xl, 1), (yl, 1), (zero.Low, -1)));
                    if (Crossed(nodes[at].up, nodes[at].low, out float x)) n["keys"].Warn($"at {form.By[0]} {a:0.##}, {form.By[1]} {b:0.##} the lower line is above the upper one near x {x:0}", "this look is the sum of its row and its column; write a key for it");
                }

            // between two looks every vertex goes straight, which thins a line that turns by a on the way to cos(a / 2) of its thickness. So where a line turns far, there are looks in between
            for (int axis = 0; axis < wide; axis++)
            {
                cols = form.Stops[0].Length; rows = form.Stops[1].Length; int n0 = axis == 0 ? cols : rows, n1 = axis == 0 ? rows : cols, w = cols; int Of(int i, int j) => axis == 0 ? i + j * w : j + i * w; var parts = new int[Math.Max(0, n0 - 1)];
                for (int i = 0; i + 1 < n0; i++) { float turn = 0; for (int j = 0; j < n1; j++) { var p = nodes[Of(i, j)]; var q = nodes[Of(i + 1, j)]; turn = Math.Max(turn, Math.Max(Turn(p.up, q.up), Turn(p.low, q.low))); } parts[i] = Math.Min(4, Math.Max(1, (int)MathF.Ceiling(turn / 20))); }
                while ((parts.Sum() + 1) * n1 > 4 * MaxFormNodes && parts.Max() > 1) for (int i = 0; i < parts.Length; i++) parts[i] = Math.Max(1, parts[i] - 1);
                int m0 = parts.Sum() + 1; if (m0 == n0) continue; var stops = new float[m0]; var to = new (Lip, Lip)[m0 * n1]; var kinds = new FormNode[m0 * n1]; int at = 0;
                for (int i = 0; i < n0; i++) for (int part = 0; part < (i + 1 < n0 ? parts[i] : 1); part++, at++)
                    {
                        float u = part == 0 ? 0 : part / (float)parts[i]; stops[at] = part == 0 ? form.Stops[axis][i] : form.Stops[axis][i] + u * (form.Stops[axis][i + 1] - form.Stops[axis][i]);
                        for (int j = 0; j < n1; j++) { int o = axis == 0 ? at + j * m0 : j + at * w; var p = nodes[Of(i, j)]; kinds[o] = part == 0 ? form.Nodes[Of(i, j)] : FormNode.Between; if (part == 0) { to[o] = p; continue; } var q = nodes[Of(i + 1, j)]; to[o] = (Lip.Mix((p.up, 1 - u), (q.up, u)), Lip.Mix((p.low, 1 - u), (q.low, u))); }
                    }
                form.Stops[axis] = stops; form.Nodes = kinds; nodes = to;
            }

            void Use(Layer l, Node at, Func<(Lip up, Lip low), float, float, (float x, float y)> place, bool fill = false)
            {
                var move = nodes.Select(g => { var d = new float[2 * l.Count]; for (int i = 0; i < l.Count; i++) { var q = place(g, l.Rest[2 * i], l.Rest[2 * i + 1]); d[2 * i] = q.x - l.Rest[2 * i]; d[2 * i + 1] = q.y - l.Rest[2 * i + 1]; } return d; }).ToArray(); if (l.Count == 0) return;
                l.Forms.Add(new FormUse { Form = form, At = Enumerable.Range(0, l.Count).ToArray(), Move = move, Fill = fill });
                // straight lines between vertices cut the curve short
                float off = 0; foreach (var (_, d, low, _) in lines.Where(x => x.l == l)) for (int j = 0; j <= 16; j++) for (int g = 0; g < nodes.Length; g++)
                    { d.At(j / 16f, out float x, out float y); if (!Drawn(l, move[g], x, y, out float dx, out float dy)) { if (g == 0 && j > 0 && j < 16) { at.Warn($"the line leaves the picture of layer \"{l.Name}\" near ({x:0}, {y:0})", "say where the line runs in the picture as drawn, not where it goes"); return; } continue; } var q = place(nodes[g], x, y); off = Math.Max(off, MathF.Sqrt(Sq(x + dx - q.x) + Sq(y + dy - q.y))); }
                if (off > 0.5f) at.Warn($"the mesh of layer \"{l.Name}\" is too coarse: the line ends up {off:0.#}px off", $"give the layer \"mesh\": {Math.Max(2, MathF.Floor(Cell(l) * 0.6f)):0}");
            }
            foreach (var (l, d, low, at) in lines) Use(l, at, (g, x, y) => { d.Foot(x, y, out float u, out float across, out float past); (low ? g.low : g.up).Place(u, across, past, out float px, out float py); return (px, py); });
            foreach (var (l, up, low, at) in fills) { float open = Widest(up, low); Use(l, at, (g, x, y) => Between(up, low, g.up, g.low, open > 0 ? Math.Min(1, Widest(g.up, g.low) / open) : 1, x, y), true); }
            var mid = fills.Count > 0 ? (fills[0].up, fills[0].low) : (zero.Up, zero.Low);
            foreach (var (l, low, at) in inside) Use(l, at, (g, x, y) => { (low ? mid.Item2 : mid.Item1).At(0.5f, out float ax, out float ay); (low ? g.low : g.up).At(0.5f, out float bx, out float by); return (x + bx - ax, y + by - ay); });

            // points to show: along one drawn line of each side
            var names = new List<string>(); var pts = new List<float[]>(); var goes = nodes.Select(_ => new List<float>()).ToArray();
            foreach (bool low in new[] { false, true })
            {
                var d = lines.Where(x => x.low == low).Select(x => x.drawn).FirstOrDefault() ?? (fills.Count > 0 ? low ? fills[0].low : fills[0].up : null); if (d == null) continue;
                for (int j = 0; j <= 4; j++) { d.At(j / 4f, out float x, out float y); names.Add((low ? "lower " : "upper ") + (j + 1)); pts.Add(new[] { x, y }); for (int g = 0; g < nodes.Length; g++) { (low ? nodes[g].low : nodes[g].up).At(j / 4f, out float px, out float py); goes[g].Add(px - x); goes[g].Add(py - y); } }
            }
            form.Index = Forms.Count; form.PointNames = names.ToArray(); form.Points = pts.ToArray(); form.PointMoves = goes.Select(g => g.ToArray()).ToArray(); Forms.Add(form);
        }

        static bool Crossed(Lip up, Lip low, out float x) { for (int j = 0; j <= 64; j++) { up.At(j / 64f, out x, out float a); low.At(j / 64f, out _, out float b); if (b < a - 0.25f) return true; } x = 0; return false; }

        /// <summary>How far the direction of a line changes at most from one look to another, in degrees.</summary>
        static float Turn(Lip a, Lip b) { float o = 0; for (int j = 0; j <= 64; j++) { a.Along(j / 64f, out float ax, out float ay); b.Along(j / 64f, out float bx, out float by); o = Math.Max(o, MathF.Abs(MathF.Atan2(ax * by - ay * bx, ax * bx + ay * by))); } return o * 180 / MathF.PI; }
        static float Widest(Lip up, Lip low) { float o = 0; for (int j = 0; j <= 64; j++) { up.At(j / 64f, out _, out float a); low.At(j / 64f, out _, out float b); o = Math.Max(o, b - a); } return o; }

        /// <summary>A place between two lines keeps its shares across and down. Outside of them it keeps its distance, less so as the opening shuts (edge, 1 to 0): shut, nothing looks out from under the lines.</summary>
        static (float x, float y) Between(Lip up, Lip low, Lip toUp, Lip toLow, float edge, float x, float y)
        {
            float u = 0.5f, v = 0.5f, ax = 0, ay = 0, bx = 0, by = 0; up.At(0, out float ul, out _); up.At(1, out float ur, out _); low.At(0, out float ll, out _); low.At(1, out float lr, out _);
            for (int i = 0; i < 8; i++) // the two lines need not begin at the same x
            {
                float l = ul + v * (ll - ul), r = ur + v * (lr - ur); u = Math.Min(1, Math.Max(0, (x - l) / (r - l))); up.At(u, out ax, out ay); low.At(u, out bx, out by); v = by - ay > 1e-3f ? Math.Min(1, Math.Max(0, (y - ay) / (by - ay))) : 0.5f;
            }
            toUp.At(u, out float cx, out float cy); toLow.At(u, out float dx, out float dy); return (cx + v * (dx - cx) + edge * (x - ax - v * (bx - ax)), cy + v * (dy - cy) + edge * (y - ay - v * (by - ay)));
        }
    }
}
