// Small rigs with known answers. Run with: ./woora test
using System;
using System.Linq;
using Woora.Cli;

namespace Woora.Tests
{
    static partial class Tests
    {
        static int failed, passed;
        static void Ok(string what, bool ok, string detail = "") { if (ok) passed++; else { failed++; Console.WriteLine($"FAIL {what} {detail}"); } }
        static void Near(string what, float got, float want, float tol) => Ok(what, Math.Abs(got - want) <= tol, $"got {got}, want {want}");
        static Picture Solid(int w, int h, byte a) { var p = new Picture(w, h); for (int i = 0; i < p.Px.Length; i += 4) { p.Px[i] = 200; p.Px[i + 3] = a; } return p; }
        static readonly Picture Img = Solid(100, 100, 128);
        static Rig Load(string body) => Rig.Load("{\"woora\":1,\"canvas\":[400,400]," + body + "}", n => Img.Alpha());
        static Skel Make(string body) { var r = Load(body); if (!r.Ok) throw new Exception(string.Join("\n", r.Issues)); return new Skel(r); }
        static float[] At(Skel s, string bone, float x, float y) { s.BonePoint(s.Rig.Bones.Find(b => b.Name == bone).Index, x, y, out var a, out var b2); return new[] { a, b2 }; }
        static void Error(string what, string body, string path, string says) { var r = Load(body); Ok(what, r.Issues.Any(i => i.Level == "error" && i.Path == path && (i.Message + i.Hint).Contains(says)), "got: " + string.Join(" | ", r.Issues)); }

        const string Bones = "\"bones\":{\"a\":{\"at\":[100,100],\"tip\":[200,100]},\"b\":{\"parent\":\"a\",\"at\":[200,100]}}";
        const string Layer = "\"layers\":[{\"name\":\"L\",\"at\":[100,100],\"bind\":\"a\"}]";

        static partial void FollowTests(); static partial void LipSyncTests(); static partial void TrackerTests();

