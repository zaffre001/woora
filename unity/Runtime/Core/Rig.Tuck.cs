// Tops that go into trousers and skirts: what an option says about its waist and about the layers that can go into one.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Woora
{
    /// <summary>The upper edge of something that a top can go into: places from left to right, and the layers (indices) that cover what is below them.</summary>
    public sealed class Waist { public float[][] Line; public int[] Layers; }

    /// <summary>Layers (indices, back to front) that go into a waist, with the chains that hold them, by their first links.</summary>
    public sealed class TuckIn { public int[] Layers = new int[0], Chains = new int[0]; public float Puff = -1, Rise = -1; }

    /// <summary>One top and one waist of another group that can be worn together.</summary>
    public sealed class Tuck { public int Index, Group, Option, Into, IntoOption; public TuckIn Top; public Waist Waist; }

    /// <summary>How far each vertex of a layer goes when it is tucked in. Holds only those that move.</summary>
    public sealed class TuckUse { public int Index; public int[] At; public float[] Dx, Dy; }

    public sealed partial class Rig
    {
        /// <summary>Every top with every waist of another group.</summary>
        public readonly List<Tuck> Tucks = new List<Tuck>();

        const float FineStep = 8; // the mesh of what is gathered has to follow its edge more closely than others do
        HashSet<string> fine;     // the layers that some option tucks in

        /// <summary>Found before the layers are read, from the skins of a rig or of an outfit file.</summary>
        static HashSet<string> Gathered(object doc)
        {
            var quiet = new List<Issue>(); var all = new HashSet<string>();
            foreach (var g in new Node(doc, "", quiet)["skins"].Fields()) foreach (var o in g.Value["options"].Fields())
            {
                if (!o.Value.IsObj || !(((JObj)o.Value.V).Map.TryGetValue("tuck", out var t))) continue; // looked up past Node, so that Done still finds what is not read
                foreach (var (name, _) in Named(new Node(t is JObj into ? into.Map.TryGetValue("layers", out var l) ? l : null : t, "", quiet))) all.Add(name);
            }
            return all;
        }

        Waist ReadWaist(Node n, Skin o)
        {
            if (!n.Exists) return null; var line = n.IsObj ? n["line"] : n; var w = new Waist { Layers = o.Show };
            if (!line.Exists) line.Error("line is required: the upper edge of the waist, [[x, y], [x, y], ...] from left to right");
            var p = line.Points(2);
            if (n.IsObj) { if (n["layers"].Exists) w.Layers = ShownBy(o, n["layers"]); n.Done(); }
            if (w.Layers.Length == 0) n.Error("no layer covers what goes in", "name one under show, and in the layers of the waist if it has any");
            for (int i = 1; i < p.Count; i++) if (p[i][0] <= p[i - 1][0]) { line.Error("the places must go from left to right on the screen", "each x larger than the one before"); return null; }
            w.Line = p.ToArray(); return p.Count < 2 || w.Layers.Length == 0 ? null : w;
        }

        TuckIn ReadTuck(Node n, Skin o)
        {
            if (!n.Exists) return null; var list = n.IsObj ? n["layers"] : n; var t = new TuckIn();
            if (!list.Exists) list.Error("layers is required: the layers that go in");
            t.Layers = ShownBy(o, list); if (list.IsArr && list.Items().Count == 0) list.Error("names no layer");
            if (n.IsObj) { t.Puff = n["puff"].Num(-1, 0, 400); t.Rise = n["rise"].Num(-1, 1, 4000); n.Done(); }
            var held = new HashSet<Chain>(); foreach (int i in t.Layers) { var l = Layers[i]; for (int k = 0; k < 4 * l.Count; k++) if (l.Weight[k] > 0 && Bones[l.BoneIx[k]].Chain is Chain c) held.Add(c); }
            t.Chains = held.Select(c => c.First).ToArray(); return t.Layers.Length == 0 ? null : t;
        }

        int[] ShownBy(Skin o, Node list)
        {
            var all = LayerSet(list); foreach (int i in all) if (Array.IndexOf(o.Show, i) < 0) list.Error($"layer \"{Layers[i].Name}\" is not shown by this option", "list it under show too");
            return all.Where(i => Array.IndexOf(o.Show, i) >= 0).OrderBy(i => i).ToArray();
        }

        void PairTucks()
        {
            for (int g = 0; g < SkinGroups.Count; g++) for (int o = 0; o < SkinGroups[g].Options.Count; o++)
            {
                var top = SkinGroups[g].Options[o].Tuck; if (top == null) continue;
                for (int h = 0; h < SkinGroups.Count; h++) for (int p = 0; h != g && p < SkinGroups[h].Options.Count; p++)
                {
                    var waist = SkinGroups[h].Options[p].Waist; if (waist == null) continue;
                    var t = new Tuck { Index = Tucks.Count, Group = g, Option = o, Into = h, IntoOption = p, Top = top, Waist = waist }; Tucks.Add(t); Gather(t);
                }
            }
        }

        /// <summary>
        /// Draws the vertices of a top together so that it fits a waist. What is below the line is pressed into a short strip right under it, where the trousers cover it.
        /// What sticks out to the sides is brought in, from some way above the line on, where the cloth bulges as it does over a belt. The middle stays as it is drawn, and so does the width of the outline.
        /// All layers of the top move by the same rule, so a print stays on its shirt.
        /// </summary>
        void Gather(Tuck t)
        {
            var line = t.Waist.Line; float left = line[0][0], right = line[line.Length - 1][0], wide = right - left, mid = (left + right) / 2;
            float half = 0.5f * wide, calm = 0.2f * half, strip = 0.12f * wide;
            float rise = t.Top.Rise >= 0 ? t.Top.Rise : 0.6f * wide, puff = t.Top.Puff >= 0 ? t.Top.Puff : 0.05f * wide;
            float Line(float x)
            {
                if (x <= left) return line[0][1]; int i = 1; while (i < line.Length - 1 && x > line[i][0]) i++;
                return x >= right ? line[line.Length - 1][1] : line[i - 1][1] + (line[i][1] - line[i - 1][1]) * (x - line[i - 1][0]) / (line[i][0] - line[i - 1][0]);
            }
            var layers = t.Top.Layers.Select(i => Layers[i]).Where(l => l.Count > 0).ToList(); if (layers.Count == 0) return;
            float near = 0.51f * layers.Max(Cell); // rows of a mesh are at most a cell apart
            // The mesh reaches up to a cell past the edge of the cloth, and a little more. Where the picture ends, the cloth is taken to end there too. A written mesh has its own edge
            var all = new List<(float y, float x, float past)>();
            foreach (var l in layers) { float past = l.Written ? 0 : 0.5f * Cell(l) + 3; for (int i = 0; i < l.Count; i++) all.Add((l.Rest[2 * i + 1], l.Rest[2 * i] - mid, !l.Written && (l.Uv[2 * i] <= 0 || l.Uv[2 * i] >= l.W) ? 1 : past)); } all.Sort();
            float Row(float y, int side) // how far the cloth goes to this side at this height, or -1 where there is none
            {
                int a = 0, b = all.Count; while (a < b) { int m = (a + b) / 2; if (all[m].y < y - near) a = m + 1; else b = m; }
                float far = -1; for (; a < all.Count && all[a].y <= y + near; a++) far = Math.Max(far, side * all[a].x - all[a].past); return far;
            }
            // the mean of some rows, as the mesh follows a slanting edge in steps
            var known = new Dictionary<(float, int), float>();
            float Reach(float y, int side)
            {
                if (known.TryGetValue((y, side), out float v)) return v; float sum = 0, n = 0;
                for (int k = -3; k <= 3; k++) { float r = Row(y + 2 * k * near, side); if (r >= 0) { sum += (4 - Math.Abs(k)) * r; n += 4 - Math.Abs(k); } }
                return known[(y, side)] = n == 0 ? 0 : Math.Max(0, sum / n);
            }
            float Edge(float y, int side) // where that edge goes
            {
                float far = Reach(y, side), below = y - Line(mid + side * far); if (below <= -rise) return far;
                float share = below >= 0 ? 1 : Smooth(1 + below / rise), bulge = below >= 0 ? 0 : puff * Sq(MathF.Sin(MathF.PI * below / rise));
                return far + (Math.Min(far, half) - far) * share + bulge;
            }
            foreach (var l in layers)
            {
                var at = new List<int>(); var dx = new List<float>(); var dy = new List<float>();
                for (int i = 0; i < l.Count; i++)
                {
                    float x = l.Rest[2 * i] - mid, y = l.Rest[2 * i + 1], below = y - Line(l.Rest[2 * i]); if (below <= -rise) continue;
                    int side = x < 0 ? -1 : 1; float r = side * x, to = r, far = Reach(y, side), edge = Edge(y, side);
                    if (r > calm && far > calm && Math.Abs(edge - far) > 1e-3f)
                    {
                        // The border with its outline moves as a whole and only the cloth inside of it gets narrower. Where the edge comes to lie aslant the border is made wider, as a slanting line of the same width is thinner
                        float was = (Reach(y + near, side) - Reach(y - near, side)) / (2 * near), now = (Edge(y + near, side) - Edge(y - near, side)) / (2 * near), wider = Math.Min(2, MathF.Sqrt((1 + now * now) / (1 + was * was)));
                        float border = Math.Min(Math.Min(2.2f * near + 0.05f * wide, 0.7f * (far - calm)), 0.7f * Math.Max(0, edge - calm) / wider);
                        to = r >= far - border ? edge + (r - far) * wider : calm + (r - calm) * (edge - border * wider - calm) / (far - border - calm);
                    }
                    float mx = side * (to - r), my = below > 0 ? strip * (1 - MathF.Exp(-below / strip)) - below : 0;
                    if (Math.Abs(mx) + Math.Abs(my) > 1e-4f) { at.Add(i); dx.Add(mx); dy.Add(my); }
                }
                if (at.Count > 0) l.Tucks.Add(new TuckUse { Index = t.Index, At = at.ToArray(), Dx = dx.ToArray(), Dy = dy.ToArray() });
            }
        }

        /// <summary>The order with the top behind the waist, or in front of it. What is there already stays where it is.</summary>
        internal int[] Tucked(int[] order, Tuck t, bool into)
        {
            var o = order.ToList(); var moved = new HashSet<int>(); var cover = t.Waist.Layers.OrderBy(i => Array.IndexOf(order, i)).ToArray(); int by = into ? cover[0] : cover[cover.Length - 1];
            var top = t.Top.Layers.OrderBy(i => Array.IndexOf(order, i)).Where(i => i != by && Array.IndexOf(order, i) > Array.IndexOf(order, by) == into).ToList();
            if (!into) top.Reverse(); // the next one goes nearer to the waist
            foreach (int i in top) MoveLayer(o, i, by, !into, moved); return o.ToArray();
        }
    }
}
