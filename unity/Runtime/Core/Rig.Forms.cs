// Forms: what the picture looks like at chosen values of one to three controls, or of how far a chain swings. Between those values the picture goes from one look to the next.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Woora
{
    /// <summary>Looks on a grid: columns are the stops of the first control or channel, rows those of the second, and with a third there is such a sheet for each of its stops. One of the nodes is 0, the picture as drawn.</summary>
    public sealed class Form
    {
        public string Name; public int Index;
        /// <summary>It comes from openings: Points and Move lead from each picture to the lines of the opening, also at 0.</summary>
        public bool Opening;
        /// <summary>The lattice whose handles it moves, or null.</summary>
        public Lattice Lattice;
        /// <summary>The one to three controls or channels that choose the look, as names and as numbers of Rig.Targets. A chain that is read by how far it swings is called "swing" and its name.</summary>
        public string[] By; internal int[] Target;
        /// <summary>For each of By the chain whose swing is read, or null. Late: there is one, so the look is known only after the bones are posed.</summary>
        public Chain[] Swings; internal bool Late;
        /// <summary>Null when the look follows at once.</summary>
        public FormSpring Spring;
        /// <summary>The values that have a look of their own, rising, with 0 among them. Always three lists; those without a control are just 0.</summary>
        public float[][] Stops;
        public int Count => Stops[0].Length * Stops[1].Length * Stops[2].Length;
        /// <summary>The value of one of By at a node.</summary>
        public float At(int node, int axis) { int cols = Stops[0].Length, rows = Stops[1].Length; return Stops[axis][axis == 0 ? node % cols : axis == 1 ? node / cols % rows : node / cols / rows]; }
        /// <summary>For each node, column + columns * (row + rows * sheet): written in the rig, mirrored from there, or put together from others.</summary>
        public FormNode[] Nodes;
        public string[] PointNames; public float[][] Points;
        /// <summary>How far each point goes at each node, as x, y pairs.</summary>
        public float[][] PointMoves;
        public readonly List<int> Bones = new List<int>();
        /// <summary>Channels of layers that it adds to, and how much at each node. Null at 0.</summary>
        public int[] Sets = new int[0]; public float[][] SetTo;
    }
    public enum FormNode { Rest, Written, Mirrored, Sum, /** Half way between others, where the lines of an opening turn too far for straight moves. */ Between }
    /// <summary>Lets the place on the grid lag behind its values and overshoot.</summary>
    public sealed class FormSpring { public float Freq, Damping; }

    /// <summary>What one form does to one layer or bone: the numbers of the vertices that move, and how far each goes (x, y pairs) at every node. Null where nothing moves.</summary>
    public sealed class FormUse { public Form Form; public int[] At; public float[][] Move; /** Lies between the two lines of an opening, so it has no height left when that is shut. */ public bool Fill; }

    public sealed partial class Rig
    {
        public const int MaxFormNodes = 81, MaxFormNodes3 = 343; // the second with three controls
        public readonly List<Form> Forms = new List<Form>();

        sealed class FormKey { public float A, B, C; public bool Zero => A == 0 && B == 0 && C == 0; public float Of(int axis) => axis == 0 ? A : axis == 1 ? B : C; public bool Same(FormKey o) => A == o.A && B == o.B && C == o.C; public void Put(float[] at) { A = at[0]; B = at.Length > 1 ? at[1] : 0; C = at.Length > 2 ? at[2] : 0; }  public Node At; public List<float[]> Points; public float[][] Moves; public bool Mirrored; public Dictionary<Layer, float[]> Table; public Dictionary<int, float> Set; }

        void ReadForm(string name, Node n)
        {
            if (!Name(name, n)) return; int errors = Issues.Count(i => i.Level == "error");
            var form = new Form { Name = name }; int wide = ReadAxes(n, form);
            if (form.Late && n["bones"].Exists) n["bones"].Error("a form that reads a swing cannot move bones: how far a chain swings is known only after every bone has its place", "list the layers instead, or move the bones with a form of their own that reads a control");

            if (n["keys"].IsArr && n["keys"].Items().Any(k => k["vertices"].Exists || k["set"].Exists)) { ReadTable(n, form, wide, errors); return; }

            // what moves
            var layers = new List<(Layer l, Node at)>(); var bones = new List<(int b, Node at)>();
            ReadMoved(n, layers, bones);
            if (!n["layers"].Exists && !n["bones"].Exists) n["layers"].Error("layers is required: the layers that change", "bones: [...] also carries the bones and chains that hang there");
            else if (layers.Count + bones.Count == 0 && n["layers"].Items().Count + n["bones"].Items().Count == 0) n["layers"].Error("layers is empty");
            NotTwice(layers, bones, "form");

            // the places, each with a name
            var places = n["points"]; var names = new List<string>(); var p = new List<float[]>();
            if (!places.Exists) places.Error("points is required: places of the picture with a name", "\"points\": { \"chin\": [841, 587] }");
            foreach (var f in places.Fields())
            {
                var q = f.Value.Nums(2, "a point [x, y]"); if (q == null) { if (!f.Value.Exists) f.Value.Error("a point [x, y] is required"); q = new[] { 1e7f + 1e4f * p.Count, 0 }; }
                int same = p.FindIndex(o => Gap(o, q) < 0.5f); if (same >= 0) f.Value.Error($"this is the same place as points.{names[same]}", "one point says where a place goes"); names.Add(f.Key); p.Add(q);
            }
            if (places.IsObj && p.Count == 0) places.Error("points is empty", "{ name: [x, y] }");
            if (p.Count > MaxShapePoints) places.Error($"{p.Count} points are too many", $"a form takes up to {MaxShapePoints}; split it, the parts add up");
            places.Done(); float radius = n["radius"].Num(0, 1, 4000); bool mirror = n["mirror"].Exists; float line = n["mirror"].Num(0);

            // the looks
            var keys = new List<FormKey>(); if (!n["keys"].Exists) n["keys"].Error("keys is required: the looks", "[{ \"at\": [12, 0], \"move\": { \"chin\": [8, 0] } }, ...]"); else if (n["keys"].IsArr && n["keys"].Items().Count == 0) n["keys"].Error("keys is empty");
            foreach (var k in n["keys"].Items())
            {
                var at = k["at"]; var a = ReadAt(at, form, wide);
                var key = new FormKey { At = k, Points = p.Select(q => new[] { q[0], q[1], 0f, 0f }).ToList() };
                if (!k["move"].Exists) k["move"].Error("move is required: { point: [dx, dy] }");
                foreach (var m in k["move"].Fields())
                {
                    int i = names.IndexOf(m.Key); if (i < 0) { m.Value.Error($"no point named \"{m.Key}\"", Names.Hint(m.Key, names)); continue; }
                    var d = m.Value.Nums(2, "how far it moves [dx, dy]"); if (d == null) { if (!m.Value.Exists) m.Value.Error("how far it moves [dx, dy] is required"); continue; } key.Points[i][2] = d[0]; key.Points[i][3] = d[1];
                }
                k["move"].Done(); k.Done(); if (a == null) continue; key.Put(a);
                if (key.Zero) { at.Error("at 0 is the picture as drawn", "change the picture, or give a value other than 0"); continue; }
                var twin = keys.Find(key.Same); if (twin != null) { at.Error($"{twin.At.Path} is for the same values"); continue; } keys.Add(key); InRange(at, a, form, wide);
            }
            n.Done(); if (mirror) foreach (var k in keys.ToList()) if (k.A != 0 && !keys.Any(o => o.A == -k.A && o.B == k.B && o.C == k.C)) keys.Add(new FormKey { A = -k.A, B = k.B, C = k.C, At = k.At, Points = k.Points, Mirrored = true });
            Lay(form, keys, n["keys"], "a form");
            if (Issues.Count(i => i.Level == "error") > errors || keys.Count == 0) return;

            // how far every vertex and pivot goes in each written look
            float Most(int i) => keys.Max(k => Size(k.Points[i])); var biggest = p.Select((q, i) => new[] { q[0], q[1], Most(i), 0 }).ToList(); float most = biggest.Max(Size);
            if (most == 0) { n["keys"].Warn("the form moves nothing: every dx and dy is 0"); return; }
            if (radius == 0) radius = DefaultRadius(biggest, layers.Where(x => x.l.Count > 0).Select(x => Cell(x.l)).DefaultIfEmpty(0).Max());
            var sets = layers.Select(x => x.l.Rest ?? new float[0]).Concat(bones.Select(x => new[] { Bones[x.b].X, Bones[x.b].Y })).Append(p.SelectMany(q => new[] { q[0], q[1] }).ToArray()).ToList(); // the points themselves last, for drawing them
            float far = 0, off = 0; Layer coarse = null; string worst = null;
            foreach (var k in keys)
            {
                var field = Field.Solve(k.Points, radius); if (field == null) { places.Error($"the points are too close to each other for a radius of {radius:0.#}", TooClose(biggest)); return; }
                k.Moves = sets.Select(s =>
                {
                    var d = new float[s.Length];
                    for (int i = 0; i < d.Length; i += 2) { field.At(k.Mirrored ? 2 * line - s[i] : s[i], s[i + 1], out float dx, out float dy); d[i] = k.Mirrored ? -dx : dx; d[i + 1] = dy; far = Math.Max(far, MathF.Sqrt(dx * dx + dy * dy)); }
                    return d;
                }).ToArray();
                if (!k.Mirrored) for (int j = 0; j < layers.Count; j++) if (layers[j].l.Count > 0 && k.Moves[j].Any(v => Math.Abs(v) > 1e-4f)) for (int i = 0; i < p.Count; i++)
                    { float e = Misses(layers[j].l, k.Moves[j], k.Points[i]); if (e > off) { off = e; worst = names[i]; coarse = layers[j].l; } }
            }
            if (far > 1.5f * most + 1) places.Warn($"places between the points move up to {far:0.#}px, but no point moves more than {most:0.#}px", TooClose(biggest));
            if (off > 0.25f * most + 1) places.Warn($"the mesh of layer \"{coarse.Name}\" is too coarse for a radius of {radius:0.#}px: \"{worst}\" ends up {off:0.#}px off", Finer(coarse, radius));

            // every node of the grid: as written, or the look of its column plus the look of its row
            form.Nodes = new FormNode[form.Count]; var all = sets.Select((s, i) => Fill(form, keys, k => k.Moves[i], s.Length)).ToList();
            FormUse Use(int s)
            {
                var at = Enumerable.Range(0, sets[s].Length / 2).Where(i => all[s].Any(m => m != null && Math.Abs(m[2 * i]) + Math.Abs(m[2 * i + 1]) > 1e-4f)).ToArray(); if (at.Length == 0) return null;
                return new FormUse { Form = form, At = at, Move = all[s].Select(m => m == null ? null : at.SelectMany(i => new[] { m[2 * i], m[2 * i + 1] }).ToArray()).ToArray() };
            }
            form.Index = Forms.Count; form.PointNames = names.ToArray(); form.Points = p.ToArray(); form.PointMoves = all[sets.Count - 1]; Forms.Add(form);
            for (int s = 0; s < sets.Count - 1; s++)
            {
                var use = Use(s); bool layer = s < layers.Count; if (layer && layers[s].l.Count == 0) continue; // transparent or unreadable: said already
                if (use == null) (layer ? layers[s].at : bones[s - layers.Count].at).Warn($"the form never moves {(layer ? $"layer \"{layers[s].l.Name}\"" : $"\"{bones[s - layers.Count].at.Str()}\"")}: it is farther than {radius:0.#}px from the points that move, or held still", "check the points, use a larger radius, or leave it out");
                else if (layer) layers[s].l.Forms.Add(use); else { Bones[bones[s - layers.Count].b].Forms.Add(use); form.Bones.Add(bones[s - layers.Count].b); }
            }
        }
        /// <summary>Finds the stops of the grid from the keys. False when there are too many looks.</summary>
        static bool Lay(Form form, List<FormKey> keys, Node at, string what)
        {
            float[] Stops(Func<FormKey, float> of) => keys.Select(of).Append(0).Distinct().OrderBy(v => v).ToArray();
            form.Stops = new[] { Stops(k => k.A), Stops(k => k.B), Stops(k => k.C) }; int most = form.By.Length > 2 ? MaxFormNodes3 : MaxFormNodes; if (form.Count <= most) return true;
            at.Error($"{string.Join(" x ", form.Stops.Take(Math.Max(2, form.By.Length)).Select(s => s.Length))} looks are too many", $"{what} has up to {most}, counting those that are put together from others"); return false;
        }
        /// <summary>The numbers of every node of the grid: as written, or put together from what each control does alone and each two of them do. Null at 0.</summary>
        static float[][] Fill(Form form, List<FormKey> keys, Func<FormKey, float[]> of, int size)
        {
            int cols = form.Stops[0].Length, rows = form.Stops[1].Length; var all = new float[form.Count][];
            FormKey Key(float a, float b, float c) => keys.Find(k => k.A == a && k.B == b && k.C == c);
            float[] Blend(float[] x, float u, float[] y, float v) { var o = new float[size]; for (int i = 0; i < size; i++) o[i] = (x == null ? 0 : u * x[i]) + (y == null ? 0 : v * y[i]); return o; }
            float[] Edge(int axis, float at) // along the line through 0, where only some stops may have a look
            {
                var on = keys.Where(k => Enumerable.Range(0, 3).All(i => i == axis || k.Of(i) == 0)).Select(k => (at: k.Of(axis), m: of(k))).Append((at: 0f, m: (float[])null)).OrderBy(k => k.at).ToList();
                int i = on.FindLastIndex(k => k.at <= at); if (i < 0) return Blend(on[0].m, 1, null, 0); if (i == on.Count - 1) return Blend(on[i].m, 1, null, 0);
                float u = (at - on[i].at) / (on[i + 1].at - on[i].at); return Blend(on[i].m, 1 - u, on[i + 1].m, u);
            }
            for (int at = 0; at < all.Length; at++)
            {
                float a = form.At(at, 0), b = form.At(at, 1), c = form.At(at, 2); if (a == 0 && b == 0 && c == 0) continue; var k = Key(a, b, c);
                form.Nodes[at] = k == null ? FormNode.Sum : k.Mirrored ? FormNode.Mirrored : FormNode.Written; if (k != null) { all[at] = of(k); continue; }
                int away = (a != 0 ? 1 : 0) + (b != 0 ? 1 : 0) + (c != 0 ? 1 : 0); if (away < 3) all[at] = c == 0 ? Blend(Edge(0, a), 1, Edge(1, b), 1) : b == 0 ? Blend(Edge(0, a), 1, Edge(2, c), 1) : Blend(Edge(1, b), 1, Edge(2, c), 1);
            }
            // where all three act: what each two of them do, less what each does alone, which is in two of those. Without looks for two it is the sum of the three
            int zero = Array.IndexOf(form.Stops[0], 0), one = Array.IndexOf(form.Stops[1], 0), two = Array.IndexOf(form.Stops[2], 0);
            for (int at = 0; at < all.Length; at++)
            {
                if (all[at] != null || form.Nodes[at] != FormNode.Sum) continue; int x = at % cols, y = at / cols % rows, z = at / cols / rows; float[] Of(int i, int j, int k) => all[i + cols * (j + rows * k)]; var o = all[at] = new float[size];
                float[] ab = Of(x, y, two), ac = Of(x, one, z), bc = Of(zero, y, z), a = Of(x, one, two), b = Of(zero, y, two), c = Of(zero, one, z); for (int i = 0; i < size; i++) o[i] = ab[i] + ac[i] + bc[i] - a[i] - b[i] - c[i];
            }
            return all;
        }
        /// <summary>layers and bones of a form or lattice.</summary>
        void ReadMoved(Node n, List<(Layer l, Node at)> layers, List<(int b, Node at)> bones)
        {
            foreach (var item in n["layers"].Items())
            {
                string s = item.Str(); if (s == null && item.Exists) continue; var l = ShapeLayer(s, item); if (l == null) continue;
                if (layers.Any(x => x.l == l)) item.Error($"layer \"{s}\" is listed twice"); else layers.Add((l, item));
            }
            foreach (var item in n["bones"].Items())
            {
                string s = item.Str(); if (s == null) { if (!item.Exists) item.Error("a bone or chain name is required"); continue; }
                var ch = Chains.Find(c => c.Name == s); int b = ch != null ? ch.First : Bones.FindIndex(x => x.Name == s && x.Chain == null);
                if (b < 0) { item.Error($"no bone or chain named \"{s}\"", Names.Hint(s, Bones.Where(x => x.Chain == null && x.Helper == null).Select(x => x.Name).Concat(Chains.Select(c => c.Name)))); continue; }
                if (Bones[b].Helper != null) item.Error($"\"{s}\" is a helper, which finds its own place", "list the bones that it follows");
                else if (Iks.Any(k => k.First == b || k.Second == b)) item.Error($"\"{s}\" is part of an IK limb, whose bones must keep their length", "list the bone that the limb hangs from, or the target");
                else if (Bones[b].Path != null) item.Error($"\"{s}\" follows the path \"{Bones[b].Path.Name}\", which gives it its place", "list a bone that carries the path");
                else if (bones.Any(x => x.b == b)) item.Error($"\"{s}\" is listed twice"); else bones.Add((b, item));
            }
        }
        void NotTwice(List<(Layer l, Node at)> layers, List<(int b, Node at)> bones, string what)
        {
            foreach (var (l, at) in layers) foreach (var (b, _) in bones)
                if (Enumerable.Range(0, 4 * l.Count).Any(i => l.Weight[i] > 0 && Under(l.BoneIx[i], b))) { at.Error($"layer \"{l.Name}\" hangs from \"{Bones[b].Chain?.Name ?? Bones[b].Name}\", which this {what} moves too, so it would move twice", "list only one of them"); break; }
        }
        /// <summary>by and spring: what chooses the look. Returns how many values that takes.</summary>
        int ReadAxes(Node n, Form form, int most = 3)
        {
            var by = n["by"]; var axes = by.IsArr ? by.Items() : new List<Node> { by };
            if (!by.Exists) by.Error("by is required: the control or channel that chooses the look, or a list of them", "\"by\": [\"turn\", \"nod\"], or { \"swing\": chain } for how far a chain swings");
            else if (axes.Count == 0 || axes.Count > most) by.Error($"expected one {(most == 2 ? "or two" : "to three")} controls or channels, got {axes.Count}", most == 2 ? "what a third one changes goes in a form of its own: forms and openings add up" : "looks that a fourth one changes go in a form of their own: forms add up");
            form.Swings = new Chain[axes.Count]; form.By = axes.Select((a, i) => ReadBy(a, out form.Swings[i])).ToArray(); form.Late = form.Swings.Any(c => c != null); form.Target = axes.Select((a, i) => form.By[i] == null || a.IsObj ? -1 : Target(form.By[i], a)).ToArray(); 
            for (int i = 1; i < form.By.Length; i++) if (form.By[i] != null && Array.IndexOf(form.By, form.By[i]) < i) axes[i].Error($"\"{form.By[i]}\" is there twice");

            var sp = n["spring"];
            if (sp.Exists) { if (!sp.IsObj) sp.Error("expected { freq, damping }", "{} takes the defaults"); else { form.Spring = new FormSpring { Freq = sp["freq"].Num(3, 0.25f, 12), Damping = sp["damping"].Num(0.5f, 0, 3) }; sp.Done(); } }
            return Math.Min(most, axes.Count);
        }
        /// <summary>The values that a look is for, or null.</summary>
        float[] ReadAt(Node at, Form form, int wide)
        {
            float[] a = null; string what = wide > 1 ? $"[{string.Join(", ", form.By.Take(wide))}]" : $"a value of {form.By.FirstOrDefault()}";
            if (!at.Exists) at.Error($"at is required: {what}"); else if (wide > 1) a = at.Nums(wide, what); else a = at.IsArr ? at.Nums(1, what) : new[] { at.Num(0, -1e6f, 1e6f) }; return a;
        }
        void InRange(Node at, float[] a, Form form, int wide)
        {
            for (int i = 0; i < wide; i++) if (form.Target[i] >= ChannelCount) { var c = Controls[form.Target[i] - ChannelCount]; if (a[i] < c.Min || a[i] > c.Max) at.Warn($"\"{form.By[i]}\" never reaches {a[i]:0.##}: its range is {c.Min:0.##} to {c.Max:0.##}"); }
                else if (form.Swings[i] != null && Math.Abs(a[i]) > 180) at.Warn($"a chain never swings {a[i]:0.##} degrees: its range is -180 to 180");
        }
        /// <summary>One entry of by: the name of a control or channel, or { swing: chain }.</summary>
        string ReadBy(Node n, out Chain swing)
        {
            swing = null;
            if (!n.IsObj)
            {
                string s = n.Str(); var c = s == null ? null : Chains.Find(x => s == x.Name || s == x.Name + ".swing"); if (c == null) return s; string say = $"{{ \"swing\": \"{c.Name}\" }} reads how far it swings";
                if (s != c.Name) { n.Warn($"\"{s}\" is the channel that makes the chain swing more or less, not how far it swings", say); return s; }
                n.Error($"\"{s}\" is a chain, not a control or channel", say); return null;
            }
            var at = n["swing"]; string name = at.Str(); if (!at.Exists) at.Error("swing is required: the chain whose swing chooses the look", "{ \"swing\": \"hair\" }"); n.Done(); if (name == null) return null;
            swing = Chains.Find(x => x.Name == name); if (swing == null) at.Error($"no chain named \"{name}\"", Names.Hint(name, Chains.Select(c => c.Name))); return "swing " + name;
        }
        bool Under(int b, int top) { for (; b >= 0; b = Bones[b].Parent) if (b == top) return true; return false; }
        /// <summary>Between vertices the picture moves in straight lines, so a wide mesh cuts off a narrow peak: how far a point of a shape or form ends up from where it should. d: how far each vertex goes.</summary>
        static float Misses(Layer l, float[] d, float[] p) => Drawn(l, d, p[0], p[1], out float x, out float y) ? MathF.Sqrt(Sq(x - p[2]) + Sq(y - p[3])) : 0;
        static string Finer(Layer l, float radius) => $"give the layer \"mesh\": {Math.Max(4, MathF.Floor(Math.Min(Cell(l) * 0.7f, radius / 5))):0}, use a larger radius, or put the point on a vertex";
    }
}