        static int Main()
        {
            // hierarchy: the parent turns a quarter clockwise on screen, the child another quarter
            var s = Make(Bones); s.Set("a.rot", 90); s.Set("b.rot", 90); s.Update(0.02f); var p = At(s, "b", 250, 100);
            Near("child x", p[0], 50, 0.01f); Near("child y", p[1], 200, 0.01f);
            s = Make(Bones); s.Set("a.sx", 0.5f); s.Update(0.02f); p = At(s, "a", 200, 100); Near("scale", p[0], 250, 0.01f);

            // volume: the centre of a rounded surface moves by depth * sin(turn), its outline hardly at all
            string vol = "\"bones\":{\"h\":{\"at\":[200,300],\"volume\":{\"center\":[200,200],\"radius\":[100,100,80]}}}";
            s = Make(vol + ",\"layers\":[{\"name\":\"L\",\"at\":[150,150],\"bind\":\"h\",\"mesh\":51}]"); s.Set("h.turn", 10); s.Update(0.02f);
            var l = s.Rig.Layers[0]; var v = s.Vertices(l); int c = Enumerable.Range(0, l.Count).First(i => l.Rest[2 * i] == 200 && l.Rest[2 * i + 1] == 200);
            Near("turn moves the centre", v[2 * c] - 200, 80 * MathF.Sin(10 * MathF.PI / 180), 0.02f); Near("turn keeps the height", v[2 * c + 1], 200, 0.01f);

            // a spring settles on (1 - hang) * parent angle and rings at its own frequency
            string ch = "\"bones\":{\"a\":{\"at\":[200,100]}},\"chains\":{\"c\":{\"parent\":\"a\",\"path\":[[200,100],[200,200]],\"bones\":1,\"spring\":{\"freq\":2,\"damping\":0.1,\"hang\":0.25,\"swing\":0}}}";
            s = Make(ch); s.Set("a.rot", 20); s.Settle(); p = At(s, "c_1", 200, 200); Near("hang", MathF.Atan2(200 - p[0], p[1] - 100) * 180 / MathF.PI, 15, 0.05f);
            s = Make(ch); s.Settle(); s.Set("a.rot", 10); float prev = 0; float first = 0, second = 0; float peak = 0;
            for (int i = 1; i <= 240; i++) { s.Update(Skel.Step); float a = MathF.Atan2(200 - At(s, "c_1", 200, 200)[0], At(s, "c_1", 200, 200)[1] - 100); peak = Math.Max(peak, a); if (prev < 0.1309f && a >= 0.1309f) { if (first == 0) first = i; else if (second == 0) second = i; } prev = a; }
            Near("ring period (s)", (second - first) * Skel.Step, 1 / (2 * MathF.Sqrt(1 - 0.01f)), 0.02f);
            Near("first overshoot", peak / 0.1309f - 1, MathF.Exp(-MathF.PI * 0.1f / MathF.Sqrt(0.99f)), 0.05f);

            // wind: to the right pushes a hanging tip to the right
            s = Make(ch); s.Set("wind", 1); s.Settle(); Ok("wind direction", At(s, "c_1", 200, 200)[0] > 202);
            // a moving parent leaves the tip behind
            s = Make("\"bones\":{\"a\":{\"at\":[200,100]}},\"chains\":{\"c\":{\"parent\":\"a\",\"path\":[[200,100],[200,200]],\"bones\":3}}"); s.Settle();
            for (int i = 1; i <= 12; i++) { s.Set("a.x", 5 * i); s.Update(1 / 60f); } Ok("tip trails", At(s, "c_3", 200, 200)[0] < 260 - 2);

            // moving the whole figure is the same as moving its root bone
            s = Make("\"bones\":{\"a\":{\"at\":[200,100]}},\"chains\":{\"c\":{\"parent\":\"a\",\"path\":[[200,100],[200,200]],\"bones\":3}}"); s.Settle();
            for (int i = 1; i <= 12; i++) { s.Moved(5, 0); s.Update(1 / 60f); } float trail = At(s, "c_3", 200, 200)[0]; Ok("tip trails a moving figure", trail < 198 && trail > 120, $"tip at {trail}");
            s.Moved(5000, 0); s.Update(1 / 60f); Ok("a jump does not fling the chain", Math.Abs(At(s, "c_3", 200, 200)[0] - trail) < 10);

            // shaking the parent at the chain's own frequency must not whip the tip, however many links there are
            foreach (int links in new[] { 2, 6, 12 })
            {
                s = Make("\"bones\":{\"a\":{\"at\":[200,0]}},\"chains\":{\"c\":{\"parent\":\"a\",\"path\":[[200,0],[200,360]],\"bones\":" + links + "}}"); float wide = 0;
                for (int i = 0; i < 1200; i++) { s.Set("a.x", 10 * MathF.Sin(2 * MathF.PI * i / 120f)); s.Update(Skel.Step); if (i > 600) wide = Math.Max(wide, Math.Abs(At(s, "c_" + links, 200, 360)[0] - 200)); }
                Ok($"no whip with {links} links", wide < 45, $"tip moves {wide:0}px for a 10px shake");
            }

            // loops: smooth keys never overshoot, the clip closes on itself, and frame rate does not matter
            string clip = "\"clips\":{\"i\":{\"length\":3,\"tracks\":{\"a.rot\":{\"keys\":[[0,0],[1,10],[1.2,10],[2,-4]]},\"wind\":{\"noise\":{\"amp\":1,\"cycles\":[1,4],\"seed\":3}}}}}";
            var rig = Load(ch + "," + clip); var tr = rig.Clips["i"].Tracks[0]; float lo = 0, hi = 0; for (int i = 0; i < 3000; i++) { float q = tr.Eval(i / 1000f, 3, true); lo = Math.Min(lo, q); hi = Math.Max(hi, q); }
            Near("no overshoot high", hi, 10, 1e-4f); Near("no overshoot low", lo, -4, 1e-3f); Near("loop value", tr.Eval(3, 3, true), tr.Eval(0, 3, true), 1e-5f);
            float jump = (tr.Eval(0.001f, 3, true) - tr.Eval(0, 3, true)) - (tr.Eval(3, 3, true) - tr.Eval(2.999f, 3, true)); Near("loop speed", jump, 0, 1e-3f);
            float top = 0; for (int i = 0; i < 3000; i++) top = Math.Max(top, Math.Abs(rig.Clips["i"].Tracks[1].Eval(i / 1000f, 3, true))); Near("noise amp is the peak", top, 1, 0.01f);
            s = new Skel(rig); s.Play("i"); s.Settle(); var p0 = At(s, "c_1", 200, 200); for (int i = 0; i < 90; i++) s.Update(1 / 30f); p = At(s, "c_1", 200, 200); Near("loop closes", Math.Abs(p[0] - p0[0]) + Math.Abs(p[1] - p0[1]), 0, 0.02f);
            var s2 = new Skel(rig); s2.Play("i"); s2.Settle(); s = new Skel(rig); s.Play("i"); s.Settle(); for (int i = 0; i < 50; i++) s.Update(1 / 50f); for (int i = 0; i < 144; i++) s2.Update(1 / 144f);
            Near("same at 50 and 144 fps", At(s, "c_1", 200, 200)[0], At(s2, "c_1", 200, 200)[0], 0.05f);

            // fading between clips starts at the old pose and ends at the new one
            s = Make(Bones + ",\"clips\":{\"u\":{\"length\":1,\"tracks\":{\"a.x\":0}},\"w\":{\"length\":1,\"tracks\":{\"a.x\":50}}}"); s.Play("u"); s.Update(0.1f); s.Play("w", 0.5f); s.Update(0.0001f); Near("fade start", At(s, "a", 100, 100)[0], 100, 0.1f);
            for (int i = 0; i < 30; i++) s.Update(0.02f); Near("fade end", At(s, "a", 100, 100)[0], 150, 0.01f);

            // drawing: a half transparent layer has no doubled or missing pixels along triangle edges, even when bent
            s = Make(Bones + ",\"layers\":[{\"name\":\"L\",\"at\":[100,100],\"bind\":{\"base\":\"a\",\"zones\":{\"b\":[180,160,60,60]}},\"mesh\":9}]"); s.Set("a.rot", 13); s.Set("b.rot", 9); s.Update(0.02f);
            var pic = new Raster(s.Rig, n => Img).Draw(s, new View { W = 400, H = 400, Scale = 1 }, null); p = At(s, "a", 150, 150); int bad = 0;
            for (int y = -25; y <= 25; y++) for (int x = -25; x <= 25; x++) if (Math.Abs(pic.Px[4 * ((int)(p[1] + y) * 400 + (int)p[0] + x) + 3] - 128) > 1) bad++; Ok("no seams between triangles", bad == 0, $"{bad} pixels");

            // messages
            Error("misspelled key", Bones + ",\"layer\":[]", "", "unknown key \"layer\"");
            Error("misspelled parent", "\"bones\":{\"head\":{\"at\":[0,0]},\"x\":{\"parent\":\"haed\",\"at\":[0,0]}}", "bones.x.parent", "did you mean \"head\"");
            Error("parent loop", "\"bones\":{\"p\":{\"parent\":\"q\",\"at\":[0,0]},\"q\":{\"parent\":\"p\",\"at\":[0,0]}}", "bones.p.parent", "own ancestor");
            Error("no volume", Bones + ",\"clips\":{\"i\":{\"length\":1,\"tracks\":{\"a.turn\":1}}}", "clips.i.tracks.a.turn", "has no volume");
            Error("broken loop", Bones + ",\"clips\":{\"i\":{\"length\":1,\"tracks\":{\"a.rot\":{\"wave\":[[1,1.5,0]]}}}}", "clips.i.tracks.a.rot.wave[0]", "whole number");
            Error("loop jump", Bones + ",\"clips\":{\"i\":{\"length\":1,\"tracks\":{\"a.rot\":{\"keys\":[[0,0],[1,3]]}}}}", "clips.i.tracks.a.rot.keys", "jumps");
            Error("shared name", Bones + ",\"controls\":{\"a\":{\"drive\":{\"b.rot\":1}}}", "controls.a", "already used");
            Error("two layers", Bones + ",\"layers\":[{\"name\":\"L\",\"at\":[0,0],\"bind\":\"a\"},{\"name\":\"L\",\"at\":[0,0],\"bind\":\"a\"}]", "layers[1]", "already a layer");
            Ok("a layer may share a bone's name", Load(Bones + ",\"layers\":[{\"name\":\"a\",\"at\":[0,0],\"bind\":\"a\"}]").Ok);
            Ok("bad JSON names the line", Rig.Load("{\n \"woora\": 1\n \"canvas\": 2 }", null).Issues[0].Message.Contains("line 3"));
            IkTests(); HelperTests(); PhysicsTests(); SkinTests(); AtlasTests(); ShakeTests();
            OutfitTests(); MeshTests(); SpineTests(); PlayTests(); EaseTests(); OrderTests(); AreaTests(); WearTests(); StretchTests(); ShapeTests(); FormTests(); FormSwingTests(); FaceTests(); OpeningTests(); LatticeTests(); MotionTests(); HairTests(); TogetherTests(); DiffTests(); NoteTests(); EditTests(); MatchTests(); BlendTests(); PathTests(); OutsideTests(); TuckTests(); CutTests(); GrabTests(); WeldTests(); CommentTests();
            FollowTests(); LipSyncTests(); TrackerTests();
            Console.WriteLine($"{passed} passed, {failed} failed"); return failed == 0 ? 0 : 1;
        }
    }
}
