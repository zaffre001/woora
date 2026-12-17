// Lattices: grids of handles that layers, bones and other lattices bend with.
using System;
using System.Linq;

namespace Woora.Tests
{
    static partial class Tests
    {
        static void LatticeTests()
        {
            string J(string s) => s.Replace('\'', '"');
            // the picture is 100 x 100 at (100,100); a lattice of 4 x 4 cells of 25 px lies on it
            string L(string name, string more = "") => "{'name':'" + name + "','image':'x.png','at':[100,100],'bind':'a','mesh':5" + more + "}";
            string Body(string lattices, string layers = null, string more = "") => Bones + J(",'layers':[" + (layers ?? L("L")) + "],'controls':{'u':{'range':[-1,1],'drive':{}},'v':{'range':[-1,1],'drive':{}}" + more + "},'lattices':{" + lattices + "}");
            string G(string name, string keys, string by = "'u'", string more = "'layers':['L'],", string box = "[100,100,100,100]", string size = "[4,4]") => "'" + name + "':{'by':" + by + ",'box':" + box + ",'size':" + size + "," + more + "'keys':[" + keys + "]}";
            Skel At(string body, params (string n, float v)[] set) { var q = Make(body); foreach (var (n, v) in set) q.Set(n, v); q.Update(0.02f); return q; }
            (float x, float y) Goes(Skel s, float x, float y, string layer = "L") { var l = s.Rig.Layers.Find(q => q.Name == layer); int k = Enumerable.Range(0, l.Count).OrderBy(i => Math.Abs(l.Rest[2 * i] - x) + Math.Abs(l.Rest[2 * i + 1] - y)).First(); var v = s.Vertices(l); return (v[2 * k] - l.Rest[2 * k] + x, v[2 * k + 1] - l.Rest[2 * k + 1] + y); }
            void Is(string what, (float x, float y) p, float x, float y, float tol = 0.02f) => Ok(what, Math.Abs(p.x - x) <= tol && Math.Abs(p.y - y) <= tol, $"got {p.x}, {p.y}, want {x}, {y}");
            // where a lattice of the rig takes a place, with nothing else in between
            (float x, float y) Bent(Skel s, string name, float x, float y) { var g = s.Rig.Lattices.Find(q => q.Name == name); s.Bend(g, ref x, ref y); return (x, y); }

            // a handle goes where it is told, half way at half the value, and leaves the next ones where they are
            string one = G("g", "{'at':1,'move':{'2,2':[10,-6]}}"); var s = At(Body(one)); Is("at rest", Bent(s, "g", 150, 150), 150, 150); s = At(Body(one), ("u", 1));
            Is("a handle", Bent(s, "g", 150, 150), 160, 144); Is("its neighbour", Bent(s, "g", 175, 150), 175, 150); Is("the other neighbour", Bent(s, "g", 150, 125), 150, 125); s = At(Body(one), ("u", 0.5f)); Is("half way", Bent(s, "g", 150, 150), 155, 147); s = At(Body(one), ("u", -1)); Is("no look on the other side", Bent(s, "g", 150, 150), 150, 150);
            s = At(Body(one), ("u", 1)); var lv = Goes(s, 150, 150); Ok("the layer bends with it", lv.x > 158 && lv.y < 146, $"{lv}");

            // rows, columns and all of them add up
            s = At(Body(G("g", "{'at':1,'move':{'*,*':[3,0],'1,*':[0,4],'1,2':[5,5]}}")), ("u", 1)); Is("all", Bent(s, "g", 200, 200), 203, 200); Is("a column", Bent(s, "g", 125, 100), 128, 104); Is("and a handle on top", Bent(s, "g", 125, 150), 133, 109 + 50);

            // what is even stays even, up to the edge and between the handles: a stretch by 10 % and a slant
            string even = string.Join(",", Enumerable.Range(0, 25).Select(i => $"'{i % 5},{i / 5}':[{2.5f * (i % 5) + 1.5f * (i / 5)},{-1f * (i % 5)}]")); s = At(Body(G("g", "{'at':1,'move':{" + even + "}}")), ("u", 1)); float off = 0;
            for (float x = 100; x <= 200; x += 7) for (float y = 100; y <= 200; y += 9) { var p = Bent(s, "g", x, y); off = Math.Max(off, Math.Abs(p.x - x - 0.1f * (x - 100) - 0.06f * (y - 100)) + Math.Abs(p.y - y + 0.04f * (x - 100))); } Ok("even moves stay even", off < 1e-3f, $"{off}");
            Is("beyond the edge as on it", Bent(s, "g", 260, 150), 273, 146);
            // no crease where cells meet
            s = At(Body(one), ("u", 1)); float Slope(float x) { var a = Bent(s, "g", x - 0.05f, 150); var b = Bent(s, "g", x + 0.05f, 150); return (b.y - a.y) / 0.1f; } Ok("smooth across a handle", Math.Abs(Slope(124.8f) - Slope(125.2f)) < 0.03f && Math.Abs(Slope(149.8f) - Slope(150.2f)) < 0.03f, $"{Slope(124.8f)} {Slope(125.2f)}");

            // stacked: the inner one bends first, and the outer one takes the result where it is by then
            string outer = G("out", "{'at':1,'move':{'0,*':[0,0],'1,*':[20,0]}}", "'v'", "", "[100,100,200,100]", "[1,1]"), inner = G("in", "{'at':1,'move':{'*,*':[40,0]}}", "'u'", "'in':'out','layers':['L'],");
            foreach (var text in new[] { outer + "," + inner, inner + "," + outer })
            {
                s = At(Body(text), ("u", 1), ("v", 1)); Is("stacked", Goes(s, 160, 150), 160 + 40 + 20 * 0.5f, 150, 0.3f); s = At(Body(text), ("v", 1)); Is("only the outer one", Goes(s, 160, 150), 166, 150, 0.3f); s = At(Body(text), ("u", 1)); Is("only the inner one", Goes(s, 160, 150), 200, 150);
            }
            s = At(Body(outer + "," + inner), ("u", 1), ("v", 1)); s.LatticePoint(s.Rig.Lattices.Find(g => g.Name == "in"), 2, out float hx, out float hy); Is("handles of the inner one are carried along", (hx, hy), 150 + 40 + 9, 100);

            // bones: what hangs there comes along
            s = At(Body(G("g", "{'at':1,'move':{'4,0':[7,-9]}}", "'u'", "'layers':['L'],'bones':['b'],"), L("L") + ",{'name':'M','image':'x.png','at':[180,60],'bind':'b'}"), ("u", 1)); Is("a bone", (Tests.At(s, "b", 200, 100)[0], Tests.At(s, "b", 200, 100)[1]), 207, 91); Is("and its layer", Goes(s, 230, 110, "M"), 237, 101);
            // two controls, mirror and spring are those of forms
            s = At(Body(G("g", "{'at':[1,0],'move':{'0,0':[8,0]}},{'at':[0,1],'move':{'0,0':[0,8]}}", "['u','v']")), ("u", 1), ("v", 1)); Is("a corner adds up", Bent(s, "g", 100, 100), 108, 108); Ok("and says so", s.Rig.Forms[0].Nodes.Contains(FormNode.Sum));
            s = At(Body(G("g", "{'at':[1,0,0],'move':{'0,0':[8,0]}},{'at':[0,1,0],'move':{'0,0':[0,8]}},{'at':[0,0,1],'move':{'0,0':[2,2]}}", "['u','v','w']"), more: ",'w':{'range':[-1,1],'drive':{}}"), ("u", 1), ("v", 1), ("w", 1)); Is("three add up", Bent(s, "g", 100, 100), 110, 110);
            s = At(Body(G("g", "{'at':1,'move':{'0,1':[8,3]}}", "'u'", "'layers':['L'],'mirror':true,")), ("u", -1)); Is("mirrored", Bent(s, "g", 200, 125), 192, 128); Is("and not here", Bent(s, "g", 100, 125), 100, 125);
            s = Make(Body(G("g", "{'at':1,'move':{'2,2':[10,0]}}", "'u'", "'layers':['L'],'spring':{'freq':2,'damping':0.2},"))); s.Update(0.02f); s.Set("u", 0.5f); s.Update(0.02f); float first = Bent(s, "g", 150, 150).x, high = 0; for (int i = 0; i < 60; i++) { s.Update(0.02f); high = Math.Max(high, Bent(s, "g", 150, 150).x); } Ok("a spring lags and overshoots", first < 153 && high > 156, $"{first} {high}");

            s = Make(Body(outer + "," + inner)); s.Update(0.02f); long before = GC.GetAllocatedBytesForCurrentThread(); for (int i = 0; i < 100; i++) { s.Set("u", i / 100f); s.Set("v", i / 100f); s.Update(0.01f); s.Vertices(s.Rig.Layers[0]); } Ok("no memory per frame", GC.GetAllocatedBytesForCurrentThread() == before);

            string k1 = "{'at':1,'move':{'0,0':[1,0]}}"; Error("a circle", Body(G("p", k1, "'u'", "'in':'q',") + "," + G("q", k1, "'u'", "'in':'p',")), "lattices.q.in", "circle"); Error("unknown outer lattice", Body(G("p", k1, "'u'", "'in':'qq',")), "lattices.p.in", "no lattice named");
            Error("a handle that is not there", Body(G("g", "{'at':1,'move':{'5,0':[1,0]}}")), "lattices.g.keys[0].move.5,0", "from \"0,0\" to \"4,4\""); Error("a layer in two lattices", Body(G("p", k1) + "," + G("q", k1)), "lattices.q.layers[0]", "already"); Error("no box", Body("'g':{'by':'u','layers':['L'],'keys':[" + k1 + "]}"), "lattices.g.box", "box is required");
            Error("a layer and its bone", Body(G("g", k1, "'u'", "'layers':['L'],'bones':['a'],")), "lattices.g.layers[0]", "move twice"); Error("also across lattices", Body(G("p", k1, "'u'", "'bones':['a'],") + "," + G("q", k1, "'u'", "'in':'p','layers':['L'],")), "lattices.q.layers[0]", "move twice"); Error("a size that is not whole", Body(G("g", k1, "'u'", "'layers':['L'],", "[100,100,100,100]", "[2.5,2]")), "lattices.g.size", "whole numbers");
            Ok("a coarse mesh", Load(Body(G("g", k1, size: "[16,16]"), L("L").Replace("'mesh':5", "'mesh':30"))).Issues.Any(i => i.Message.Contains("too coarse for this lattice"))); Ok("an empty lattice", Load(Body(G("g", k1, "'u'", ""))).Issues.Any(i => i.Message.Contains("nothing is in this lattice"))); Ok("a layer outside", Load(Body(G("g", k1, box: "[300,300,50,50]"))).Issues.Any(i => i.Message.Contains("lies outside")));
        }
    }
}
