// Looks on a grid of one to three controls.
using System;
using System.Collections.Generic;
using System.Linq;
using Woora.Cli;

namespace Woora.Tests
{
    static partial class Tests
    {
        static void FormTests()
        {
            string J(string s) => s.Replace('\'', '"');
            // two pictures side by side with a vertex on every 6th pixel: L from (100,100) to (202,202), R from (202,100) to (304,202). turn and nod move nothing by themselves
            const string Two = "'turn':{'range':[-20,20],'drive':{}},'nod':{'range':[-10,10],'drive':{}}", Pts = "'points':{'p':[130,130],'q':[172,154],'pin':[148,178]}";
            string Sheet(string forms, string more = "", string bones = null, string controls = Two, string bind = "'a'") => (bones ?? Bones) + J(",'layers':[{'name':'L','at':[101,101],'bind':" + bind + ",'mesh':6},{'name':'R','at':[203,101],'bind':'a','mesh':6}],'controls':{" + controls + "},'forms':{" + forms + "}" + more);
            int Vertex(Layer l, float x, float y) => Enumerable.Range(0, l.Count).OrderBy(i => Math.Abs(l.Rest[2 * i] - x) + Math.Abs(l.Rest[2 * i + 1] - y)).First();
            float[] Goes(Skel s, float x, float y, int layer = 0) { var l = s.Rig.Layers[layer]; int i = Vertex(l, x, y); var v = s.Vertices(l); return new[] { v[2 * i] - l.Rest[2 * i], v[2 * i + 1] - l.Rest[2 * i + 1] }; }
            Skel With(string body, params (string n, float v)[] set) { var q = Make(body); foreach (var (n, v) in set) q.Set(n, v); q.Update(0.02f); return q; }
            void Is(string what, float[] p, float x, float y, float tol = 2e-3f) => Ok(what, Math.Abs(p[0] - x) <= tol && Math.Abs(p[1] - y) <= tol, $"got {p[0]}, {p[1]}, want {x}, {y}");

            // one control: each look is met exactly, straight lines between them, held past the last one, and 0 is the picture
            string one = "'f':{'by':'turn','layers':['L']," + Pts + ",'radius':40,'keys':[{'at':10,'move':{'p':[8,-2],'q':[0,4]}},{'at':20,'move':{'p':[10,6]}},{'at':-10,'move':{'p':[-3,1]}}]}";
            var s = Make(Sheet(one)); var L = s.Rig.Layers[0]; Ok("0 is the picture", s.Vertices(L).SequenceEqual(L.Rest)); Ok("stops", s.Rig.Forms[0].Stops[0].SequenceEqual(new[] { -10f, 0, 10, 20 }) && s.Rig.Forms[0].Stops[1].SequenceEqual(new[] { 0f }));
            foreach (var (t, x, y) in new[] { (10f, 8f, -2f), (20, 10, 6), (-10, -3, 1), (5, 4, -1), (15, 9, 2), (-2.5f, -0.75f, 0.25f), (-18, -3, 1) }) Is($"turn {t}", Goes(With(Sheet(one), ("turn", t)), 130, 130), x, y);
            s = With(Sheet(one), ("turn", 10)); Is("the other point", Goes(s, 172, 154), 0, 4); Is("a point that is not named is held", Goes(s, 148, 178), 0, 0); Is("nothing beyond the radius", Goes(s, 100, 202), 0, 0, 0); Ok("a layer that is not listed stays", s.Rig.Layers[1].Forms.Count == 0);
            s.FormPoint(s.Rig.Forms[0], 0, out float px, out float py); Is("the point itself", new[] { px, py }, 8, -2);

            // two controls: the written corner, its straight blend, and corners put together from a row and a column
            string two = "'f':{'by':['turn','nod'],'layers':['L']," + Pts + ",'radius':40,'keys':[{'at':[20,0],'move':{'p':[8,0]}},{'at':[0,10],'move':{'p':[0,6]}},{'at':[0,-10],'move':{'p':[1,-4]}},{'at':[20,10],'move':{'p':[2,12]}}]}";
            Is("written corner", Goes(With(Sheet(two), ("turn", 20), ("nod", 10)), 130, 130), 2, 12); Is("middle of the cell", Goes(With(Sheet(two), ("turn", 10), ("nod", 5)), 130, 130), (8 + 0 + 2) / 4f, (0 + 6 + 12) / 4f);
            Is("corner from row and column", Goes(With(Sheet(two), ("turn", 20), ("nod", -10)), 130, 130), 9, -4); Is("a side without a look", Goes(With(Sheet(two), ("turn", -20), ("nod", 10)), 130, 130), 0, 6);
            s = Make(Sheet(two)); Ok("which are written", s.Rig.Forms[0].Nodes.SequenceEqual(new[] { FormNode.Written, FormNode.Sum, FormNode.Rest, FormNode.Written, FormNode.Written, FormNode.Written }));
            s = Make(Sheet("'f':{'by':['turn','nod'],'layers':['L']," + Pts + ",'radius':40,'keys':[{'at':[20,0],'move':{'p':[8,0]}},{'at':[10,10],'move':{'p':[0,6]}}]}")); Ok("a stop that only a corner has", s.Rig.Forms[0].Stops[0].SequenceEqual(new[] { 0f, 10, 20 })); s.Set("turn", 10); s.Update(0.02f); Is("lies on the line between its neighbours", Goes(s, 130, 130), 4, 0);
            // smooth over the edges of a cell: no jump anywhere on the way
            s = Make(Sheet(two)); float jump = 0; var was = Goes(s, 130, 130); for (int i = 1; i <= 400; i++) { s.Set("turn", 22 * MathF.Sin(i * MathF.PI / 100)); s.Set("nod", 11 * MathF.Cos(i * MathF.PI / 130) - 11); s.Update(0); var g = Goes(s, 130, 130); jump = Math.Max(jump, Math.Abs(g[0] - was[0]) + Math.Abs(g[1] - was[1])); was = g; } Ok("no jump", jump < 0.6f, $"{jump}");

            // three controls: what is written, the straight mix of eight corners, and places put together from what each two do
            const string Three = Two + ",'tilt':{'range':[-30,30],'drive':{}}"; string F3(string keys, string more = "") => "'f':{'by':['turn','nod','tilt'],'layers':['L']," + Pts + ",'radius':40" + more + ",'keys':[" + keys + "]}";
            Skel At3(string form, float u, float v, float w) { var q = Make(Sheet(form, controls: Three)); q.Set("turn", u); q.Set("nod", v); q.Set("tilt", w); q.Update(0.02f); return q; }
            const string Axes3 = "{'at':[20,0,0],'move':{'p':[8,0]}},{'at':[0,10,0],'move':{'p':[0,6]}},{'at':[0,0,30],'move':{'p':[1,2]}}", Pairs3 = ",{'at':[20,10,0],'move':{'p':[2,12]}},{'at':[20,0,30],'move':{'p':[5,5]}}";
            Is("three add up", Goes(At3(F3(Axes3), 20, 10, 30), 130, 130), 9, 8); Is("two of three as a sum", Goes(At3(F3(Axes3), 0, 10, 30), 130, 130), 1, 8); Is("the third alone, half way", Goes(At3(F3(Axes3), 0, 0, 15), 130, 130), 0.5f, 1);
            Is("from what each two do", Goes(At3(F3(Axes3 + Pairs3), 20, 10, 30), 130, 130), 2 + 5 + 1 - 8 - 0 - 1, 12 + 5 + 8 - 0 - 6 - 2); Is("a pair as written", Goes(At3(F3(Axes3 + Pairs3), 20, 0, 30), 130, 130), 5, 5);
            string full = F3(Axes3 + Pairs3 + ",{'at':[20,10,30],'move':{'p':[-7,3]}}"); Is("all three as written", Goes(At3(full, 20, 10, 30), 130, 130), -7, 3); Is("the middle of eight", Goes(At3(full, 10, 5, 15), 130, 130), (0 + 8 + 0 + 2 + 1 + 5 + 1 - 7) / 8f, (0 + 0 + 6 + 12 + 2 + 5 + 8 + 3) / 8f);
            s = At3(full, 10, 5, 15); s.FormPoint(s.Rig.Forms[0], 0, out px, out py); Is("the point goes with it", new[] { px, py }, 1.25f, 4.5f); Ok("nodes of three", s.Rig.Forms[0].Count == 8 && s.Rig.Forms[0].Nodes.SequenceEqual(new[] { FormNode.Rest, FormNode.Written, FormNode.Written, FormNode.Written, FormNode.Written, FormNode.Written, FormNode.Sum, FormNode.Written }));
            Ok("corners of three", Program.Corners(s.Rig).Select(c => c.Length).SequenceEqual(new[] { 2, 2, 2, 3 }));
            jump = 0; s = Make(Sheet(full, controls: Three)); was = Goes(s, 130, 130); for (int i = 1; i <= 400; i++) { s.Set("turn", 22 * MathF.Sin(i * MathF.PI / 100)); s.Set("nod", 11 * MathF.Sin(i * MathF.PI / 130)); s.Set("tilt", 33 * MathF.Sin(i * MathF.PI / 170)); s.Update(0); var g = Goes(s, 130, 130); jump = Math.Max(jump, Math.Max(Math.Abs(g[0] - was[0]), Math.Abs(g[1] - was[1]))); was = g; }
            Ok("three are smooth", jump < 2, $"{jump}");
            string mir3 = F3("{'at':[20,10,30],'move':{'p':[6,4]}},{'at':[0,0,30],'move':{'p':[3,1]}}", ",'mirror':151"); s = At3(mir3, -20, 10, 30); Ok("only the first is mirrored", s.Rig.Forms[0].Nodes.Count(x => x == FormNode.Mirrored) == 1 && s.Rig.Forms[0].Stops[2].SequenceEqual(new[] { 0f, 30 })); Is("mirrored with three", Goes(s, 172, 130), -6, 4);
            var sprung = Make(Sheet(F3(Axes3, ",'spring':{'freq':3,'damping':0.5}"), controls: Three)); sprung.Settle(); sprung.Set("tilt", 30); sprung.Update(0.05f); float late = Goes(sprung, 130, 130)[1]; Ok("the third lags too", late > 0.01f && late < 1.9f, $"{late}"); sprung.Settle(); Is("and gets there", Goes(sprung, 130, 130), 1, 2);

            // mirror: the other side follows, a look that is written wins, and the nod alone is not mirrored
            string mirrored = "'f':{'by':['turn','nod'],'layers':['L','R'],'mirror':202,'points':{'p':[172,130],'c':[202,160]},'radius':50,'keys':[{'at':[20,0],'move':{'p':[8,-2],'c':[5,1]}},{'at':[20,10],'move':{'p':[3,3]}},{'at':[0,10],'move':{'p':[1,4]}}MORE]}", plain = mirrored.Replace("MORE", "");
            s = With(Sheet(plain), ("turn", -20)); Is("mirrored point", Goes(s, 232, 130, 1), -8, -2); Is("on the line", Goes(s, 202, 160), -5, 1); var a = Goes(With(Sheet(plain), ("turn", 20)), 154, 142); Is("every vertex", Goes(s, 250, 142, 1), -a[0], a[1], 1e-3f);
            Is("mirrored corner", Goes(With(Sheet(plain), ("turn", -20), ("nod", 10)), 232, 130, 1), -3, 3); s = With(Sheet(plain), ("nod", 10)); Is("nod as written", Goes(s, 172, 130), 1, 4);
            Is("a written look wins", Goes(With(Sheet(mirrored.Replace("MORE", ",{'at':[-20,0],'move':{'p':[7,7]}}")), ("turn", -20)), 172, 130), 7, 7);

            // by a channel, also one that a control drives; forms add up with each other, with shapes and with the bone
            string round = J("'bones':{'a':{'at':[202,202],'volume':{'center':[202,151],'radius':[110,90,70]}}}"), drives = "'face':{'range':[-20,20],'drive':{'a.turn':1}}", byTurn = one.Replace("'turn'", "'a.turn'");
            s = With(Sheet(byTurn, "", round, drives), ("face", 10), ("a.rot", 30)); L = s.Rig.Layers[0]; int at = Vertex(L, 130, 130); float z = L.Z[4 * at], rad = 10 * MathF.PI / 180, tx = (138 - 202) * MathF.Cos(rad) + z * MathF.Sin(rad) + 202; var m = s.World[0];
            Is("before volume and bone", new[] { s.Vertices(L)[2 * at], s.Vertices(L)[2 * at + 1] }, m.X(tx, 128), m.Y(tx, 128), 0.01f);
            s = With(Sheet(one + ",'g':{'by':'nod','layers':['L'],'points':{'p':[130,130]},'radius':30,'keys':[{'at':10,'move':{'p':[1,1]}}]}", J(",'shapes':{'s':{'layers':['L'],'points':[[130,130,0,5]],'radius':30}}")), ("turn", 10), ("nod", 5), ("s", 1)); Is("sum", Goes(s, 130, 130), 8.5f, -2 + 0.5f + 5);

            // a bone or chain in the list is carried whole, with what hangs from it
            string hung = "'bones':{'a':{'at':[100,100]},'b':{'parent':'a','at':[130,130]},'c':{'parent':'b','at':[140,130]}},'chains':{'h':{'parent':'a','path':[[172,154],[172,200]],'bones':2}}".Replace('\'', '"'), carry = one.Replace("'layers':['L']", "'bones':['b','h']");
            s = With(Sheet(carry, "", hung, Two, "'c'"), ("turn", 10)); Is("layer of a child bone", Goes(s, 190, 190), 8, -2); Is("pivot", At(s, "b", 130, 130), 138, 128); Is("root of a chain", At(s, "h_1", 172, 154), 172, 158); Ok("listed", s.Rig.Forms[0].Bones.Select(b => s.Rig.Bones[b].Name).SequenceEqual(new[] { "b", "h_1" }));

            // a clip drives it through the control, without allocation, and an atlas gives the same to the bit
            s = Make(Sheet(two, J(",'clips':{'c':{'length':2,'tracks':{'turn':{'keys':[[0,0],[1,20,'linear'],[2,0]]},'nod':{'keys':[[0,0],[1,10,'linear'],[2,0]]}}}}"))); s.Play("c"); s.Settle(1); Is("clip", Goes(s, 130, 130), 2, 12); s.Settle(0.5f); Is("clip, half way", Goes(s, 130, 130), 2.5f, 4.5f);
            long before = GC.GetAllocatedBytesForCurrentThread(); for (int i = 0; i < 100; i++) { s.Update(1 / 60f); foreach (var x in s.Rig.Layers) s.Vertices(x); } Near("no allocation", GC.GetAllocatedBytesForCurrentThread() - before, 0, 0);
            string text = "{\"woora\":1,\"canvas\":[400,400]," + Sheet(plain) + "}"; var real = Load(Sheet(plain)); var packed = Atlas.Load(Atlas.Pack(real, n => Img.Px).ToJson()).LoadRig(text);
            Ok("same from an atlas", packed.Ok && real.Layers.Zip(packed.Layers, (p, q) => p.Forms.Count == 1 && q.Forms.Count == 1 && p.Forms[0].At.SequenceEqual(q.Forms[0].At) && p.Forms[0].Move.Zip(q.Forms[0].Move, (u, v) => u == null ? v == null : u.SequenceEqual(v)).All(e => e)).All(e => e), string.Join(" | ", packed.Issues));
            Ok("corners", Program.Corners(real).Select(c => (c[0].v, c[1].v)).SequenceEqual(new[] { (-20f, 10f), (20, 10) }));

            // messages
            void Bad(string what, string form, string path, string says, string bones = null, string bind = "'a'") => Error(what, Sheet("'f':{" + form + "}", "", bones, Two, bind), path, says);
            void Odd(string what, string form, string path, string says) { var r = Load(Sheet("'f':{" + form + "}")); Ok(what, r.Ok && r.Issues.Count == 1 && r.Issues[0].Path == path && (r.Issues[0].Message + r.Issues[0].Hint).Contains(says), "got: " + string.Join(" | ", r.Issues)); }
            string by = "'by':'turn',", on = "'layers':['L'],", r40 = ",'radius':40", key = ",'keys':[{'at':10,'move':{'p':[3,0]}}]", good = by + on + Pts + r40 + key;
            Ok("nothing to say about a good form", Load(Sheet("'f':{" + good + "}")).Issues.Count == 0, string.Join(" | ", Load(Sheet("'f':{" + good + "}")).Issues));
            Bad("no by", on + Pts + key, "forms.f.by", "by is required"); Bad("misspelled control", "'by':'trun'," + on + Pts + key, "forms.f.by", "did you mean \"turn\""); Bad("misspelled second", "'by':['turn','nodd']," + on + Pts + key, "forms.f.by[1]", "did you mean \"nod\""); Bad("four", "'by':['turn','nod','a.x','a.y']," + on + Pts + key, "forms.f.by", "one to three"); Bad("a third misspelled", "'by':['turn','nod','nod']," + on + Pts + key, "forms.f.by[2]", "twice"); Bad("at for three", "'by':['turn','nod','a.x']," + on + Pts + ",'keys':[{'at':[1,2],'move':{'p':[1,1]}}]", "forms.f.keys[0].at", "[turn, nod, a.x]");
            Bad("too many of three", "'by':['turn','nod','a.x']," + on + Pts + ",'keys':[" + string.Join(",", Enumerable.Range(1, 7).Select(i => "{'at':[" + i + "," + i + "," + i + "],'move':{'p':[1,1]}}")) + "]", "forms.f.keys", "8 x 8 x 8"); Bad("same twice", "'by':['turn','turn']," + on + Pts + ",'keys':[{'at':[10,0],'move':{'p':[3,0]}}]", "forms.f.by[1]", "twice");
            Bad("no layers", by + Pts + key, "forms.f.layers", "layers is required"); Bad("empty layers", by + "'layers':[]," + Pts + key, "forms.f.layers", "empty"); Bad("misspelled layer", by + "'layers':['l']," + Pts + key, "forms.f.layers[0]", "did you mean \"L\""); Bad("layer twice", by + "'layers':['L','L']," + Pts + key, "forms.f.layers[1]", "twice"); Bad("misspelled bone", by + "'bones':['bb']," + Pts + key, "forms.f.bones[0]", "did you mean \"b\""); Bad("bone twice", by + "'bones':['b','b']," + Pts + key, "forms.f.bones[1]", "twice");
            Bad("moved twice", by + "'layers':['L'],'bones':['b']," + Pts + key, "forms.f.layers[0]", "would move twice", hung, "'c'"); Bad("helper", by + "'bones':['z']," + Pts + key, "forms.f.bones[0]", "helper", Bones + J(",'helpers':{'z':{'parent':'a','at':[150,100],'place':{'b':0.5}}}"));
            Bad("IK limb", by + "'bones':['b']," + Pts + key, "forms.f.bones[0]", "IK limb", J("'bones':{'a':{'at':[0,0]},'b':{'parent':'a','at':[100,100],'tip':[200,100]},'t':{'at':[200,100]}},'ik':{'k':{'bones':['b'],'target':'t'}}"));
            Bad("no points", by + on.TrimEnd(',') + key, "forms.f.points", "points is required"); Bad("empty points", by + on + "'points':{}" + key, "forms.f.points", "empty"); Bad("short point", by + on + "'points':{'p':[1]}" + key, "forms.f.points.p", "a point [x, y]"); Bad("same place", by + on + "'points':{'p':[130,130],'o':[130,130.2]}" + key, "forms.f.points.o", "same place as points.p");
            Bad("no keys", by + on + Pts, "forms.f.keys", "keys is required"); Bad("empty keys", by + on + Pts + ",'keys':[]", "forms.f.keys", "empty"); Bad("no at", by + on + Pts + ",'keys':[{'move':{'p':[1,1]}}]", "forms.f.keys[0].at", "at is required"); Bad("at for two", "'by':['turn','nod']," + on + Pts + key, "forms.f.keys[0].at", "[turn, nod]"); Bad("at 0", by + on + Pts + ",'keys':[{'at':0,'move':{'p':[1,1]}}]", "forms.f.keys[0].at", "picture as drawn");
            Bad("same values", by + on + Pts + ",'keys':[{'at':5,'move':{'p':[1,1]}},{'at':5,'move':{'p':[2,1]}}]", "forms.f.keys[1].at", "forms.f.keys[0] is for the same"); Bad("no move", by + on + Pts + ",'keys':[{'at':5}]", "forms.f.keys[0].move", "move is required"); Bad("misspelled point", by + on + Pts + ",'keys':[{'at':5,'move':{'pn':[1,1]}}]", "forms.f.keys[0].move.pn", "did you mean \"p"); Bad("short move", by + on + Pts + ",'keys':[{'at':5,'move':{'p':3}}]", "forms.f.keys[0].move.p", "[dx, dy]");
            Bad("unknown key", good + ",'mirrir':3", "forms.f", "mirrir"); Error("shared name", Sheet("'a':{" + good + "}"), "forms.a", "already used"); Bad("too many looks", "'by':['turn','nod']," + on + Pts + ",'keys':[" + string.Join(",", Enumerable.Range(1, 9).Select(i => "{'at':[" + i + "," + i + "],'move':{'p':[1,1]}}")) + "]", "forms.f.keys", "10 x 10");
            Odd("out of reach", by + on + Pts + r40 + ",'keys':[{'at':30,'move':{'p':[3,0]}}]", "forms.f.keys[0].at", "never reaches 30"); Odd("moves nothing", by + on + Pts + r40 + ",'keys':[{'at':5,'move':{'p':[0,0]}}]", "forms.f.keys", "moves nothing"); Odd("layer out of reach", by + "'layers':['L','R']," + Pts + r40 + key, "forms.f.layers[1]", "never moves layer \"R\""); Odd("mesh too coarse", by + on + "'points':{'p':[145,145]},'radius':11,'keys':[{'at':5,'move':{'p':[12,0]}}]", "forms.f.points", "\"mesh\": 4");
            Odd("points too close for the radius", by + on + "'points':{'p':[142,148],'o':[154,148]},'radius':300,'keys':[{'at':5,'move':{'p':[-6,0],'o':[6,0]}}]", "forms.f.points", "only 12px apart");
        }
    }
}
