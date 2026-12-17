// Lattices: grids of handles laid over the picture. Layers bend with the one they are in, and a lattice bends with the one that it is in itself, so that small changes ride on large ones.
// How the handles move is a Form; the rest is done for every vertex when a frame is drawn.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Woora
{
    public sealed class Lattice
    {
        public string Name; public int Index; public float X, Y, W, H;
        /// <summary>Cells across and down. There is one handle more each way; handle number = column + row * (Cols + 1).</summary>
        public int Cols, Rows;
        /// <summary>The lattice that this one is in.</summary>
        public Lattice In;
        public Form Form; public FormUse Use;
    }

    public sealed partial class Rig
    {
        public const int MaxLatticeCells = 16;
        public readonly List<Lattice> Lattices = new List<Lattice>();

        void ReadLattices(Node all)
        {
            var read = new List<(Lattice g, Node n, string into)>(); var owner = new Dictionary<object, string>();
            foreach (var f in all.Fields()) { var g = ReadLattice(f.Key, f.Value, owner, out string into); if (g != null) read.Add((g, f.Value, into)); }
            all.Done();
            foreach (var (g, n, into) in read)
            {
                if (into == null) continue; g.In = Lattices.Find(x => x.Name == into);
                if (g.In == null) { n["in"].Error($"no lattice named \"{into}\"", Names.Hint(into, Lattices.Select(x => x.Name))); continue; }
                var up = g.In; for (int i = 0; i <= Lattices.Count && up != null && up != g; i++) up = up.In;
                if (up == g) { n["in"].Error("the lattices are in each other in a circle", "one of them must be the outermost, without in"); g.In = null; continue; }
                if (g.X < g.In.X - 1 || g.Y < g.In.Y - 1 || g.X + g.W > g.In.X + g.In.W + 1 || g.Y + g.H > g.In.Y + g.In.H + 1) n["box"].Warn($"the box reaches out of that of \"{into}\"", "beyond its edge a lattice moves everything as much as its edge, without bending it");
            }
            foreach (var (g, n, _) in read) if (!owner.ContainsValue(g.Name) && !Lattices.Any(x => x.In == g)) n.Warn("nothing is in this lattice", "list layers or bones, or put another lattice into it with in");
            // what hangs from a bone has gone along with it already
            Lattice Shared(Lattice g, int bone) { for (; bone >= 0; bone = Bones[bone].Parent) for (var o = Bones[bone].Lattice; o != null; o = o.In) for (var q = g; q != null; q = q.In) if (q == o) return o; return null; }
            foreach (var (g, n, _) in read)
            {
                foreach (var item in n["layers"].Items()) { var l = Layers.Find(x => x.Name == (item.V as string)); if (l == null || l.Lattice != g) continue; var o = Enumerable.Range(0, 4 * l.Count).Where(i => l.Weight[i] > 0).Select(i => Shared(g, l.BoneIx[i])).FirstOrDefault(x => x != null); if (o != null) item.Error($"layer \"{l.Name}\" hangs from a bone that the lattice \"{o.Name}\" moves, so it would move twice", "list the bone or the layer, not both"); }
                foreach (var b in Bones) if (b.Lattice == g && b.Parent >= 0 && Shared(g, b.Parent) is Lattice o) n["bones"].Error($"\"{b.Chain?.Name ?? b.Name}\" hangs from a bone that the lattice \"{o.Name}\" moves, so it would move twice", "list only the bone that it hangs from");
            }
            foreach (var b in Bones) for (var g = b.Lattice; g != null; g = g.In) if (g.Form.Late)
                    { var o = read.Find(x => x.g == b.Lattice); o.n["bones"].Error($"\"{g.Name}\" reads a swing, and a bone cannot follow that: how far a chain swings is known only after every bone has its place", "list the layers, or let a control move that lattice"); break; }
        }

        Lattice ReadLattice(string name, Node n, Dictionary<object, string> owner, out string into)
        {
            into = null; if (!Name(name, n)) return null; int errors = Issues.Count(i => i.Level == "error"); bool Failed() => Issues.Count(i => i.Level == "error") > errors;
            var form = new Form { Name = name }; int wide = ReadAxes(n, form); into = n["in"].Str();
            var box = n["box"].Nums(4, "[x, y, width, height]"); if (!n["box"].Exists) n["box"].Error("box is required: [x, y, width, height], the part of the picture that the lattice covers"); if (box != null && (box[2] < 1 || box[3] < 1)) n["box"].Error("width and height must be at least 1");
            var size = n["size"].Nums(2, "[cells across, cells down]") ?? new float[] { 4, 4 }; if (size.Any(v => v != MathF.Round(v) || v < 1 || v > MaxLatticeCells)) { n["size"].Error($"whole numbers from 1 to {MaxLatticeCells} are needed, got [{size[0]}, {size[1]}]"); size = new float[] { 1, 1 }; }
            var g = new Lattice { Name = name, Form = form, X = box?[0] ?? 0, Y = box?[1] ?? 0, W = box?[2] ?? 1, H = box?[3] ?? 1, Cols = (int)size[0], Rows = (int)size[1] }; int across = g.Cols + 1, count = across * (g.Rows + 1);

            var layers = new List<(Layer l, Node at)>(); var bones = new List<(int b, Node at)>(); ReadMoved(n, layers, bones); NotTwice(layers, bones, "lattice");
            foreach (var (l, at) in layers) if (!owner.TryAdd(l, name)) at.Error($"layer \"{l.Name}\" is in the lattice \"{owner[l]}\" already", $"put one lattice into the other: \"in\": \"{owner[l]}\""); else l.Lattice = g;
            foreach (var (b, at) in bones) if (!owner.TryAdd(Bones[b], name)) at.Error($"\"{Bones[b].Chain?.Name ?? Bones[b].Name}\" is in the lattice \"{owner[Bones[b]]}\" already", "put one lattice into the other with in"); else Bones[b].Lattice = g;

            // the looks: how far each handle goes
            bool mirror = n["mirror"].Bool(false); var keys = new List<(float a, float b, float[] d, Node at, bool mirrored)>(); if (!n["keys"].Exists) n["keys"].Error("keys is required: how the handles move", "[{ \"at\": 1, \"move\": { \"0,0\": [12, 0], \"*,4\": [0, 5] } }, ...]");
            foreach (var k in n["keys"].Items())
            {
                var at = ReadAt(k["at"], form, wide); var d = new float[2 * count]; if (!k["move"].Exists) k["move"].Error("move is required: { \"column,row\": [dx, dy] }");
                foreach (var m in k["move"].Fields())
                {
                    var q = m.Value.Nums(2, "a move [dx, dy]"); var part = m.Key.Split(','); int c = 0, r = 0; bool ok = part.Length == 2 && Handle(part[0], g.Cols, out c) & Handle(part[1], g.Rows, out r);
                    if (!ok) { m.Value.Error($"expected a handle \"column,row\" from \"0,0\" to \"{g.Cols},{g.Rows}\", got \"{m.Key}\"", "* is for all of them: \"2,*\" is a whole column"); continue; }
                    if (q != null) for (int i = 0; i < count; i++) if ((c < 0 || i % across == c) && (r < 0 || i / across == r)) { d[2 * i] += q[0]; d[2 * i + 1] += q[1]; }
                }
                k["move"].Done(); k.Done(); if (at == null) continue; float a = at[0], b = wide == 2 ? at[1] : 0;
                if (a == 0 && b == 0) { k["at"].Error("at 0 is the picture as drawn", "change the picture, or give a value other than 0"); continue; }
                int twin = keys.FindIndex(o => o.a == a && o.b == b); if (twin >= 0) { k["at"].Error($"{keys[twin].at.Path} is for the same values"); continue; }
                keys.Add((a, b, d, k, false)); InRange(k["at"], at, form, wide);
            }
            n.Done(); if (mirror) foreach (var k in keys.ToList()) if (k.a != 0 && !keys.Any(o => o.a == -k.a && o.b == k.b))
                    { var d = new float[2 * count]; for (int i = 0; i < count; i++) { int from = i - i % across + g.Cols - i % across; d[2 * i] = -k.d[2 * from]; d[2 * i + 1] = k.d[2 * from + 1]; } keys.Add((-k.a, k.b, d, k.at, true)); }
            form.Stops = new[] { keys.Select(k => k.a).Append(0).Distinct().OrderBy(v => v).ToArray(), keys.Select(k => k.b).Append(0).Distinct().OrderBy(v => v).ToArray() }; int cols = form.Stops[0].Length, rows = form.Stops[1].Length;
            if (cols * rows > MaxFormNodes) n["keys"].Error($"{cols} x {rows} looks are too many", $"a lattice has up to {MaxFormNodes}, counting those that are put together from a row and a column");
            if (Failed()) return null; if (keys.All(k => k.d.All(v => v == 0))) n["keys"].Warn("the lattice moves nothing: every dx and dy is 0");

            float[] Edge(int axis, float v)
            {
                var on = keys.Where(k => axis == 0 ? k.b == 0 : k.a == 0).Select(k => (at: axis == 0 ? k.a : k.b, k.d)).Append((at: 0f, d: new float[2 * count])).OrderBy(k => k.at).ToList(); int i = on.FindLastIndex(k => k.at <= v);
                if (i < 0) return on[0].d; if (i == on.Count - 1) return on[i].d; float u = (v - on[i].at) / (on[i + 1].at - on[i].at); return on[i].d.Zip(on[i + 1].d, (p, q) => p + u * (q - p)).ToArray();
            }
            form.Nodes = new FormNode[cols * rows]; var move = new float[cols * rows][];
            for (int r = 0; r < rows; r++) for (int c = 0; c < cols; c++)
                {
                    float a = form.Stops[0][c], b = form.Stops[1][r]; int at = c + r * cols; if (a == 0 && b == 0) continue; int k = keys.FindIndex(q => q.a == a && q.b == b);
                    form.Nodes[at] = k < 0 ? FormNode.Sum : keys[k].mirrored ? FormNode.Mirrored : FormNode.Written; move[at] = k >= 0 ? keys[k].d : Edge(0, a).Zip(Edge(1, b), (p, q) => p + q).ToArray();
                }
            form.Lattice = g; g.Use = new FormUse { Form = form, At = Enumerable.Range(0, count).ToArray(), Move = move };
            form.PointNames = Enumerable.Range(0, count).Select(i => $"{i % across},{i / across}").ToArray(); form.Points = Enumerable.Range(0, count).Select(i => new[] { g.X + g.W * (i % across) / g.Cols, g.Y + g.H * (i / across) / g.Rows }).ToArray(); form.PointMoves = move;
            form.Index = Forms.Count; Forms.Add(form); g.Index = Lattices.Count; Lattices.Add(g);

            foreach (var (l, at) in layers)
            {
                if (l.Count == 0) continue; float cell = Math.Min(g.W / g.Cols, g.H / g.Rows); if (Cell(l) > 0.75f * cell) at.Warn($"the mesh of layer \"{l.Name}\" is too coarse for this lattice: {Cell(l):0.#}px against cells of {cell:0.#}px", $"give the layer \"mesh\": {Math.Max(2, MathF.Floor(cell / 2)):0}, or the lattice fewer cells");
                int out_ = 0; for (int i = 0; i < l.Count; i++) if (l.Rest[2 * i] < g.X - 2 || l.Rest[2 * i] > g.X + g.W + 2 || l.Rest[2 * i + 1] < g.Y - 2 || l.Rest[2 * i + 1] > g.Y + g.H + 2) out_++;
                if (out_ == l.Count) at.Warn($"layer \"{l.Name}\" lies outside of the box, so it only moves as the edge does", "check box: it is in pixels of the picture, as at of a layer");
            }
            return g;
        }
        static bool Handle(string s, int last, out int i) { s = s.Trim(); i = -1; return s == "*" || int.TryParse(s, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out i) && i <= last; }
    }
}
