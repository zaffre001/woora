using System;
using System.Collections.Generic;
using System.Linq;
using Skel2D.Cli;

namespace Skel2D.Tests
{
    static partial class Tests
    {
        /// <summary>A blob with holes, soft edges and noisy colours, so that some mesh cells are empty.</summary>
        static Picture Blob(Random r, int w, int h)
        {
            var p = new Picture(w, h); float a = 2 + 4 * (float)r.NextDouble(), b = 6 * (float)r.NextDouble();
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                float v = MathF.Sin(a * x / w * 3 + b) + MathF.Cos(a * y / h * 3 - b); int o = 4 * (y * w + x);
                p.Px[o + 3] = (byte)Math.Min(255, Math.Max(0, 300 * v)); if (p.Px[o + 3] > 0) for (int c = 0; c < 3; c++) p.Px[o + c] = (byte)r.Next(1, 256);
            }
            p.Px[0] = p.Px[1] = p.Px[2] = p.Px[3] = 255; return p;
        }
        static string Row(string name, string image, string more = "") => $"{{\"name\":\"{name}\",\"image\":\"{image}\",\"at\":[10,20],\"bind\":\"a\"{more}}}";
        static string Figure(IEnumerable<string> rows) => "{\"skel2d\":1,\"canvas\":[400,400]," + Bones + ",\"layers\":[" + string.Join(",", rows) + "]}";
        static string Says(Action a) { try { a(); return "nothing"; } catch (Exception e) when (e is ArgumentException || e is FormatException) { return e.Message; } }
        static bool SameMesh(Layer a, Layer b) => a.Name == b.Name && a.W == b.W && a.H == b.H && a.GridX == b.GridX && a.GridY == b.GridY && a.Rest.SequenceEqual(b.Rest) && a.Uv.SequenceEqual(b.Uv) && a.Tris.SequenceEqual(b.Tris) && a.BoneIx.SequenceEqual(b.BoneIx) && a.Weight.SequenceEqual(b.Weight) && a.Filled.SequenceEqual(b.Filled);

