// Keys on vertices and points.
using System;
using System.Collections.Generic;
using System.Linq;
using Woora.Cli;

namespace Woora.Tests
{
    static partial class Tests
    {
        static void ShapeTests()
        {
            string J(string s) => s.Replace('\'', '"');
            // two pictures side by side with a vertex on every 6th pixel: L from (100,100) to (202,202), R from (202,100) to (304,202)
            string Sides(string shapes, string more = "", string mesh = "6", string bones = null) => (bones ?? Bones) + J(",'layers':[{'name':'L','at':[101,101],'bind':'a','mesh':6},{'name':'R','at':[203,101],'bind':'a','mesh':" + mesh + "}],'shapes':{" + shapes + "}" + more);
            int Vertex(Layer l, float x, float y) => Enumerable.Range(0, l.Count).OrderBy(i => Math.Abs(l.Rest[2 * i] - x) + Math.Abs(l.Rest[2 * i + 1] - y)).First();
            float[] Goes(Skel s, int layer, float x, float y) { var l = s.Rig.Layers[layer]; int i = Vertex(l, x, y); var v = s.Vertices(l); return new[] { v[2 * i] - l.Rest[2 * i], v[2 * i + 1] - l.Rest[2 * i + 1] }; }
            Skel At1(string body, string name = "s", float value = 1) { var q = Make(body); q.Set(name, value); q.Update(0.02f); return q; }
            void Is(string what, float[] p, float x, float y, float tol = 1e-3f) => Ok(what, Math.Abs(p[0] - x) <= tol && Math.Abs(p[1] - y) <= tol, $"got {p[0]}, {p[1]}, want {x}, {y}");

            // every point goes exactly where it was told, pins included, and 0 is the picture
            var told = new[] { new[] { 130f, 130, 8, -3 }, new[] { 160f, 136, -5, 2 }, new[] { 148f, 160, 0, 0 }, new[] { 172f, 178, 3, 9 }, new[] { 124f, 154, 0, 0 } };
            string P(IEnumerable<float[]> p) => "[" + string.Join(",", p.Select(q => "[" + string.Join(",", q) + "]")) + "]";
            string five = "'s':{'layers':['L'],'points':" + P(told) + ",'radius':36}";
            var s = Make(Sides(five)); var L = s.Rig.Layers[0]; Ok("0 is the picture", s.Vertices(L).SequenceEqual(L.Rest)); s.Set("s", 1); s.Update(0.02f);
            foreach (var q in told) Is($"point {q[0]},{q[1]}", Goes(s, 0, q[0], q[1]), q[2], q[3]);
            float Near2(float x, float y) => told.Min(q => MathF.Sqrt((q[0] - x) * (q[0] - x) + (q[1] - y) * (q[1] - y)));
            var v = s.Vertices(L); var still = Enumerable.Range(0, L.Count).Where(i => Near2(L.Rest[2 * i], L.Rest[2 * i + 1]) >= 36).ToList();
            Ok("nothing moves beyond the radius", still.Count > 5 && still.All(i => v[2 * i] == L.Rest[2 * i] && v[2 * i + 1] == L.Rest[2 * i + 1])); Ok("a layer that is not listed stays", s.Rig.Layers[1].Shapes.Count == 0);

            // smooth: one point makes a round bump that never falls faster than the bump does (2.11 x move / radius), and never overshoots
            s = At1(Sides("'s':{'layers':['L'],'points':[[148,148,0,10]],'radius':45}")); L = s.Rig.Layers[0]; v = s.Vertices(L); float steep = 0, most = 0, least = 0;
            for (int t = 0; t < L.Tris.Length; t += 3) for (int e = 0; e < 3; e++)
            {
                int a = L.Tris[t + e], b = L.Tris[t + (e + 1) % 3]; float da = v[2 * a + 1] - L.Rest[2 * a + 1], db = v[2 * b + 1] - L.Rest[2 * b + 1], dx = L.Rest[2 * a] - L.Rest[2 * b], dy = L.Rest[2 * a + 1] - L.Rest[2 * b + 1];
                steep = Math.Max(steep, Math.Abs(da - db) / MathF.Sqrt(dx * dx + dy * dy)); most = Math.Max(most, da); least = Math.Min(least, da);
            }
            Ok("no jump between neighbours", steep > 0.3f && steep < 2.11f * 10 / 45, $"{steep}"); Near("no more than the point", most, 10, 1e-3f); Near("no swing back", least, 0, 1e-3f);
            // a row of points that move alike carries what is between them along; the radius is found by itself: twice the 24px between neighbours
            s = At1(Sides("'s':{'layers':['L'],'points':[[112,148,6,0],[136,148,6,0],[160,148,6,0],[184,148,6,0]]}")); foreach (int x in new[] { 118, 124, 130, 148, 172 }) Near($"between points, {x}", Goes(s, 0, x, 148)[0], 6, 0.7f);
            Ok("default radius, inside", Goes(s, 0, 136, 112)[0] > 0.05f); Is("default radius, outside", Goes(s, 0, 136, 196), 0, 0, 0);
            s = At1(Sides("'s':{'layers':['L'],'points':[[148,148,10,0]]}")); Ok("a lone point reaches four times its move", Goes(s, 0, 148, 118)[0] > 0.1f && Goes(s, 0, 148, 106)[0] == 0); Ok("and does not fold", !Program.Folded(s).Any());

            // values: proportional, also below 0 and above 1; shapes add up with each other and with a warp
            string two = five + ",'t':{'layers':['L','R'],'points':[[160,136,4,4],[202,148,-6,7]],'radius':70},'d':{'vertices':{'L':[[160,136,1,-2]]}}", warp = ",'warps':{'w':{'from':[[100,150],[304,150]],'to':[[100,155],[304,155]],'follow':['L']}}";
            foreach (float k in new[] { -0.5f, 0.25f, 2 }) Is($"at {k}", Goes(At1(Sides(two, J(warp)), "s", k), 0, 130, 130), 8 * k, -3 * k);
            s = Make(Sides(two, J(warp))); s.Set("s", 1); s.Set("t", -1); s.Set("d", 2); s.Set("w", 1); s.Update(0.02f); Is("sum", Goes(s, 0, 160, 136), -5 - 4 + 2, 2 - 4 - 4 + 5);
            s = Make(Sides(two)); s.Set("a.rot", 90); s.Set("t", 1); s.Update(0.02f); var l = s.Rig.Layers[0]; int at = Vertex(l, 160, 136); var want = At(s, "a", 164, 140); Is("the bone turns the shaped picture", new[] { s.Vertices(l)[2 * at], s.Vertices(l)[2 * at + 1] }, want[0], want[1]);

            // neighbours that list the same shape stay joined along their edge, even when one has a finer mesh
            s = At1(Sides(two, "", "3"), "t"); int joined = 0; float gap = 0;
            for (int y = 100; y <= 202; y += 6) { var p = Goes(s, 0, 202, y); var q = Goes(s, 1, 202, y); gap = Math.Max(gap, Math.Abs(p[0] - q[0]) + Math.Abs(p[1] - q[1])); if (p[0] != 0) joined++; }
            Ok("joined along the edge", gap < 1e-4f && joined > 12, $"{gap}px, {joined} rows move");

            // the vertices form moves one vertex, the nearest
            s = At1(Sides("'s':{'vertices':{'R':[[251,150,5,-4]]}}")); var R = s.Rig.Layers[1]; v = s.Vertices(R); Is("the nearest vertex", Goes(s, 1, 250, 148), 5, -4);
            Ok("and no other", Enumerable.Range(0, R.Count).Count(i => v[2 * i] != R.Rest[2 * i] || v[2 * i + 1] != R.Rest[2 * i + 1]) == 1 && s.Rig.Layers[0].Shapes.Count == 0);
            s = At1(Sides("'s':{'layers':['L'],'points':[[148,148,3,0]],'radius':40,'vertices':{'L':[[148,148,0,2]]}}")); Is("both forms add up", Goes(s, 0, 148, 148), 3, 2); Is("around it only the points", Goes(s, 0, 154, 148), Goes(s, 0, 142, 148)[0], 0);

            // with a turning volume the shape comes first, and depth stays that of the place in the picture
            string round = J("'bones':{'a':{'at':[202,202],'volume':{'center':[202,151],'radius':[110,90,70]}}}"); s = Make(Sides(two, "", "6", round)); s.Set("t", 1); s.Set("a.turn", 25); s.Set("a.rot", 30); s.Set("a.x", 12); s.Update(0.02f);
            l = s.Rig.Layers[0]; at = Vertex(l, 160, 136); float z = l.Z[4 * at], rx = 164 - 202, turned = rx * MathF.Cos(25 * MathF.PI / 180) + z * MathF.Sin(25 * MathF.PI / 180) + 202; var m = s.World[0];
            Ok("depth of the original place", Math.Abs(z - s.Rig.Bones[0].Volume.Z(160, 136)) < 1e-3f && z > 10); Is("volume and bone", new[] { s.Vertices(l)[2 * at], s.Vertices(l)[2 * at + 1] }, m.X(turned, 140), m.Y(turned, 140), 0.01f);

            // keys in a clip and a control drive it like any channel
            string moves = ",'controls':{'sad':{'range':[0,2],'drive':{'s':0.5}}},'clips':{'c':{'length':2,'tracks':{'s':{'keys':[[0,0],[1,1,'linear'],[1.5,0.4]]}}}}";
            s = Make(Sides(five, J(moves))); s.Play("c"); foreach (var (t, k) in new[] { (0f, 0f), (1f, 1f), (1.25f, 0.7f), (1.5f, 0.4f) }) { s.Settle(t); Is($"clip at {t}", Goes(s, 0, 130, 130), 8 * k, -3 * k); }
            s = At1(Sides(five, J(moves)), "sad", 9); Is("control", Goes(s, 0, 130, 130), 8, -3); Ok("span", Program.Span(s.Rig, "s") == (0, 1));
            long before = GC.GetAllocatedBytesForCurrentThread(); for (int i = 0; i < 100; i++) { s.Update(1 / 60f); foreach (var x in s.Rig.Layers) s.Vertices(x); } Near("no allocation", GC.GetAllocatedBytesForCurrentThread() - before, 0, 0);

            // from an atlas, without pixels, every offset is the same to the bit
            var real = Load(Sides(two)); string text = "{\"woora\":1,\"canvas\":[400,400]," + Sides(two) + "}"; var packed = Atlas.Load(Atlas.Pack(real, n => Img.Px).ToJson()).LoadRig(text);
            Ok("same shapes from an atlas", packed.Ok && real.Layers.Zip(packed.Layers, (a, b) => a.Shapes.Count == b.Shapes.Count && a.Shapes.Zip(b.Shapes, (p, q) => p.Channel == q.Channel && p.At.SequenceEqual(q.At) && p.Dx.SequenceEqual(q.Dx) && p.Dy.SequenceEqual(q.Dy)).All(e => e)).All(e => e) && packed.Layers[0].Shapes.Count == 3, string.Join(" | ", packed.Issues));

            // as many points as are allowed, on a grid, all met
            var many = Enumerable.Range(0, 256).Select(i => new[] { 100f + 6 * (i % 16), 100 + 6 * (i / 16), i * 7 % 5 - 2, i * 11 % 7 - 3 }).ToList(); s = At1(Sides("'s':{'layers':['L'],'points':" + P(many) + ",'radius':60}"));
            float off = 0; foreach (var q in many) { var g = Goes(s, 0, q[0], q[1]); off = Math.Max(off, Math.Abs(g[0] - q[2]) + Math.Abs(g[1] - q[3])); } Near("256 points are met", off, 0, 1e-3f);

            // folds are found, also on a layer with a warp, whose own folds are on purpose
            string sharp = "'s':{'vertices':{'L':[[148,148,20,0]]}}"; s = At1(Sides(sharp)); Ok("a fold is found", Program.Folded(s).Single().l.Name == "L"); s = At1(Sides(sharp, J(warp))); Ok("under a warp", !Program.Folded(s).Any() && Program.Folded(s, true).Single().l.Name == "L");

            // a whole picture turned over is a mirror, not a fold, whether a bone turns it or the layer's own scale does
            string Say(Skel q) => string.Join(" | ", Program.Folded(q).Select(f => $"{f.l.Name}: {f.bad} triangles"));
            s = Make(Sides(sharp)); s.Set("a.sx", -2); s.Update(0.02f); Ok("a bone that mirrors is no fold", !Program.Folded(s).Any(), Say(s));
            s.Set("s", 1); s.Update(0.02f); Ok("and a real fold inside it is still found", Program.Folded(s).Single().l.Name == "L", Say(s));
            s = Make(Sides(sharp)); s.Set("L.scaleX", -2); s.Update(0.02f); Ok("the layer's own mirror is no fold", !Program.Folded(s).Any(), Say(s));
            s.Set("a.sx", -2); s.Update(0.02f); Ok("nor is one mirror undoing the other", !Program.Folded(s).Any(), Say(s));
            s.Set("s", 1); s.Update(0.02f); Ok("and a fold shows through both", Program.Folded(s).Single().l.Name == "L", Say(s));

            // messages
            void Bad(string what, string shapes, string path, string says, string more = "") => Error(what, Sides(shapes, J(more)), path, says);
            void Odd(string what, string shapes, string path, string says) { var r = Load(Sides(shapes)); Ok(what, r.Ok && r.Issues.Count == 1 && r.Issues[0].Path == path && (r.Issues[0].Message + r.Issues[0].Hint).Contains(says), "got: " + string.Join(" | ", r.Issues)); }
            string pts = "'points':[[148,148,0,6]]";
            Bad("neither form", "'s':{}", "shapes.s", "points or vertices is required"); Bad("not an object", "'s':[[1,2,3,4]]", "shapes.s", "points or vertices is required"); Bad("unknown key", "'s':{'layers':['L']," + pts + ",'radus':9}", "shapes.s", "radus");
            Bad("shared name", "'a':{'layers':['L']," + pts + "}", "shapes.a", "already used"); Bad("shared with a warp", "'w':{'layers':['L']," + pts + "}", "shapes.w", "already used at warps.w", warp); Bad("same shape twice", "'s':{'layers':['L']," + pts + "},'s':{'layers':['L']," + pts + "}", "shapes", "appears twice");
            Bad("points without layers", "'s':{" + pts + "}", "shapes.s.layers", "layers is required"); Bad("no layers", "'s':{'layers':[]," + pts + "}", "shapes.s.layers", "empty"); Bad("misspelled layer", "'s':{'layers':['l']," + pts + "}", "shapes.s.layers[0]", "did you mean \"L\""); Bad("layer twice", "'s':{'layers':['L','L']," + pts + "}", "shapes.s.layers[1]", "twice");
            Bad("no points", "'s':{'layers':['L'],'points':[]}", "shapes.s.points", "empty"); Bad("short point", "'s':{'layers':['L'],'points':[[148,148,0]]}", "shapes.s.points[0]", "[x, y, dx, dy]"); Bad("null point", "'s':{'layers':['L'],'points':[null]}", "shapes.s.points[0]", "[x, y, dx, dy]");
            Bad("same place", "'s':{'layers':['L'],'points':[[148,148,0,6],[120,120,0,0],[148,148.2,0,0]]}", "shapes.s.points[2]", "same place as shapes.s.points[0]"); Bad("radius 0", "'s':{'layers':['L'],'radius':0," + pts + "}", "shapes.s.radius", "out of range");
            Bad("too many", "'s':{'layers':['L'],'points':" + P(Enumerable.Range(0, 257).Select(i => new[] { i, 0f, 0, 1 })) + "}", "shapes.s.points", "up to 256"); Bad("radius without points", "'s':{'radius':9,'vertices':{'L':[[148,148,1,1]]}}", "shapes.s.radius", "only for points");
            Bad("no vertices", "'s':{'vertices':{}}", "shapes.s.vertices", "empty"); Bad("no vertex", "'s':{'vertices':{'L':[]}}", "shapes.s.vertices.L", "lists no vertex"); Bad("misspelled layer of vertices", "'s':{'vertices':{'l':[[148,148,1,1]]}}", "shapes.s.vertices.l", "did you mean \"L\"");
            Bad("far from any vertex", "'s':{'vertices':{'L':[[211,148,1,1]]}}", "shapes.s.vertices.L[0]", "nearest one is at (202, 148)"); Ok("one cell away is near", Load(Sides("'s':{'vertices':{'L':[[207.9,148,1,1]]}}")).Ok); Bad("one vertex twice", "'s':{'vertices':{'L':[[148,148,1,1],[149,147,1,1]]}}", "shapes.s.vertices.L[1]", "same vertex as shapes.s.vertices.L[0]");
            Odd("off the layers", "'s':{'layers':['L'],'points':[[148,30,0,6]],'radius':40}", "shapes.s.layers[0]", "moves no part of layer \"L\": its nearest vertex is 70px"); Odd("only pins", "'s':{'layers':['L'],'points':[[148,148,0,0]]}", "shapes.s", "every dx and dy is 0"); Odd("still vertex", "'s':{'vertices':{'L':[[148,148,0,0]]}}", "shapes.s", "every dx and dy is 0");
            Odd("points too close for the radius", "'s':{'layers':['L'],'points':[[142,148,-6,0],[154,148,6,0]],'radius':300}", "shapes.s.points", "only 12px apart"); Odd("mesh too coarse", "'s':{'layers':['L'],'points':[[145,145,12,0]],'radius':11}", "shapes.s.points", "\"mesh\": 4");
            Ok("nothing to say about a good shape", Load(Sides(two)).Issues.Count == 0, string.Join(" | ", Load(Sides(two)).Issues));
        }
    }
}
