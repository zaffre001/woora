// Meshes written vertex by vertex, and forms that move those vertices and set channels of layers.
using System;
using System.Linq;
using Woora.Cli;

namespace Woora.Tests
{
    static partial class Tests
    {
        static void MeshTests()
        {
            string J(string s) => s.Replace('\'', '"');
            // a 40 x 20 picture, red on the left and blue on the right, shown as a square of 100 x 100 and turned by a quarter: its left edge is on top
            var pic = new Picture(40, 20); for (int i = 0; i < 800; i++) { pic.Px[4 * i + (i % 40 < 20 ? 0 : 2)] = 255; pic.Px[4 * i + 3] = 255; }
            Picture Of(string n) => pic; const string Square = "'points':[100,100,200,100,200,200,100,200],'uv':[0,20,0,0,40,0,40,20],'triangles':[0,1,2,0,2,3]";
            Rig Read(string mesh, string layer = "", string rest = "") => Rig.Load(J("{'woora':1,'canvas':[400,400],'bones':{'a':{'at':[100,100]},'b':{'parent':'a','at':[100,200]}},'layers':[{'name':'l','image':'l.png'" + layer + ",'mesh':{" + mesh + "}}]" + rest + "}"), i => Of(i).Alpha());
            Skel Fig(string mesh, string layer = "", string rest = "") { var r = Read(mesh, layer, rest); if (!r.Ok) throw new Exception(string.Join("\n", r.Issues)); return new Skel(r); }
            const string Bones = ",'bones':['a','b'],'weights':[[0,1],[0,3],[1,1],[0,0.5,1,1.5]]", Bind = ",'bind':'a'";
            int[] At(Skel s, int x, int y) { var p = new Raster(s.Rig, Of).Draw(s, new View { W = 400, H = 400, Scale = 1 }, null); return Enumerable.Range(0, 4).Select(k => (int)p.Px[4 * (y * 400 + x) + k]).ToArray(); }

            var f = Fig(Square, Bind); Ok("the picture is turned and stretched", At(f, 150, 120).SequenceEqual(new[] { 255, 0, 0, 255 }) && At(f, 150, 180).SequenceEqual(new[] { 0, 0, 255, 255 }) && At(f, 150, 210)[3] == 0 && At(f, 90, 150)[3] == 0);
            var plain = Fig("'points':[110,105,130,105,130,115],'triangles':[0,1,2]", ",'at':[100,100]" + Bind).Rig.Layers[0]; Ok("without uv the picture lies at at", plain.Uv.SequenceEqual(new float[] { 10, 5, 30, 5, 30, 15 }));
            f = Fig(Square + Bones); var l = f.Rig.Layers[0]; Ok("shares add up to 1, the largest first", l.Weight[4] == 1 && l.BoneIx[12] == 1 && Math.Abs(l.Weight[12] - 0.75f) < 1e-6f && Math.Abs(l.Weight[13] - 0.25f) < 1e-6f);
            f.Set("b.x", 40); f.Update(0.02f); var v = f.Vertices(l); Ok("each vertex goes with its bones", Math.Abs(v[0] - 100) < 1e-3f && Math.Abs(v[4] - 240) < 1e-3f && Math.Abs(v[6] - 130) < 1e-3f);

            // the same mesh from a packed atlas, which does not need to know it
            var atlas = Atlas.Load(Atlas.Pack(f.Rig, n => Of(n).Px).ToJson()); var packed = atlas.LoadRig(J("{'woora':1,'canvas':[400,400],'bones':{'a':{'at':[100,100]},'b':{'parent':'a','at':[100,200]}},'layers':[{'name':'l','image':'l.png','mesh':{" + Square + Bones + "}}]}"));
            Ok("packed", packed.Ok && packed.Layers[0].Rest.SequenceEqual(l.Rest) && packed.Layers[0].Uv.SequenceEqual(l.Uv) && packed.Layers[0].W == 40);

            // forms, vertex by vertex
            const string Controls = ",'controls':{'c':{'range':[-1,2],'drive':{}},'d':{'range':[0,1],'drive':{}}},'forms':{'f':";
            f = Fig(Square, Bind, Controls + "{'by':['c','d'],'keys':[{'at':[1,0],'vertices':{'l':[10,0,0,0,0,0,0,0]},'set':{'l.alpha':-0.5}},{'at':[2,0],'vertices':{'l':[0,0,0,8,0,0,0,0]},'set':{'l.color':'#00ffff'}},{'at':[0,1],'vertices':{'l':[0,6,0,0,0,0,0,0]}},{'at':[1,1],'vertices':{'l':[0,0,0,0,0,0,50,0]}}]}}");
            l = f.Rig.Layers[0]; float[] D(float c, float d) { f.Set("c", c); f.Set("d", d); f.Update(0.02f); return f.Vertices(l).Zip(l.Rest, (a, b) => a - b).ToArray(); }
            bool Same(float[] a, params float[] b) => a.Zip(b, (x, y) => Math.Abs(x - y)).Max() < 1e-3f;
            Ok("half way", Same(D(0.5f, 0), 5, 0, 0, 0, 0, 0, 0, 0) && Math.Abs(f.Alpha(l) - 0.75f) < 1e-5f); Ok("between two looks", Same(D(1.5f, 0), 5, 0, 0, 4, 0, 0, 0, 0) && Math.Abs(f.Alpha(l) - 0.75f) < 1e-5f);
            f.Colors(l, out float r, out float g, out _, out _, out _, out _); Ok("a colour", Math.Abs(r - 0.5f) < 1e-5f && g == 1); Ok("a corner of its own", Same(D(1, 1), 0, 0, 0, 0, 0, 0, 50, 0) && f.Alpha(l) == 1); Ok("a corner that is a sum", Same(D(2, 1), 0, 6, 0, 8, 0, 0, 0, 0));
            Ok("and back", Same(D(0, 0), 0, 0, 0, 0, 0, 0, 0, 0) && f.Alpha(l) == 1); for (int i = 0; i < 30; i++) f.Update(0.02f); Ok("drawing again does not add up", f.Alpha(l) == 1 && Same(D(1, 0), 10, 0, 0, 0, 0, 0, 0, 0) && f.Alpha(l) == 0.5f);
            f.Set("l.alpha", -0.25f); f.Update(0.02f); Ok("adds to the channel", Math.Abs(f.Alpha(l) - 0.25f) < 1e-5f);
            f = Fig(Square, Bind, Controls + "{'by':'c','keys':[{'at':1,'set':{'l.alpha':-1}}]}}"); f.Set("c", 1); f.Update(0); Ok("only channels", f.Alpha(f.Rig.Layers[0]) == 0);

            f = Fig(Square, Bind, ",'shapes':{'s':{'vertices':{'l':[0,0,4,-6,0,0,0,0]}}}"); f.Set("s", 0.5f); f.Update(0); Ok("a shape, vertex by vertex", f.Vertices(f.Rig.Layers[0])[2] == 202 && f.Vertices(f.Rig.Layers[0])[3] == 97);

            // mistakes
            Wrong("a shape with too few", "shapes.s.vertices.l", "4 vertices", Square, Bind, ",'shapes':{'s':{'vertices':{'l':[0,0]}}}");
            void Wrong(string what, string path, string says, string mesh, string layer = "", string rest = "") { var i = Read(mesh, layer, rest).Issues; Ok(what, i.Any(x => x.Level == "error" && x.Path == path && x.Message.Contains(says)), string.Join(" | ", i)); }
            Wrong("no points", "layers[0].mesh.points", "required", "'triangles':[]", Bind + ",'at':[0,0]"); Wrong("no triangles", "layers[0].mesh.triangles", "required", "'points':[0,0],'uv':[0,0]", Bind); Wrong("odd", "layers[0].mesh.points", "pairs", "'points':[0,0,1],'uv':[0,0,1],'triangles':[]", Bind);
            Wrong("no such vertex", "layers[0].mesh.triangles", "no vertex 9", Square.Replace("0,2,3]", "0,2,9]"), Bind); Wrong("not threes", "layers[0].mesh.triangles", "three numbers", Square.Replace("0,2,3]", "0,2]"), Bind); Wrong("uv too short", "layers[0].mesh.uv", "8 numbers", Square.Replace("40,0,40,20", "40,0"), Bind);
            Wrong("text among numbers", "layers[0].mesh.points", "number 2", "'points':[0,'x'],'uv':[0,0],'triangles':[]", Bind); Wrong("no at and no uv", "layers[0].at", "required", "'points':[0,0],'triangles':[]", Bind); Wrong("nothing carries it", "layers[0].bind", "required", Square);
            Wrong("both", "layers[0].mesh.weights", "bind", Square + Bones, Bind); Wrong("bones alone", "layers[0].mesh.weights", "together", Square + ",'bones':['a']", Bind); Wrong("no such bone", "layers[0].mesh.bones[1]", "no bone", Square + Bones.Replace("'b'", "'x'"));
            Wrong("too few weights", "layers[0].mesh.weights", "one list for each vertex", Square + Bones.Replace("[0,3],", "")); Wrong("no such number", "layers[0].mesh.weights[2]", "no bone 4", Square + Bones.Replace("[1,1]", "[4,1]")); Wrong("no share", "layers[0].mesh.weights[2]", "add up to 0", Square + Bones.Replace("[1,1]", "[1,0]")); Wrong("five bones", "layers[0].mesh.weights[2]", "one to four", Square + Bones.Replace("[1,1]", "[0,1,0,1,0,1,0,1,0,1]"));
            Wrong("unknown key", "layers[0].mesh", "unknown key", Square + ",'uvs':[]", Bind);
            Wrong("moves too few", "forms.f.keys[0].vertices.l", "4 vertices", Square, Bind, Controls + "{'by':'c','keys':[{'at':1,'vertices':{'l':[1,2]}}]}}"); Wrong("a bone channel", "forms.f.keys[0].set.a.rot", "layers only", Square, Bind, Controls + "{'by':'c','keys':[{'at':1,'set':{'a.rot':5}}]}}");
            Wrong("with points", "forms.f.points", "does not go together", Square, Bind, Controls + "{'by':'c','points':{'p':[0,0]},'keys':[{'at':1,'set':{'l.alpha':-1}}]}}"); Wrong("a key with nothing", "forms.f.keys[1]", "vertices or set", Square, Bind, Controls + "{'by':'c','keys':[{'at':1,'set':{'l.alpha':-1}},{'at':2}]}}");
            var loose = Rig.Load(J("{'woora':1,'canvas':[400,400],'bones':{'a':{'at':[0,0]}},'layers':[{'name':'l','at':[0,0],'bind':'a'}]" + Controls + "{'by':'c','keys':[{'at':1,'vertices':{'l':[1,2]}}]}}}"), i => Of(i).Alpha()); Ok("a mesh made from the alpha", loose.Issues.Any(i => i.Message.Contains("no fixed order")));
        }
    }
}