        static void AtlasTests()
        {
            var rnd = new Random(5); var pics = new Dictionary<string, Picture>(); for (int i = 0; i < 30; i++) pics[$"p{i}.png"] = Blob(rnd, rnd.Next(5, 160), rnd.Next(5, 160));
            string json = Figure(pics.Keys.Select((n, i) => Row("L" + i, n))); var rig = Rig.Load(json, n => pics[n].Alpha()); Atlas Pack(Rig r, int max, int pad, bool pot = false) => Atlas.Pack(r, n => pics[n].Px, max, pad, pot);

            // nothing overlaps, and everything keeps its distance from the others and from the border
            foreach (var (max, pad, pot) in new[] { (4096, 4, false), (4096, 2, false), (4096, 9, false), (512, 4, false), (300, 6, false), (4096, 4, true), (500, 5, true) })
            {
                var a = Pack(rig, max, pad, pot); var e = a.Images.Values.ToList(); string what = $"max {max} pad {pad}{(pot ? " powers of two" : "")}"; 
                Ok("pages fit, " + what, a.Pages.All(p => p.W <= max && p.H <= max && (pot ? (p.W & p.W - 1) == 0 && (p.H & p.H - 1) == 0 : p.W % 4 == 0 && p.H % 4 == 0)), string.Join(" ", a.Pages.Select(p => $"{p.W}x{p.H}")));
                Ok("border, " + what, e.All(i => i.X >= pad && i.Y >= pad && i.X + i.W + pad <= a.Pages[i.Page].W && i.Y + i.H + pad <= a.Pages[i.Page].H)); int near = 0;
                for (int i = 0; i < e.Count; i++) for (int j = 0; j < i; j++) if (e[i].Page == e[j].Page && e[i].X < e[j].X + e[j].W + pad && e[j].X < e[i].X + e[i].W + pad && e[i].Y < e[j].Y + e[j].H + pad && e[j].Y < e[i].Y + e[i].H + pad) near++; Ok("no overlap, " + what, near == 0, $"{near} pairs");

                int wrong = 0, black = 0; // visible pixels come back exactly, the rest stays clear but is no longer black
                foreach (var n in a.Images) for (int y = -1; y <= n.Value.H; y++) for (int x = -1; x <= n.Value.W; x++)
                {
                    var p = pics[n.Key]; var page = a.Pages[n.Value.Page]; int o = 4 * ((n.Value.Y + y) * page.W + n.Value.X + x), s = 4 * (y * p.W + x); bool inside = x >= 0 && y >= 0 && x < p.W && y < p.H;
                    if (inside && p.Px[s + 3] > 0) { for (int c = 0; c < 4; c++) if (page.Px[o + c] != p.Px[s + c]) wrong++; } else { if (page.Px[o + 3] != 0) wrong++; if (page.Px[o] == 0 || page.Px[o + 1] == 0 || page.Px[o + 2] == 0) black++; }
                }
                Ok("pixels, " + what, wrong == 0 && black == 0, $"{wrong} wrong, {black} black");
            }
            var one = Pack(rig, 4096, 4); long used = pics.Values.Sum(p => (p.W + 4L) * (p.H + 4)); Ok("packed tightly", one.Pages.Count == 1 && used > 0.88 * one.Pages[0].W * one.Pages[0].H, $"{used / (float)(one.Pages[0].W * one.Pages[0].H)}");
            var twin = Pack(rig, 4096, 4); Ok("same input, same atlas", one.ToJson() == twin.ToJson() && one.Pages[0].Px.SequenceEqual(twin.Pages[0].Px));

            // clear pixels take the colour of what is near, not of what is far or too faint to have one
            var px = new byte[4 * 9 * 5]; void Put(int x, int y, byte r, byte g, byte b, byte al) { int o = 4 * (y * 9 + x); px[o] = r; px[o + 1] = g; px[o + 2] = b; px[o + 3] = al; } string Get(int x, int y) { int o = 4 * (y * 9 + x); return $"{px[o]} {px[o + 1]} {px[o + 2]} {px[o + 3]}"; }
            Put(1, 2, 200, 10, 30, 255); Put(2, 2, 0, 255, 0, 2); Put(7, 2, 20, 40, 250, 90); Atlas.Bleed(px, 9, 5);
            Ok("bleeding, near", Get(0, 1) == "200 10 30 0" && Get(8, 3) == "20 40 250 0", Get(0, 1) + ", " + Get(8, 3)); Ok("bleeding past a faint pixel", Get(3, 2) == "200 10 30 0" && Get(2, 2) == "0 255 0 2", Get(3, 2) + ", " + Get(2, 2)); Ok("bleeding keeps alpha", Get(1, 2) == "200 10 30 255" && Get(7, 2) == "20 40 250 90");

            // the mesh from the cells is the mesh from the pixels, also for layers that share a picture and cut it differently, in any order
            string Shared(params string[] rows) => Figure(rows); string u = Row("U", "p1.png", ",\"mesh\":11"), v = Row("V", "p1.png", ",\"mesh\":23"), w = Row("W", "p1.png", ",\"mesh\":11"), x0 = Row("X", "p2.png");
            foreach (var text in new[] { json, Shared(u, v, w, x0), Shared(x0, v, w, u) })
            {
                var real = Rig.Load(text, n => pics[n].Alpha()); var a = Atlas.Load(Pack(real, 4096, 4).ToJson()); var r = a.LoadRig(text);
                Ok("same mesh without pixels", r.Ok && r.Layers.Count == real.Layers.Count && real.Layers.Any(l => l.Filled.Contains(false)) && real.Layers.Zip(r.Layers, SameMesh).All(q => q), string.Join(" | ", r.Issues));
            }
            var pair = Pack(Rig.Load(Shared(u, v, w), n => pics[n].Alpha()), 4096, 4); Ok("a shared picture is packed once", pair.Images.Count == 1 && pair.Images["p1.png"].Own.Keys.SequenceEqual(new[] { "V" }));
            Ok("layers in another order", Atlas.Load(pair.ToJson()).LoadRig(Shared(v, u, w)).Ok);

            // an atlas that no longer fits the rig says so
            void Stale(string what, Atlas a, string text, string path, string says) { var r = a.LoadRig(text); Ok(what, r.Issues.Any(i => i.Level == "error" && i.Path == path && (i.Message + " " + i.Hint).Contains(says)), "got: " + string.Join(" | ", r.Issues)); }
            Stale("another mesh", pair, Shared(Row("U", "p1.png", ",\"mesh\":17"), v), "layers[0]", "pack the atlas again"); Stale("a new picture", pair, Shared(u, x0), "layers[1].image", "pack the atlas again");
            var grown = Atlas.Load(one.ToJson()); grown.Images["p3.png"].W += 60; Stale("another size", grown, json, "layers[3]", "pack the atlas again");

            // too much for one page: each page takes layers that follow each other, and a clipped layer goes with the one that clips it
            var small = Pack(rig, 400, 4); var order = rig.Layers.Select(l => small.Images[l.Image].Page).ToList(); Ok("pages follow the drawing order", small.Pages.Count > 1 && order.Zip(order.Skip(1), (p, q) => q - p).All(d => d == 0 || d == 1), string.Join(" ", order));
            var rows = pics.Keys.Select((n, i) => Row("L" + i, n, i == 29 ? ",\"clip\":\"L0\"" : "")); small = Pack(Rig.Load(Figure(rows), n => pics[n].Alpha()), 400, 4); Ok("clip on the same page", small.Pages.Count > 1 && small.Images["p0.png"].Page == small.Images["p29.png"].Page);
            pics["big.png"] = Solid(300, 20, 255); string big = Says(() => Pack(Rig.Load(Figure(new[] { Row("B", "big.png") }), n => pics[n].Alpha()), 256, 4)); Ok("too large for a page", big.Contains("\"big.png\" is 300x20") && big.Contains("308"), big);
            Ok("the size it asks for is enough", Says(() => Pack(Rig.Load(Figure(new[] { Row("B", "big.png") }), n => pics[n].Alpha()), 308, 4)) == "nothing");

            // messages for a damaged file
            string good = pair.ToJson(); void Bad(string what, string from, string to, string says) { string m = Says(() => Atlas.Load(good.Replace(from, to))); Ok(what, good.Contains(from) && m.Contains(says), "got: " + m); }
            Bad("cells cut short", "\"cells\": \"", "\"cells\": \"f", "hex digits"); Bad("no such page", "\"page\": 0", "\"page\": 3", "no such page"); Bad("off the page", "\"at\": [4, 4]", "\"at\": [400, 4]", "does not fit"); Bad("unknown key", "\"pages\"", "\"pagse\"", "unknown key");
        }
    }
}
