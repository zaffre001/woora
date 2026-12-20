// Layer pictures gathered on shared pages: reads and writes atlas.json, and does the packing.
// Pixels are top-down RGBA bytes with straight alpha, so the command line and the Unity editor run the same code.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Woora
{
    public sealed partial class Atlas
    {
        public sealed class Page { public string Image; public int W, H; /** Only there right after packing. */ public byte[] Px; }
        /// <summary>Which cells of a layer's mesh have anything in them, row by row.</summary>
        public sealed class Grid { public int X, Y; public bool[] Filled; }
        /// <summary>Where a picture is. Own holds the layers that cut the same picture into another grid.</summary>
        public sealed class Entry { public int Page, X, Y, W, H; public Grid Grid; /** Where the picture is to be seen, for a layer that a game may cut, see Rig.SolidOf. Else null. */ public bool[] Solid; public Dictionary<string, Grid> Own = new Dictionary<string, Grid>(); }

        public readonly List<Page> Pages = new List<Page>();
        public readonly Dictionary<string, Entry> Images = new Dictionary<string, Entry>();

        // ---- reading ----

        /// <summary>Reads atlas.json. Throws a FormatException that lists every problem.</summary>
        public static Atlas Load(string json)
        {
            var a = new Atlas(); var bad = new List<Issue>(); var n = new Node(Json.Parse(json), "", bad);
            if (n["wooraAtlas"].Num(0) != 1) n["wooraAtlas"].Error("format version must be 1");
            foreach (var p in n["pages"].Items()) { var s = Whole(p["size"], 2, 1); a.Pages.Add(new Page { Image = p["image"].Str(""), W = s[0], H = s[1] }); p.Done(); }
            foreach (var f in n["images"].Fields())
            {
                var i = f.Value; var at = Whole(i["at"], 2, 0); var s = Whole(i["size"], 2, 1); var e = new Entry { Page = (int)i["page"].Num(0), X = at[0], Y = at[1], W = s[0], H = s[1], Grid = ReadGrid(i) };
                if (i["solid"].Exists) e.Solid = ReadBits(i["solid"], (e.W + 1) / 2 * ((e.H + 1) / 2), $"a picture of {e.W}x{e.H}");
                foreach (var l in i["layers"].Fields()) { e.Own[l.Key] = ReadGrid(l.Value); l.Value.Done(); }
                if (e.Page < 0 || e.Page >= a.Pages.Count) i["page"].Error("there is no such page");
                else if (e.X + e.W > a.Pages[e.Page].W || e.Y + e.H > a.Pages[e.Page].H) i.Error("the picture does not fit on its page");
                i.Done(); a.Images[f.Key] = e;
            }
            n.Done(); if (bad.Count > 0) throw new FormatException("the atlas has errors:\n" + string.Join("\n", bad));
            return a;
        }
        static int[] Whole(Node n, int count, int min)
        {
            var v = n.Nums(count, "two whole numbers"); if (v != null && v.All(x => x >= min && x == (int)x)) return v.Select(x => (int)x).ToArray();
            if (v != null || !n.Exists) n.Error($"expected {count} whole numbers, at least {min}"); return Enumerable.Repeat(1, count).ToArray();
        }
        // One bit per mesh cell, row by row from the top left with no gap between rows. The first cell is the highest bit
        // of the first hex digit; unused bits at the end are 0.
        static Grid ReadGrid(Node n)
        {
            var s = Whole(n["grid"], 2, 1); return new Grid { X = s[0], Y = s[1], Filled = ReadBits(n["cells"], s[0] * s[1], $"a {s[0]}x{s[1]} grid") };
        }
        static bool[] ReadBits(Node n, int count, string what)
        {
            string hex = n.Str(""); var r = new bool[count]; if (hex.Length != (count + 3) / 4) { n.Error($"{what} needs {(count + 3) / 4} hex digits, got {hex.Length}"); return r; }
            for (int i = 0; i < count; i++)
            {
                int d = "0123456789abcdef".IndexOf(char.ToLowerInvariant(hex[i / 4])); if (d < 0) { n.Error($"'{hex[i / 4]}' is not a hex digit"); break; }
                r[i] = (d >> (3 - i % 4) & 1) != 0;
            }
            return r;
        }

        /// <summary>The same rig as from the layer pictures, without looking at pixels.</summary>
        public Rig LoadRig(string json)
        {
            if (Images.Values.All(e => e.Own.Count == 0)) return Rig.Load(json, i => Alpha(i), true);
            // Rig.Load asks for pictures in layer order but does not say for which layer, so the layers are read alongside
            var users = new Dictionary<string, Queue<string>>();
            try
            {
                foreach (var l in new Node(Json.Parse(json), "", new List<Issue>())["layers"].Items())
                {
                    string name = l["name"].Str(""), image = l["image"].Str(name + ".png"); image = Cell.Read(l, image)?.Key ?? image;
                    if (!users.TryGetValue(image, out var q)) users[image] = q = new Queue<string>(); q.Enqueue(name);
                }
            }
            catch (FormatException) { } // Rig.Load reports it
            return Rig.Load(json, i => Alpha(i, users.TryGetValue(i, out var q) && q.Count > 0 ? q.Dequeue() : null), true);
        }

        /// <summary>A picture for Rig.Load: its size and filled cells, no pixels. The layer matters only when several use this picture.</summary>
        public AlphaImage Alpha(string image, string layer = null)
        {
            if (!Images.TryGetValue(image, out var e)) throw new ArgumentException("it is not in the atlas, pack the atlas again");
            var g = layer != null && e.Own.TryGetValue(layer, out var own) ? own : e.Grid;
            return new AlphaImage { W = e.W, H = e.H, GridX = g.X, GridY = g.Y, Filled = g.Filled, Solid = e.Solid };
        }

        // ---- writing ----

        public string ToJson()
        {
            var b = new StringBuilder("{\n  \"wooraAtlas\": 1,\n  \"pages\": [\n"); string C(int v) => v.ToString(CultureInfo.InvariantCulture);
            string Cells(Grid g) => $"\"grid\": [{C(g.X)}, {C(g.Y)}], \"cells\": {Bits(g.Filled)}";
            string Bits(bool[] of)
            {
                var s = new StringBuilder("\"");
                for (int i = 0; i < of.Length; i += 4) { int d = 0; for (int k = 0; k < 4; k++) d = d * 2 + (i + k < of.Length && of[i + k] ? 1 : 0); s.Append("0123456789abcdef"[d]); }
                return s.Append('"').ToString();
            }
            b.Append(string.Join(",\n", Pages.Select(p => $"    {{ \"image\": {Quote(p.Image)}, \"size\": [{C(p.W)}, {C(p.H)}] }}"))).Append("\n  ],\n  \"images\": {\n");
            b.Append(string.Join(",\n", Images.Select(i => $"    {Quote(i.Key)}: {{ \"page\": {C(i.Value.Page)}, \"at\": [{C(i.Value.X)}, {C(i.Value.Y)}], \"size\": [{C(i.Value.W)}, {C(i.Value.H)}], {Cells(i.Value.Grid)}" + (i.Value.Solid == null ? "" : $", \"solid\": {Bits(i.Value.Solid)}")
                + (i.Value.Own.Count == 0 ? "" : ", \"layers\": { " + string.Join(", ", i.Value.Own.Select(o => $"{Quote(o.Key)}: {{ {Cells(o.Value)} }}")) + " }") + " }")));
            return b.Append("\n  }\n}\n").ToString();
        }
        static string Quote(string s)
        {
            var b = new StringBuilder("\""); foreach (char c in s) if (c == '"' || c == '\\') b.Append('\\').Append(c); else if (c < 32) b.Append("\\u").Append(((int)c).ToString("x4")); else b.Append(c);
            return b.Append('"').ToString();
        }

        // ---- packing ----

        /// <summary>
        /// Packs every picture of a rig that was loaded from those same pictures. rgba gives the pixels of a file, top row first. Of a sheet only the cells in use are packed.
        /// The same input always gives the same pages. Sides are multiples of 4 and as small as possible, or with powerOfTwo the
        /// smallest powers of two that hold everything.
        /// </summary>
        public static Atlas Pack(Rig rig, Func<string, byte[]> rgba, int max = 4096, int pad = 4, bool powerOfTwo = false)
        {
            if (!rig.Ok) throw new ArgumentException("the rig has errors:\n" + string.Join("\n", rig.Issues));
            if (pad < 2) throw new ArgumentException("pad must be at least 2: meshes reach one pixel past the picture, and filtering one more");
            var a = new Atlas(); var names = new List<string>(); var group = new List<int>(); // in draw order
            var from = new List<Layer>(); int Of(Layer l) => from.FindIndex(x => Same(x, l)); // the first layer with each picture
            foreach (var l in rig.Layers)
            {
                var g = new Grid { X = l.GridX, Y = l.GridY, Filled = l.Filled };
                int k = Of(l); if (k < 0) { a.Images[l.Image] = new Entry { W = l.W, H = l.H, Grid = g }; group.Add(names.Count); names.Add(l.Image); from.Add(l); continue; }
                var e = a.Images[l.Image] = a.Images[names[k]]; // another name for the same part of a sheet shares the entry
                if (e.Grid.X != g.X || e.Grid.Y != g.Y) e.Own[l.Name] = g;
            }
            foreach (var l in rig.Layers) if (l.Solid != null) a.Images[l.Image].Solid = l.Solid;
            if (names.Count == 0) throw new ArgumentException("the rig has no layers");
            // Everything sits on a 4 pixel raster. Compressed textures work in blocks of 4x4, so no block holds two pictures,
            // and the first two mip levels do not mix them either.
            if (powerOfTwo) { int p = 4; while (p * 2 <= max) p *= 2; max = p; }
            int edge = (pad + 3) / 4, room = max / 4 - edge; var w = names.Select(n => (a.Images[n].W + pad + 3) / 4).ToArray(); var h = names.Select(n => (a.Images[n].H + pad + 3) / 4).ToArray();
            for (int i = 0; i < w.Length; i++)
                if (w[i] > room || h[i] > room) throw new ArgumentException($"\"{names[i]}\" is {a.Images[names[i]].W}x{a.Images[names[i]].H} and does not fit on a page of {max} with {pad} empty pixels around it, allow pages of {4 * (Math.Max(w[i], h[i]) + edge)}");

            // a clipped layer reads the picture it is clipped by while it is drawn, inside or outside of it, so the two must share a page
            foreach (var l in rig.Layers) if (l.Clip >= 0) { int x = group[Of(l)], y = group[Of(rig.Layers[l.Clip])]; for (int i = 0; i < group.Count; i++) if (group[i] == Math.Max(x, y)) group[i] = Math.Min(x, y); }
            var sets = Enumerable.Range(0, names.Count).GroupBy(i => group[i]).Select(g => g.ToArray()).SelectMany(s => new Packer(w, h, s).Fit(room, room) != null ? new[] { s } : s.Select(i => new[] { i })).ToList();
            // each page takes a run of layers that follow each other: every change of page while drawing costs a draw call
            for (int at = 0; at < sets.Count;)
            {
                var on = sets[at++]; while (at < sets.Count) { var more = on.Concat(sets[at]).ToArray(); if (new Packer(w, h, more).Fit(room, room) == null) break; on = more; at++; }
                var best = powerOfTwo ? new Packer(w, h, on).PowerOfTwo(room, edge) : new Packer(w, h, on).Smallest(room, edge); var p = new Page { Image = $"atlas_{a.Pages.Count}.png", W = 4 * (best.W + edge), H = 4 * (best.H + edge) }; p.Px = new byte[4 * p.W * p.H];
                for (int k = 0; k < on.Length; k++)
                {
                    var e = a.Images[names[on[k]]]; e.Page = a.Pages.Count; e.X = 4 * (best.X[k] + edge); e.Y = 4 * (best.Y[k] + edge); var l = from[on[k]]; var src = rgba(l.File); if (l.Cell != null) src = l.Cell.Cut(src);
                    if (src.Length != 4 * e.W * e.H) throw new ArgumentException($"\"{names[on[k]]}\" changed size while packing");
                    for (int y = 0; y < e.H; y++) Buffer.BlockCopy(src, 4 * y * e.W, p.Px, 4 * ((e.Y + y) * p.W + e.X), 4 * e.W);
                }
                Bleed(p.Px, p.W, p.H); a.Pages.Add(p);
            }
            return a;
        }

        static bool Same(Layer a, Layer b) => a.Image == b.Image || a.Cell != null && b.Cell != null && a.File == b.File && a.Cell.X == b.Cell.X && a.Cell.Y == b.Cell.Y && a.Cell.W == b.Cell.W && a.Cell.H == b.Cell.H;

        /// <summary>
        /// Gives clear pixels the colour of the nearest visible ones, ring by ring, and leaves their alpha at 0. Bilinear filtering
        /// and mipmaps average colours without looking at alpha, so whatever is stored there shows along the outline.
        /// </summary>
        public static void Bleed(byte[] px, int w, int h)
        {
            const int Faint = 8; // pixels fainter than this keep their colour but do not spread it, 8 bits are too few to trust it
            var c = (byte[])px.Clone(); var state = new byte[w * h]; var ring = new List<int>(); var next = new List<int>(); // c[..3]: how much a colour counts; state 0 new, 1 waiting, 2 known
            for (int i = 0; i < state.Length; i++) if (px[4 * i + 3] >= Faint) state[i] = 2;
            void Reach(int i, List<int> to) { int x = i % w, y = i / w; for (int v = Math.Max(0, y - 1); v <= Math.Min(h - 1, y + 1); v++) for (int u = Math.Max(0, x - 1); u <= Math.Min(w - 1, x + 1); u++) { int k = v * w + u; if (state[k] == 0) { state[k] = 1; to.Add(k); } } }
            for (int i = 0; i < state.Length; i++) if (state[i] == 2) Reach(i, ring);
            while (ring.Count > 0)
            {
                foreach (int i in ring)
                {
                    int x = i % w, y = i / w, r = 0, g = 0, b = 0, n = 0, sum = 0;
                    for (int v = Math.Max(0, y - 1); v <= Math.Min(h - 1, y + 1); v++) for (int u = Math.Max(0, x - 1); u <= Math.Min(w - 1, x + 1); u++)
                        { int k = v * w + u; if (state[k] != 2) continue; int q = 4 * k, m = c[q + 3]; r += m * c[q]; g += m * c[q + 1]; b += m * c[q + 2]; sum += m; n++; }
                    int o = 4 * i; c[o] = (byte)((r + sum / 2) / sum); c[o + 1] = (byte)((g + sum / 2) / sum); c[o + 2] = (byte)((b + sum / 2) / sum); c[o + 3] = (byte)(sum / n);
                }
                foreach (int i in ring) state[i] = 2;
                next.Clear(); foreach (int i in ring) Reach(i, next); (ring, next) = (next, ring);
            }
            for (int i = 0; i < px.Length; i += 4) if (px[i + 3] == 0) { px[i] = c[i]; px[i + 1] = c[i + 1]; px[i + 2] = c[i + 2]; }
        }

        sealed class Layout { public int W, H; public int[] X, Y; }

        /// <summary>MaxRects packing of some of the pictures, in blocks of 4 pixels, without turning them.</summary>
        sealed class Packer
        {
            struct Box { public int X, Y, W, H; }
            readonly int[] w, h; readonly int[][] orders; readonly Box[] done; readonly long area; long work;
            readonly List<Box> free = new List<Box>(), cut = new List<Box>();
            const long Enough = 10_000_000; // steps, about a tenth of a second: counted and not timed, so every computer gives the same pages

            public Packer(int[] allW, int[] allH, int[] on)
            {
                w = on.Select(i => allW[i]).ToArray(); h = on.Select(i => allH[i]).ToArray(); done = new Box[on.Length]; for (int i = 0; i < w.Length; i++) area += w[i] * (long)h[i];
                orders = new Func<int, long>[] { i => w[i] * (long)h[i], i => Math.Max(w[i], h[i]) * 100000L + Math.Min(w[i], h[i]), i => h[i] * 100000L + w[i], i => w[i] * 100000L + h[i], i => w[i] + h[i] }
                    .Select(key => Enumerable.Range(0, w.Length).OrderByDescending(key).ToArray()).ToArray();
            }

            /// <summary>Puts everything in W x H, or gives null.</summary>
            public Layout Fit(int W, int H)
            {
                if (area > W * (long)H) return null;
                foreach (var o in orders) for (int rule = 0; rule < 3; rule++) if (Try(o, rule, W, H)) return Take();
                return null;
            }
            Layout Take() => new Layout { W = done.Max(b => b.X + b.W), H = done.Max(b => b.Y + b.H), X = done.Select(b => b.X).ToArray(), Y = done.Select(b => b.Y).ToArray() };

            public Layout PowerOfTwo(int room, int edge)
            {
                Layout best = null; long size = long.MaxValue;
                for (int W = 1; W <= room + edge; W *= 2) for (int H = 1; H <= room + edge; H *= 2)
                {
                    if (W * (long)H > size || best != null && W * (long)H == size && Math.Max(W, H) >= Math.Max(best.W, best.H) + edge) continue; // of two equal areas, the squarer
                    var l = W > edge && H > edge ? Fit(W - edge, H - edge) : null; if (l != null) { best = l; l.W = W - edge; l.H = H - edge; size = W * (long)H; }
                }
                return best;
            }

            public Layout Smallest(int room, int edge)
            {
                var best = Fit(room, room); long Size(Layout l) => (l.W + edge) * (long)(l.H + edge); int wide = w.Max(), tall = h.Max();
                // the tallest page of this width that would still be smaller than the best one
                int Below(int W) => (int)Math.Min(room, (Size(best) - 1) / (W + edge) - edge);
                int side = (int)Math.Sqrt(area); // from a square page outwards
                foreach (int W in Enumerable.Range(wide, room - wide + 1).OrderBy(v => Math.Abs(v - side)).TakeWhile(_ => work < Enough))
                    for (int H = Below(W); H >= tall; H = Below(W)) { var l = Fit(W, H); if (l == null) break; best = l; }
                // then swap pictures in the order they are placed, and keep what makes the page smaller
                var order = (int[])orders[0].Clone(); uint s = 2463534242; int Rnd(int n) { s ^= s << 13; s ^= s >> 17; s ^= s << 5; return (int)(s % (uint)n); }
                while (work < 2 * Enough && w.Length > 1 && Size(best) > area)
                {
                    int i = Rnd(order.Length), j = Rnd(order.Length), W = Math.Min(room, Math.Max(wide, best.W + Rnd(9) - 4)), H = Below(W); work += 100; if (H < tall) continue;
                    (order[i], order[j]) = (order[j], order[i]); bool ok = false; for (int rule = 0; rule < 3 && !ok; rule++) ok = Try(order, rule, W, H);
                    if (ok) best = Take(); else if (Rnd(8) > 0) (order[i], order[j]) = (order[j], order[i]);
                }
                return best;
            }

            bool Try(int[] order, int rule, int W, int H)
            {
                free.Clear(); free.Add(new Box { W = W, H = H });
                foreach (int i in order)
                {
                    int bw = w[i], bh = h[i], at = -1; long score = long.MaxValue; work += free.Count + 1;
                    for (int f = 0; f < free.Count; f++)
                    {
                        var b = free[f]; int dx = b.W - bw, dy = b.H - bh; if (dx < 0 || dy < 0) continue;
                        // tightest side first, least area left over, or nearest the top
                        long v = rule == 0 ? Math.Min(dx, dy) * 100000L + Math.Max(dx, dy) : rule == 1 ? (b.W * (long)b.H - bw * (long)bh) * 10000 + Math.Min(dx, dy) : (b.Y + bh) * 100000L + b.X;
                        if (v < score) { score = v; at = f; }
                    }
                    if (at < 0) return false;
                    var p = new Box { X = free[at].X, Y = free[at].Y, W = bw, H = bh }; done[i] = p; cut.Clear();
                    for (int f = free.Count - 1; f >= 0; f--)
                    {
                        var b = free[f]; if (p.X >= b.X + b.W || p.X + p.W <= b.X || p.Y >= b.Y + b.H || p.Y + p.H <= b.Y) continue;
                        free[f] = free[free.Count - 1]; free.RemoveAt(free.Count - 1);
                        if (p.X > b.X) cut.Add(new Box { X = b.X, Y = b.Y, W = p.X - b.X, H = b.H }); if (p.X + p.W < b.X + b.W) cut.Add(new Box { X = p.X + p.W, Y = b.Y, W = b.X + b.W - p.X - p.W, H = b.H });
                        if (p.Y > b.Y) cut.Add(new Box { X = b.X, Y = b.Y, W = b.W, H = p.Y - b.Y }); if (p.Y + p.H < b.Y + b.H) cut.Add(new Box { X = b.X, Y = p.Y + p.H, W = b.W, H = b.Y + b.H - p.Y - p.H });
                    }
                    work += cut.Count * (long)(free.Count + cut.Count);
                    for (int c = 0; c < cut.Count; c++)
                    {
                        var b = cut[c]; bool inside = false; for (int f = 0; f < free.Count && !inside; f++) inside = In(b, free[f]);
                        for (int f = c + 1; f < cut.Count && !inside; f++) inside = In(b, cut[f]);
                        if (!inside) free.Add(b);
                    }
                }
                return true;
            }
            static bool In(Box a, Box b) => a.X >= b.X && a.Y >= b.Y && a.X + a.W <= b.X + b.W && a.Y + a.H <= b.Y + b.H;
        }
    }
}
