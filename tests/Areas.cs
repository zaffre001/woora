// Areas and points.
using System;
using System.Collections.Generic;
using System.Linq;
using Skel2D.Cli;

namespace Skel2D.Tests
{
    static partial class Tests
    {
        static Rig Rigged(string body) { var r = Load(body); if (!r.Ok) throw new Exception(string.Join("\n", r.Issues)); return r; }
        static List<string> AreaDoubts(string body) { var l = new List<string>(); Program.CheckAreas(Rigged(body), (at, m, hint) => l.Add($"{at}: {m}")); return l; }

        static void AreaTests()
        {
            static string Areas(string body) => ",\"areas\":{" + body + "}"; static string Spots(string body) => ",\"points\":{" + body + "}";
            void Is(string what, float[] got, params float[] want) => Ok(what, got.Length == want.Length && got.Zip(want, (a, b) => Math.Abs(a - b) < 0.01f).All(x => x), $"got {string.Join(" ", got)}, want {string.Join(" ", want)}");
            void Spot(string what, Skel f, string name, float wx, float wy, float wa) { f.Point(name, out var px, out var py, out var pa); Ok(what, Math.Abs(px - wx) < 0.01f && Math.Abs(py - wy) < 0.01f && Math.Abs(pa - wa) < 0.01f, $"got {px} {py} {pa}, want {wx} {wy} {wa}"); }
            const string Box = "\"box\":{\"bind\":\"a\",\"polygon\":[[100,90],[200,90],[200,110],[100,110]]}";

            // on one bone: turns and grows with it, and has no more points than were written
            var s = Make(Bones + Areas(Box)); Is("an outline starts as drawn", s.Area("box"), 100, 90, 200, 90, 200, 110, 100, 110); var kept = s.Area("box");
            s.Set("a.rot", 90); s.Set("a.sx", 1); Is("Set waits for Update", s.Area("box"), 100, 90, 200, 90, 200, 110, 100, 110);
            s.Update(0); Is("a quarter turn, twice as long", s.Area("box"), 110, 100, 110, 300, 90, 300, 90, 100); Ok("the array is reused", s.Area("box") == kept && s.Area(s.Rig.Areas[0]) == kept);
            Ok("inside", s.Inside("box", 100, 290) && !s.Inside("box", 100, 310) && !s.Inside("box", 120, 200) && !s.Inside("box", 100, 95)); Same("hit", s.Hit(100, 290), "box"); Ok("hit nothing", s.Hit(150, 100) == null && s.Hit(float.NaN, 100) == null);
            s.Set("a.rot", 0); s.Set("a.sx", -2); s.Update(0); Ok("a mirrored area is hit too", s.Inside("box", 50, 100) && !s.Inside("box", 150, 100)); s.Set("a.sx", -1); s.Update(0); Ok("squashed flat it is not", s.Hit(100, 100) == null);

            // carried exactly as a layer with the same bind and depth: every way to bind, and a turned volume
            string bones = "\"bones\":{\"a\":{\"at\":[100,150],\"tip\":[150,150]},\"b\":{\"parent\":\"a\",\"at\":[150,140],\"tip\":[200,150]},\"h\":{\"at\":[150,250],\"volume\":{\"center\":[150,150],\"radius\":[80,90,60]}}},"
                + "\"helpers\":{\"e\":{\"parent\":\"a\",\"at\":[150,140],\"bend\":\"b\"}},\"chains\":{\"c\":{\"parent\":\"a\",\"path\":[[110,100],[150,160],[160,200]]}}";
            foreach (string bind in new[] { "\"h\"", "{\"base\":\"a\",\"chains\":[\"c\"],\"fade\":30}", "{\"base\":\"a\",\"limb\":[\"b\"],\"fade\":40}", "{\"base\":\"a\",\"limb\":[\"e\",\"b\"],\"fade\":40,\"zones\":{\"h\":[190,190,60,50]}}", "{\"base\":\"a\",\"zones\":{\"b\":[180,180,70,70],\"h\":[110,110,50,50]}}" })
                foreach (string depth in new[] { "0", "{\"offset\":-12,\"dome\":-0.5}" })
                {
                    s = Make(bones + $",\"layers\":[{{\"name\":\"L\",\"at\":[100,100],\"mesh\":51,\"bind\":{bind},\"depth\":{depth}}},{{\"name\":\"M\",\"at\":[100,100],\"bind\":{{\"base\":\"a\",\"limb\":[\"e\",\"b\"],\"fade\":40}}}}]" + Areas($"\"L\":{{\"bind\":{bind},\"depth\":{depth},\"polygon\":[[99,99],[150,99],[201,99],[201,150],[201,201],[150,201],[99,201],[99,150]]}}"));
                    foreach (var (k, v) in new[] { ("a.rot", 25f), ("b.rot", 70f), ("c.rot", 30f), ("h.turn", 25f), ("h.nod", -15f), ("h.sx", 0.2f) }) s.Set(k, v); s.Settle(); s.Update(0.013f);
                    var l = s.Rig.Layers[0]; var a = s.Rig.Areas[0]; var lv = s.Vertices(l); var av = s.Area(a); int same = 0; float moved = 0;
                    for (int i = 0; i < a.Count; i++) for (int j = 0; j < l.Count; j++) if (a.Rest[2 * i] == l.Rest[2 * j] && a.Rest[2 * i + 1] == l.Rest[2 * j + 1] && av[2 * i] == lv[2 * j] && av[2 * i + 1] == lv[2 * j + 1]) { same++; moved = Math.Max(moved, Math.Abs(av[2 * i] - a.Rest[2 * i])); }
                    Ok($"carried like a layer: {bind} {depth}", same == 8 && moved > 5 && a.Bends, $"{same} of 8 corners the same, moved {moved}");
                    float gap = 0; for (int i = 0; i < a.Count; i++) { int j = (i + 1) % a.Count; gap = Math.Max(gap, MathF.Sqrt((a.Rest[2 * i] - a.Rest[2 * j]) * (a.Rest[2 * i] - a.Rest[2 * j]) + (a.Rest[2 * i + 1] - a.Rest[2 * j + 1]) * (a.Rest[2 * i + 1] - a.Rest[2 * j + 1]))); }
                    Ok("long edges are divided", gap < 14, $"gap {gap}"); Ok("but not without end", a.Count < 8 + 2 * 256);
                }
            s = Make("\"bones\":{\"h\":{\"at\":[200,300],\"volume\":{\"center\":[200,200],\"radius\":[100,100,80]}}}" + Areas("\"nose\":{\"bind\":\"h\",\"ellipse\":[200,200,10,10]},\"back\":{\"bind\":\"h\",\"ellipse\":[200,200,10,10],\"depth\":{\"dome\":-1}}") + Spots("\"tip\":{\"bone\":\"h\",\"at\":[200,200],\"depth\":20}"));
            s.Set("h.turn", 10); s.Update(0); float sin = MathF.Sin(10 * MathF.PI / 180), cos = MathF.Cos(10 * MathF.PI / 180); float Middle(string n) { var q = s.Area(n); return Enumerable.Range(0, q.Length / 2).Average(i => q[2 * i]); }
            Near("turn moves an area on the front", Middle("nose"), 200 + 80 * sin, 0.2f); Near("and one on the back the other way", Middle("back"), 200 - 80 * sin, 0.2f); Spot("and a point in front of it", s, "tip", 200 + 100 * sin, 200, 0);
            s.Set("h.nod", 10); s.Update(0); Spot("a turned and nodding point tilts", s, "tip", 200 + 100 * sin, 200 + 100 * cos * sin, MathF.Atan2(-sin * sin, cos) * 180 / MathF.PI);

            // the way areas are bound does not change how the figure moves
            var r = Load(bones + Areas("\"x\":{\"bind\":{\"base\":\"a\",\"limb\":[\"e\",\"b\"],\"fade\":40},\"polygon\":[[99,99],[201,99],[201,201]]}")); Near("an area does not set off a bend", r.Helpers[0].Fade, 0, 0);

            // ellipse: exactly as wide and high as written, and round
            s = Make(Bones + Areas("\"o\":{\"bind\":\"a\",\"ellipse\":[200,100,50,120]}")); var o = s.Area("o"); int most = o.Length / 2;
            Near("ellipse right", o.Where((_, i) => i % 2 == 0).Max(), 250, 0); Near("left", o.Where((_, i) => i % 2 == 0).Min(), 150, 0); Near("bottom", o.Where((_, i) => i % 2 == 1).Max(), 220, 0); Near("top", o.Where((_, i) => i % 2 == 1).Min(), -20, 0);
            Ok("on the curve", Enumerable.Range(0, most).All(i => Math.Abs(MathF.Pow((o[2 * i] - 200) / 50, 2) + MathF.Pow((o[2 * i + 1] - 100) / 120, 2) - 1) < 1e-4f) && most >= 16 && most <= 64, $"{most} points");
            Ok("inside an ellipse", s.Inside("o", 200, 100) && s.Inside("o", 249, 100) && s.Inside("o", 200, -19) && !s.Inside("o", 240, 200) && !s.Inside("o", 251, 100));

            // not convex, written either way around
            foreach (string c in new[] { "[[0,0],[90,0],[90,30],[30,30],[30,60],[90,60],[90,90],[0,90]]", "[[0,90],[90,90],[90,60],[30,60],[30,30],[90,30],[90,0],[0,0]]" })
            {
                s = Make(Bones + Areas("\"c\":{\"bind\":\"a\",\"polygon\":" + c + "}")); int wrong = 0;
                for (int y = -5; y < 100; y += 3) for (int x = -5; x < 100; x += 3) { if (x % 30 == 0 || y % 30 == 0) continue; bool want = x > 0 && y > 0 && x < 90 && y < 90 && !(x > 30 && y > 30 && y < 60); if (s.Inside("c", x, y) != want) wrong++; } Ok("the mouth of a C is outside", wrong == 0, $"{wrong} wrong");
            }
            s = Make(Bones + Areas("\"star\":{\"bind\":\"a\",\"polygon\":[[200,100],[259,281],[105,169],[295,169],[141,281]]}")); Ok("lapped over twice is inside", s.Inside("star", 200, 200) && !s.Inside("star", 200, 260));
            s = Make(Bones + Areas("\"p\":{\"bind\":\"a\",\"polygon\":[[0,0],[10,0],[10,0],[10,10],[0,0]]}")); Ok("repeated points are left out", s.Area("p").Length == 6);

            // the one on top
            s = Make(Bones + Areas("\"low\":{\"bind\":\"a\",\"ellipse\":[100,100,50,50]},\"high\":{\"bind\":\"b\",\"ellipse\":[140,100,30,30]}"));
            Same("the last one written is on top", s.Hit(130, 100), "high"); Same("beside it the one below", s.Hit(80, 100), "low"); s.Set("b.x", 100); s.Update(0); Same("until it moves away", s.Hit(130, 100), "low");

            // points
            string spots = Spots("\"hand\":{\"bone\":\"b\",\"at\":[250,100],\"angle\":30},\"plain\":{\"bone\":\"a\",\"at\":[100,50]}"); s = Make(Bones + spots); Spot("a point starts as written", s, "hand", 250, 100, 30);
            s.Set("a.rot", 90); s.Update(0); Spot("on a turned bone", s, "hand", 100, 250, 120); Spot("and another", s, "plain", 150, 100, 90); s.Set("b.rot", 90); s.Update(0); Spot("through half a turn", s, "hand", 50, 200, -150);
            s.ClearSet(); s.Set("b.sx", -2); s.Update(0); Spot("mirrored left to right", s, "hand", 150, 100, 150); s.Set("b.sx", 0); s.Set("b.sy", -2); s.Update(0); Spot("mirrored top to bottom", s, "hand", 250, 100, -30);
            s.ClearSet(); s.Set("a.sy", 1); s.Update(0); Spot("under a stretched parent", s, "hand", 250, 100, MathF.Atan2(1, MathF.Cos(MathF.PI / 6)) * 180 / MathF.PI);
            s.ClearSet(); s.Set("a.sx", -1); s.Set("a.sy", -1); s.Set("b.rot", 20); s.Update(0); Spot("nothing left to see the angle by", s, "hand", 100, 100, 50);
            s = Make("\"bones\":{\"a\":{\"at\":[200,100]}},\"chains\":{\"c\":{\"parent\":\"a\",\"path\":[[200,100],[200,200]],\"bones\":2}}" + Spots("\"end\":{\"bone\":\"c_2\",\"at\":[200,200],\"angle\":10}")); s.Physics = SkelPhysics.Off; s.Set("c_1.rot", 90); s.Update(0); Spot("on a chain link", s, "end", 100, 100, 100);

            // asking costs nothing to clean up
            s = Make(bones + Areas("\"x\":{\"bind\":{\"base\":\"a\",\"chains\":[\"c\"]},\"ellipse\":[150,150,40,40]},\"y\":{\"bind\":\"h\",\"ellipse\":[150,150,40,40]}") + Spots("\"q\":{\"bone\":\"c_3\",\"at\":[150,150]}")); float sum = 0;
            void Ask() { s.Update(1 / 60f); s.Hit(5, 5); sum += s.Area("x")[0]; s.Inside("y", 150, 150); s.Point("q", out _, out _, out var t); sum += t; } Ask(); Ask(); long bytes = GC.GetAllocatedBytesForCurrentThread(); for (int i = 0; i < 50; i++) Ask(); Ok("asking allocates nothing", GC.GetAllocatedBytesForCurrentThread() == bytes && !float.IsNaN(sum), $"{GC.GetAllocatedBytesForCurrentThread() - bytes} bytes");

            // names
            Ok("an area may share a bone's and a layer's name", Load(Bones + "," + Layer + Areas("\"a\":{\"bind\":\"a\",\"ellipse\":[9,9,9,9]},\"L\":{\"bind\":\"a\",\"ellipse\":[9,9,9,9]}") + Spots("\"b\":{\"bone\":\"b\",\"at\":[9,9]}")).Ok);
            Error("an area and a point share a name", Bones + Areas(Box) + Spots("\"box\":{\"bone\":\"a\",\"at\":[0,0]}"), "points.box", "already used at areas.box"); Error("area with a dot", Bones + Areas("\"x.y\":{\"bind\":\"a\",\"ellipse\":[9,9,9,9]}"), "areas.x.y", "dot"); Error("point without a name", Bones + Spots("\"\":{\"bone\":\"a\",\"at\":[0,0]}"), "points.", "empty");
            Error("area twice", Bones + Areas(Box + "," + Box), "areas", "appears twice"); Error("point twice", Bones + Spots("\"p\":{\"bone\":\"a\",\"at\":[0,0]},\"p\":{\"bone\":\"a\",\"at\":[0,0]}"), "points", "appears twice");
            s = Make(Bones + Areas(Box) + spots); Throws("unknown area", () => s.Area("bax"), "did you mean \"box\""); Throws("unknown area to look into", () => s.Inside("shoulder", 0, 0), "areas: box"); Throws("unknown point", () => s.Point("hnad", out _, out _, out _), "did you mean \"hand\""); Throws("no name", () => s.Area((string)null), "areas: box"); Throws("no areas", () => Make(Bones).Area("x"), "has no areas"); Throws("no points", () => Make(Bones).Point("x", out _, out _, out _), "has no points"); Ok("no areas to hit", Make(Bones).Hit(0, 0) == null);

            // messages
            void Bad(string what, string body, string path, string says) => Error(what, Bones + Areas("\"x\":" + body), "areas.x" + path, says); void BadPoint(string what, string body, string path, string says) => Error(what, "\"bones\":{\"a\":{\"at\":[0,0]}},\"chains\":{\"c\":{\"parent\":\"a\",\"path\":[[0,0],[0,90]],\"bones\":3}}" + Spots("\"x\":" + body), "points.x" + path, says);
            Bad("no bind", "{\"ellipse\":[9,9,9,9]}", ".bind", "required"); Bad("misspelled bone", "{\"bind\":{\"base\":\"a\",\"zones\":{\"bb\":[0,0,9,9]}},\"ellipse\":[9,9,9,9]}", ".bind.zones.bb", "did you mean"); Bad("misspelled key", "{\"bind\":\"a\",\"elipse\":[9,9,9,9]}", "", "unknown key \"elipse\"");
            Bad("no shape", "{\"bind\":\"a\"}", "", "required"); Bad("two shapes", "{\"bind\":\"a\",\"ellipse\":[9,9,9,9],\"polygon\":[[0,0],[9,0],[9,9]]}", "", "not both"); Bad("flat ellipse", "{\"bind\":\"a\",\"ellipse\":[9,9,0,9]}", ".ellipse", "positive"); Bad("short ellipse", "{\"bind\":\"a\",\"ellipse\":[9,9,9]}", ".ellipse", "[x, y, rx, ry]");
            Bad("two points", "{\"bind\":\"a\",\"polygon\":[[0,0],[9,0]]}", ".polygon", "at least 3"); Bad("broken point", "{\"bind\":\"a\",\"polygon\":[[0,0],[9,0],[9]]}", ".polygon[2]", "a point"); Bad("on one line", "{\"bind\":\"a\",\"polygon\":[[0,0],[9,9],[5,5]]}", ".polygon", "no area"); Bad("all the same", "{\"bind\":\"a\",\"polygon\":[[9,9],[9,9],[9,9]]}", ".polygon", "no area");
            Bad("flat zone", "{\"bind\":{\"base\":\"a\",\"zones\":{\"b\":[0,0,9,0]}},\"ellipse\":[9,9,9,9]}", ".bind.zones.b", "positive"); Bad("not an object", "\"a\"", "", "expected {"); Bad("stray key in bind", "{\"bind\":{\"base\":\"a\",\"bone\":\"b\"},\"ellipse\":[9,9,9,9]}", ".bind", "unknown key \"bone\"");
            BadPoint("point without a bone", "{\"at\":[0,0]}", ".bone", "required"); BadPoint("point without a place", "{\"bone\":\"a\"}", ".at", "required"); BadPoint("point on no bone", "{\"bone\":\"c_4\",\"at\":[0,0]}", ".bone", "did you mean \"c_"); BadPoint("point on a whole chain", "{\"bone\":\"c\",\"at\":[0,0]}", ".bone", "like \"c_3\""); BadPoint("angle in words", "{\"bone\":\"a\",\"at\":[0,0],\"angle\":\"up\"}", ".angle", "expected a number"); BadPoint("misspelled key of a point", "{\"bone\":\"a\",\"at\":[0,0],\"rot\":3}", "", "unknown key \"rot\"");

            // rigging problems
            string arm = "\"bones\":{\"u\":{\"at\":[50,200],\"tip\":[200,200]},\"l\":{\"parent\":\"u\",\"at\":[200,200],\"tip\":[350,200]}}"; string whole = Areas("\"arm\":{\"bind\":{\"base\":\"u\",\"limb\":[\"l\"],\"fade\":40},\"polygon\":[[50,180],[350,180],[350,220],[50,220]]}");
            void Warns(string what, string body, params string[] want) { var d = AreaDoubts(body); Ok(what, d.Count == want.Length && d.Zip(want, (a, b) => a.Contains(b)).All(x => x), "got: " + string.Join(" | ", d)); } static string Fold(int to) => ",\"controls\":{\"fold\":{\"range\":[0,1],\"drive\":{\"l.rot\":" + to + "}}}";
            Warns("sound areas", Bones + Areas(Box)); Warns("a bow tie", Bones + Areas("\"t\":{\"bind\":\"a\",\"polygon\":[[0,0],[90,90],[90,0],[0,90]]}"), "areas.t: the outline crosses itself near (45, 45)"); Warns("outside", Bones + Areas("\"t\":{\"bind\":\"a\",\"ellipse\":[500,90,50,50]}"), "areas.t: the area is outside the canvas");
            Warns("partly outside is fine", Bones + Areas("\"t\":{\"bind\":\"a\",\"ellipse\":[400,90,50,50]}")); Warns("a bent arm is fine", arm + whole + Fold(90)); Warns("folded onto itself", arm + whole + Fold(-178), "areas.arm: the outline crosses itself at fold=1");
            Warns("in a clip", arm + whole + ",\"clips\":{\"i\":{\"length\":2,\"tracks\":{\"l.rot\":{\"keys\":[[0,0],[1,178]]}}}}", "areas.arm: the outline crosses itself in clip \"i\" at ");
        }
    }
}
