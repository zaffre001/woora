// Bones that follow a curve.
using System;
using System.Collections.Generic;
using System.Linq;
using Woora.Cli;

namespace Woora.Tests
{
    static partial class Tests
    {
        static void PathTests()
        {
            string J(string s) => s.Replace('\'', '"'); const float Deg = 180 / MathF.PI;
            Bone B(Skel s, string n) => s.Rig.Bones.Find(b => b.Name == n);
            float[] P(Skel s, string n) { var b = B(s, n); return At(s, n, b.X, b.Y); }
            float[] Tip(Skel s, string n) { var b = B(s, n); return At(s, n, b.TipX, b.TipY); }
            float Gap(float[] a, float[] b) => MathF.Sqrt((a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]));
            float Rot(Skel s, string n) { var m = s.World[B(s, n).Index]; return MathF.Atan2(m.B, m.A) * Deg; }
            float Wrap(float a) => a - 360 * MathF.Round(a / 360);
            void Is(string what, float[] got, float x, float y, float tol = 0.01f) => Ok(what, Gap(got, new[] { x, y }) <= tol, $"got {got[0]}, {got[1]}, want {x}, {y}");
            bool Untouched(Skel s) => s.World.All(m => m.A == 1 && m.B == 0 && m.C == 0 && m.D == 1 && m.Tx == 0 && m.Ty == 0);
            void Go(Skel s, params (string n, float v)[] set) { foreach (var (n, v) in set) s.Set(n, v); s.Update(0.02f); }

            // ---- at rest: the original picture, to the last digit, wherever the bones lie ----
            string Tail(string more = "", string points = "[[50,203.3],[120.7,170],[200,230],[290,180],[350.1,220]]", string bind = "'root'", string rest = "", string root = "") =>
                J("'bones':{'root':{'at':[33.3,210.7]" + root + "},'far':{'parent':'root','at':[350,220]},'t1':{'parent':'root','at':[60.1,199]},'t2':{'parent':'t1','at':[130,180.3]},'t3':{'parent':'t2','at':[210,225],'tip':[280,190]}},'paths':{'way':{'points':" + points + ",'bind':" + bind + ",'bones':['t1','t2','t3']" + more + "}}" + rest);
            foreach (var more in new[] { "", ",'rotate':'along'", ",'rotate':'keep'", ",'closed':true", ",'stretch':0.5", ",'closed':true,'stretch':1,'rotate':'along'", ",'mix':0.4" })
            { var q = Make(Tail(more)); q.Update(0.02f); Ok("path rest" + more, Untouched(q)); Near("nothing past the ends in the picture", q.PastEnd(q.Rig.Paths[0]), 0, 0); }
            foreach (var bind in new[] { "['root','root','root','far','far']", "{'base':'root','zones':{'far':[350,220,120,80]}}" }) { var q = Make(Tail("", bind: bind)); q.Update(0.02f); Ok("path rest, carried by " + bind, Untouched(q)); }
            var s = Make(Tail("", root: ",'volume':{'center':[200,200],'radius':[200,100,90]}")); s.Update(0.02f); Ok("path rest on a volume", Untouched(s));
            s = Make(Tail("", "[[50,203.3],[120.7,170],[200,230]]")); s.Update(0.02f); Ok("path rest past the end", Untouched(s)); Near("what is past the end in the picture does not count", s.PastEnd(s.Rig.Paths[0]), 0, 0);
            // half on or off changes nothing at rest, and the whole figure takes the path along
            foreach (float mix in new[] { -0.3f, -1 }) { s = Make(Tail()); Go(s, ("way.mix", mix)); Ok($"rest at mix {mix}", Untouched(s)); }
            s = Make(Tail(",'stretch':0.5")); Go(s, ("root.rot", 50), ("root.x", 30), ("root.sx", 0.7f), ("root.sy", 0.7f)); float off = 0; foreach (var b in s.Rig.Bones) off = Math.Max(off, Gap(P(s, b.Name), At(s, "root", b.X, b.Y))); Near("the figure moves, turns and grows as one", off, 0, 2e-3f);
            Near("and nothing lengthens", MathF.Sqrt(s.World[B(s, "t3").Index].A * s.World[B(s, "t3").Index].A + s.World[B(s, "t3").Index].B * s.World[B(s, "t3").Index].B), 1.7f, 1e-3f);
            s = Make(Tail()); Go(s, ("root.sx", -2)); off = 0; foreach (var b in s.Rig.Bones) off = Math.Max(off, Gap(P(s, b.Name), At(s, "root", b.X, b.Y)) + Gap(Tip(s, b.Name), At(s, "root", b.TipX, b.TipY))); Near("and is mirrored as one", off, 0, 2e-3f);

            // ---- a straight line ----
            string Cart(string more = "", string bones = "'cart':{'at':[100,180]}", string run = "['cart']") => J("'bones':{'root':{'at':[0,0]}," + bones + "},'paths':{'rail':{'points':[[100,200],[300,200]],'bind':'root','bones':" + run + more + "}}");
            s = Make(Cart()); Near("length", s.Rig.Paths[0].Length, 200, 1e-3f); Go(s, ("rail.slide", 0.25f)); Is("a quarter of the line", P(s, "cart"), 150, 180); Near("straight on", Rot(s, "cart"), 0, 1e-3f);
            s = Make(Cart()); Go(s, ("rail.slide", 1.5f)); Is("past the end it goes straight on", P(s, "cart"), 400, 180); Near("and says so", s.PastEnd(s.Rig.Paths[0]), 100, 0.01f); Go(s, ("rail.slide", -0.5f)); Is("and before the start", P(s, "cart"), 0, 180); Near("there too", s.PastEnd(s.Rig.Paths[0]), 100, 0.01f);
            s = Make(Cart()); Go(s, ("rail.slide", 0.5f), ("rail.mix", -0.5f), ("cart.y", 30), ("cart.rot", 20)); Is("half on is half way", P(s, "cart"), 150, 195); Near("in its turn too", Rot(s, "cart"), 10, 0.01f);
            Go(s, ("rail.mix", 0)); Is("on, its own channels are covered", P(s, "cart"), 200, 180); Near("its turn too", Rot(s, "cart"), 0, 1e-3f); Go(s, ("rail.mix", -1)); Is("off, it goes by them", P(s, "cart"), 100, 210); Near("off, its own turn", Rot(s, "cart"), 20, 1e-3f); Near("off, it is past nothing", s.PastEnd(s.Rig.Paths[0]), 0, 0);
            s = Make(Cart(",'rotate':'keep'")); Go(s, ("rail.slide", 0.5f), ("cart.rot", 33), ("cart.sx", 0.5f)); Is("keep moves", P(s, "cart"), 200, 180); Near("keep leaves its turn", Rot(s, "cart"), 33, 1e-3f);
            s.PathPoint(s.Rig.Paths[0], 0.75f, out float px, out float py, out float pa); Is("a place on the curve", new[] { px, py }, 250, 200); Near("its direction", pa, 0, 1e-3f);

            // ---- a circle: 1 is once round, equal slides are equal ways, and the bone turns with it ----
            string Ring(int n, float r = 100, float ry = 0) => "[" + string.Join(",", Enumerable.Range(0, n).Select(i => FormattableString.Invariant($"[{200 + r * MathF.Cos(2 * MathF.PI * i / n)},{200 + (ry > 0 ? ry : r) * MathF.Sin(2 * MathF.PI * i / n)}]"))) + "]";
            string Wheel(string more = "", string bones = "'b':{'at':[300,200]}", string run = "['b']", string points = null) => J("'bones':{'root':{'at':[0,0]}," + bones + "},'paths':{'ring':{'closed':true,'points':" + (points ?? Ring(16)) + ",'bind':'root','bones':" + run + more + "}}");
            s = Make(Wheel()); Near("round the circle", s.Rig.Paths[0].Length, 2 * MathF.PI * 100, 0.2f); float worst = 0, turned = 0;
            for (int i = 0; i <= 40; i++) { float u = i / 16f - 1; Go(s, ("ring.slide", u)); float a = 2 * MathF.PI * u; worst = Math.Max(worst, Gap(P(s, "b"), new[] { 200 + 100 * MathF.Cos(a), 200 + 100 * MathF.Sin(a) })); turned = Math.Max(turned, Math.Abs(Wrap(Rot(s, "b") - a * Deg))); } Near("places on the circle, round and round and back", worst, 0, 0.1f); Near("and the turn", turned, 0, 0.5f); Near("a closed curve has no end", s.PastEnd(s.Rig.Paths[0]), 0, 0);
            s = Make(Wheel(bones: "'b':{'at':[270,200]}")); Go(s, ("ring.slide", 0.25f)); Is("beside the curve it stays beside it", P(s, "b"), 200, 270, 0.1f);
            var one = Make(Wheel()); var three = Make(Wheel()); Go(one, ("ring.slide", 0.3f)); Go(three, ("ring.slide", 3.3f)); Near("whole rounds change nothing", Gap(P(one, "b"), P(three, "b")), 0, 0.01f);

            // even distances, also where the points are uneven and after the curve was bent
            foreach (var (what, body, set) in new[] { ("an uneven curve", Wheel(points: "[[300,200],[290,230],[200,320],[180,322],[60,210],[150,90]]"), ("root.x", 0f)), ("a flat ellipse", Wheel(points: Ring(10, 150, 20)), ("root.x", 0f)),
                ("a bent curve", J("'bones':{'root':{'at':[0,0]},'m':{'at':[200,200]},'b':{'at':[100,200]}},'paths':{'ring':{'points':[[100,200],[150,200],[200,200],[300,200]],'bind':['root','root','m','root'],'bones':['b']}}"), ("m.y", 120f)) })
            {
                s = Make(body); Go(s, set); var path = s.Rig.Paths[0]; const int n = 400; var steps = new List<float>(); s.PathPoint(path, 0, out px, out py, out _); float sum = 0;
                for (int i = 1; i <= n; i++) { float w = 0; for (int k = 1; k <= 8; k++) { s.PathPoint(path, (i - 1 + k / 8f) / n, out float x, out float y, out _); w += Gap(new[] { px, py }, new[] { x, y }); px = x; py = y; } steps.Add(w); sum += w; }
                Ok($"equal slides are equal ways on {what}", steps.Max() / steps.Min() < 1.01f, $"{steps.Min()} to {steps.Max()}, {steps.Max() / steps.Min()}");
            }

            // ---- a run of bones ----
            const string Links = "'a':{'at':[100,200]},'b':{'parent':'a','at':[140,200]},'c':{'parent':'b','at':[180,200],'tip':[220,200]}"; const string Abc = "['a','b','c']";
            s = Make(Cart("", Links, Abc)); Ok("a run points at the next by itself", s.Rig.Paths[0].Turn == PathTurn.Chain && Make(Cart()).Rig.Paths[0].Turn == PathTurn.Along);
            Go(s, ("rail.spacing", 0.5f)); Is("spacing, first", P(s, "a"), 100, 200); Is("spacing, second", P(s, "b"), 160, 200); Is("spacing, third", P(s, "c"), 220, 200); Is("without stretch the picture keeps its length", At(s, "a", 140, 200), 140, 200); Go(s, ("rail.spacing", -3)); Is("no less than nothing", P(s, "c"), 100, 200); Ok("finite when all are in one place", s.World.All(m => float.IsFinite(m.A + m.B + m.C + m.D + m.Tx + m.Ty)));
            s = Make(Cart(",'stretch':0.5", Links, Abc)); Go(s, ("rail.spacing", 0.25f)); Is("with stretch it reaches the next", At(s, "a", 140, 200), 150, 200); Is("the last its place", Tip(s, "c"), 250, 200); Is("not wider", At(s, "a", 100, 230), 100, 230); Go(s, ("rail.spacing", 1)); Is("as far as stretch goes", At(s, "a", 140, 200), 160, 200);
            // a corner: a half circle, then each link ends where the next begins, on the curve
            string bend = J("'bones':{'root':{'at':[0,0]}," + Links + ",'m':{'at':[300,200]},'e':{'at':[400,200]}},'paths':{'rail':{'points':[[100,200],[200,200],[300,200],[400,200]],'bind':['root','root','m','e'],'bones':" + Abc);
            foreach (bool stretch in new[] { false, true })
            {
                s = Make(bend + (stretch ? J(",'stretch':1") : "") + "}}"); Go(s, ("m.y", 90), ("m.x", -40), ("e.x", -200), ("e.y", 110), ("rail.slide", 0.3f)); var path = s.Rig.Paths[0]; s.PathKnot(path, 2, out px, out py); Is("the curve goes along with what carries it", new[] { px, py }, 260, 290);
                foreach (var (x, y) in new[] { ("a", "b"), ("b", "c") }) { var from = P(s, x); var to = P(s, y); var end = At(s, x, B(s, y).X, B(s, y).Y); Near($"{x} points at {y}", Wrap((MathF.Atan2(to[1] - from[1], to[0] - from[0]) - MathF.Atan2(end[1] - from[1], end[0] - from[0])) * Deg), 0, 0.01f); Near($"{x} {(stretch ? "reaches" : "nearly reaches")} {y}", Gap(to, end), 0, stretch ? 0.01f : 6); }
                float near = 1e9f; for (int i = 0; i <= 1000; i++) { s.PathPoint(path, i / 1000f, out float x, out float y, out _); near = Math.Min(near, Gap(new[] { x, y }, P(s, "c"))); } Near("the last is on the curve", near, 0, 0.3f);
            }
            s = Make(Cart(",'rotate':'along'", Links, Abc)); Go(s, ("rail.slide", 0.1f)); Near("along on a line", Rot(s, "c"), 0, 1e-3f);
            s = Make(bend + J(",'rotate':'along'}}")); Go(s, ("m.y", 90), ("m.x", -40), ("rail.slide", 0.3f)); { var path = s.Rig.Paths[0]; float best = 1e9f, dir = 0; for (int i = 0; i <= 4000; i++) { s.PathPoint(path, i / 4000f, out float x, out float y, out float a); float d = Gap(new[] { x, y }, P(s, "b")); if (d < best) { best = d; dir = a; } } Near("along is the direction of the curve", Rot(s, "b"), dir, 0.2f); }
            // a curve that grows: places keep their distances, or with stretch their shares
            string grow(string more) => J("'bones':{'root':{'at':[0,0]},'e':{'at':[300,200]}," + Links + "},'paths':{'rail':{'points':[[100,200],[300,200]],'bind':['root','e'],'bones':" + Abc + more + "}}");
            s = Make(grow("")); Go(s, ("e.x", 50)); Is("distances stay", P(s, "c"), 180, 200); s = Make(grow(",'stretch':0.5")); Go(s, ("e.x", 50)); Is("shares stay", P(s, "c"), 200, 200); Is("and the picture grows", Tip(s, "c"), 250, 200); Go(s, ("e.x", 200)); Is("up to the stretch", P(s, "c"), 220, 200); Go(s, ("e.x", -50)); Is("and shrinks", Tip(s, "c"), 190, 200);

            // a run all around a closed curve goes on over the place where it begins
            string Track(string more = "") { var ring = new List<string>(); for (int i = 0; i < 12; i++) ring.Add(FormattableString.Invariant($"'k{i}':{{{(i == 0 ? "" : $"'parent':'k{i - 1}',")}'at':[{200 + 100 * MathF.Cos(0.3f + i * MathF.PI / 6)},{200 + 100 * MathF.Sin(0.3f + i * MathF.PI / 6)}]}}")); return Wheel(more, string.Join(",", ring), "[" + string.Join(",", Enumerable.Range(0, 12).Select(i => $"'k{i}'")) + "]"); }
            s = Make(Track()); s.Update(0.02f); Ok("a track at rest", Untouched(s)); Go(s, ("ring.slide", 1 / 12f)); worst = 0; for (int i = 0; i < 12; i++) { var b = B(s, "k" + (i + 1) % 12); worst = Math.Max(worst, Gap(P(s, "k" + i), new[] { b.X, b.Y })); } Near("a track moves on by one link", worst, 0, 0.1f);
            // looping clips: from 0 to 1 is no jump on a closed curve, and by itself it goes evenly
            string lap = J(",'clips':{'go':{'length':2,'tracks':{'ring.slide':{'keys':[[0,0],[2,1]]}}}}"); s = Make(Wheel() + lap); s.Play("go"); s.Settle(); var was = P(s, "b"); var first = was; float hi = 0, lo = 1e9f;
            for (int i = 0; i < 480; i++) { s.Update(Skel.Step); var now = P(s, "b"); hi = Math.Max(hi, Gap(now, was)); lo = Math.Min(lo, Gap(now, was)); was = now; } Ok("round and round without a jolt", hi < 1.02f * lo, $"{lo} to {hi}"); Near("the loop closes", Gap(first, was), 0, 0.02f);
            Ok("whole rounds only", !Load(Wheel() + lap.Replace("[2,1]", "[2,1.5]")).Ok && !Load(Wheel().Replace("\"closed\":true,", "") + lap).Ok && Load(Wheel() + lap.Replace("[2,1]", "[2,-3]")).Ok && !Load(Wheel() + lap.Replace("ring.slide", "ring.mix")).Ok);

            // ---- what hangs from the bones, and what they hang from ----
            // a chain on a bone that goes round: no jolt when the turn starts again from the other side
            foreach (float hang in new[] { 0f, 1 }) foreach (var mode in new[] { SkelPhysics.Run, SkelPhysics.Hold })
            {
                s = Make(J("'chains':{'f':{'parent':'b','path':[[300,200],[340,200]],'bones':2,'spring':{'hang':" + hang + ",'damping':1}}},") + Wheel() + lap); s.Play("go"); s.Settle(); s.Physics = mode; was = At(s, "f_2", 340, 200); hi = 0; float most = 0;
                for (int i = 0; i < 600; i++) { s.Update(0.007f); var now = At(s, "f_2", 340, 200); hi = Math.Max(hi, Gap(now, was)); was = now; most = Math.Max(most, Math.Abs(Gap(now, P(s, "b")) - 40)); } Ok($"a chain goes round, hang {hang}, {mode}", hi < 5 && most < 12, $"{hi} in a frame, {most}");
            }
            string Ball(string order) { var parts = new Dictionary<string, string> { ["a"] = "'a':{'at':[100,200]}", ["m"] = "'m':{'parent':'h','at':[200,200]}", ["n"] = "'n':{'at':[300,200]}" }; return J("'paths':{'rail':{'bones':['a'],'bind':['n','m','n'],'points':[[100,200],[200,200],[300,200]]}},'helpers':{'h':{'at':[200,200],'place':{'n':0.5}}},'bones':{" + string.Join(",", order.Select(c => parts[c.ToString()])) + "}"); }
            s = Make(Ball("amn")); Go(s, ("n.y", 40), ("rail.slide", 0.5f)); Is("a curve on a bone on a helper, any order", P(s, "a"), 200, 220, 0.05f); var t2 = Make(Ball("nma")); Go(t2, ("n.y", 40), ("rail.slide", 0.5f)); Near("the order of writing does not matter", Gap(P(s, "a"), P(t2, "a")), 0, 0);
            s = Make(J("'helpers':{'h':{'at':[50,50],'place':{'cart':1}}},") + Cart()); Go(s, ("rail.slide", 0.5f)); Is("a helper follows a bone on a path", P(s, "h"), 150, 50);
            s = Make(J("'ik':{'arm':{'bones':['u','l'],'target':'cart'}},") + Cart("", "'cart':{'at':[100,180]},'u':{'parent':'cart2','at':[20,100]},'l':{'parent':'u','at':[50,170]},'cart2':{'at':[20,100]}")); Go(s, ("rail.slide", 0.05f)); Near("a limb reaches for a bone on a path", Gap(At(s, "l", 100, 180), P(s, "cart")), 0, 0.01f);
            s = Make(J("'ik':{'arm':{'bones':['u','l'],'target':'t'}},") + Cart("", "'cart':{'parent':'l','at':[100,180]},'u':{'at':[20,100]},'l':{'parent':'u','at':[50,170]},'t':{'at':[100,180]}")); Go(s, ("t.x", -20), ("rail.slide", 0.5f)); Is("a bone on a path under a limb", P(s, "cart"), 200, 180, 0.01f);
            // a curve that a chain carries
            s = Make(J("'chains':{'f':{'parent':'root','path':[[100,200],[300,200]],'bones':2,'spring':{'hang':0}}},'bones':{'root':{'at':[0,0]},'cart':{'at':[300,200]}},'paths':{'rail':{'points':[[100,200],[200,200],[300,200]],'bind':['f_1','f_2','f_2'],'bones':['cart'],'stretch':1}}")); s.Settle(); Go(s, ("f.rot", 60)); s.Settle(); Near("a curve on a chain", Gap(P(s, "cart"), At(s, "f_2", 300, 200)), 0, 0.02f); Ok("that has bent", P(s, "cart")[1] > 260);

            // MoveTo does not add up, and holds when the path lets go
            s = Make(Cart()); for (int i = 0; i < 50; i++) { s.MoveTo("cart", 250, 100); s.Update(1 / 60f); } Is("the path holds it", P(s, "cart"), 100, 180); s.Set("rail.mix", -1); s.Update(1 / 60f); Is("and there it is when let go", P(s, "cart"), 250, 100);

            // ---- clothes ----
            string worn = J(",'skins':{'k':{'default':null,'options':{'on':{'with':['rail']},'bone':{'with':['rail','cart']}}}}"); s = Make(J("'chains':{'f':{'parent':'cart','path':[[100,180],[100,260]],'bones':3}},") + Cart() + worn); Go(s, ("rail.slide", 0.5f), ("cart.y", 25));
            Ok("a path that is off", !s.Active(s.Rig.Paths[0]) && !s.Active(B(s, "cart"))); s.Wear("k", "on"); s.Update(0); Ok("needs its bones", !s.Active(s.Rig.Paths[0])); Is("and does nothing without", P(s, "cart"), 100, 180); s.Wear("k", "bone"); s.Update(0); Is("on", P(s, "cart"), 200, 180); Ok("both on", s.Active(s.Rig.Paths[0]));
            s = Make(J("'chains':{'f':{'parent':'cart','path':[[100,180],[100,260]],'bones':3}},") + Cart() + worn.Replace(",\"cart\"", "")); Go(s, ("rail.slide", 0.5f), ("cart.y", 25)); Is("off, by its own channels", P(s, "cart"), 100, 205); s.Settle(); s.Wear("k", "on"); s.Update(0); Is("at once when worn", P(s, "cart"), 200, 180); hi = 0; for (int i = 0; i < 60; i++) { s.Update(1 / 60f); hi = Math.Max(hi, Gap(At(s, "f_3", 100, 260), new[] { 200f, 260f })); } Near("what hangs from it goes along without feeling it", hi, 0, 0.05f);

            // ---- the same every time, nothing new per frame, and numbers stay numbers ----
            string busy = J("'chains':{'f':{'parent':'c','path':[[220,200],[260,200]],'bones':3}},") + bend + J(",'stretch':0.4}},'clips':{'go':{'length':2,'tracks':{'m.y':{'wave':[[80,1,0]]},'e.x':{'wave':[[60,2,0]]},'rail.slide':{'wave':[[0.3,1,0.2]]},'rail.mix':{'wave':[[0.4,1,0]]}}}}");
            var u1 = Make(busy); var u2 = Make(busy); foreach (var q in new[] { u1, u2 }) { q.Play("go"); q.Settle(0.5f); for (int i = 0; i < 100; i++) q.Update(0.013f); } Ok("the same every time", u1.World.Zip(u2.World, (a, b) => a.Equals(b)).All(x => x));
            long mem = GC.GetAllocatedBytesForCurrentThread(); for (int i = 0; i < 200; i++) u1.Update(0.013f); Near("no garbage", GC.GetAllocatedBytesForCurrentThread() - mem, 0, 0);
            foreach (var set in new[] { "root.sx=-1", "root.sx=-1,root.sy=-1", "m.x=-200,e.x=-300", "m.x=-100,e.x=-200,root.x=100", "a.sx=-1,a.sy=-1", "rail.slide=1e7", "rail.slide=-1e7", "rail.spacing=1e6", "rail.mix=5", "rail.mix=-5", "a.sx=-2" })
            { s = Make(bend.Replace("\"a\":{", "\"a\":{\"parent\":\"root\",") + J(",'stretch':0.4}}")); foreach (var v in set.Split(',')) s.Set(v.Split('=')[0], float.Parse(v.Split('=')[1])); s.Update(0.02f); s.Update(0.02f); Ok("finite with " + set, s.World.All(m => float.IsFinite(m.A + m.B + m.C + m.D + m.Tx + m.Ty))); }

            // ---- check, and what moves with what ----
            List<string> Told(string body, params string[] bound) { var r = Load(body); var l = new List<string>(); if (!r.Ok) l.Add("broken: " + string.Join(" | ", r.Issues)); else Program.CheckPaths(r, new HashSet<string>(bound), (p, m, h) => l.Add(p + ": " + m)); return l; }
            var told = Told(Cart(), "cart"); Ok("nothing to say", told.Count == 0, string.Join(" | ", told)); told = Told(Cart(), "root"); Ok("a path that nothing uses", told.Count == 1 && told[0].StartsWith("paths.rail: no layer"), string.Join(" | ", told));
            told = Told(Cart(more: "", bones: "'cart':{'at':[200,20]}"), "cart"); Ok("far from the curve", told.Count == 1 && told[0].Contains("\"cart\" is 180px from the curve"), string.Join(" | ", told)); told = Told(Cart(bones: "'cart':{'at':[340,200]}"), "cart"); Ok("past the end", told.Count == 1 && told[0].Contains("40px past the end"), string.Join(" | ", told));
            told = Told(J("'helpers':{'h':{'at':[50,50],'place':{'cart':1}}},") + Cart(), "h"); Ok("a helper that follows it is enough", told.Count == 0, string.Join(" | ", told)); told = Told(Cart("", Links, Abc), "c"); Ok("so is the last of a run", told.Count == 0, string.Join(" | ", told));

            // ---- messages ----
            void Bad(string what, string path, string at, string says, string bones = Links, string more = "") => Error(what, J("'bones':{'root':{'at':[0,0]}," + bones + "}" + more + ",'paths':{'rail':{" + path + "}}"), "paths.rail" + at, says);
            const string Pts = "'points':[[100,200],[300,200]],", On = "'bind':'root',", Run = "'bones':" + Abc;
            Bad("no points", On + Run, ".points", "points is required"); Bad("one point", "'points':[[1,2]]," + On + Run, ".points", "at least 2 points"); Bad("two points closed", Pts + "'closed':true," + On + Run, ".points", "at least 3 points"); Bad("twice the same point", "'points':[[1,2],[1,2],[5,5]]," + On + Run, ".points", "points 1 and 2"); Bad("closed by hand", "'closed':true,'points':[[1,2],[50,2],[50,50],[1,2]]," + On + Run, ".points", "goes back to the first point by itself");
            Bad("no bind", Pts + Run, ".bind", "bind is required"); Bad("bind too short", Pts + "'bind':['root']," + Run, ".bind", "1 bones for 2 points"); Bad("misspelled carrier", Pts + "'bind':['root','rot']," + Run, ".bind[1]", "did you mean \"root\""); Bad("misspelled carrier of all", Pts + "'bind':'rot'," + Run, ".bind", "did you mean \"root\"");
            Bad("no bones", Pts + On.TrimEnd(','), ".bones", "bones is required"); Bad("misspelled bone", Pts + On + "'bones':['a','bb']", ".bones[1]", "did you mean"); Bad("not a run", Pts + On + "'bones':['a','c']", ".bones[1]", "its parent is \"b\""); Bad("backwards", Pts + On + "'bones':['b','a']", ".bones[1]", "from the parent on"); Bad("unknown key", Pts + On + Run + ",'slide':1", "", "unknown key \"slide\"");
            Bad("way to turn", Pts + On + Run + ",'rotate':'tangent'", ".rotate", "use along"); Bad("nothing to point at", Pts + On + "'bones':['a'],'rotate':'chain'", ".rotate", "no next bone and no tip"); Bad("mix", Pts + On + Run + ",'mix':2", ".mix", "use 0..1"); Bad("stretch", Pts + On + Run + ",'stretch':-1", ".stretch", "use 0..2");
            Bad("carried by its own bone", Pts + "'bind':['root','b']," + Run, ".bind", "\"b\" follows the curve"); Bad("carried by what hangs from it", Pts + "'bind':['root','d']," + Run, ".bind", "because it hangs from \"c\"", Links + ",'d':{'parent':'c','at':[300,200]}");
            Bad("a chain on it", Pts + On + "'bones':['f_1']", ".bones[0]", "moves by physics", more: ",'chains':{'f':{'parent':'root','path':[[0,0],[0,50]]}}"); Bad("a helper on it", Pts + On + "'bones':['h']", ".bones[0]", "is a helper", more: ",'helpers':{'h':{'at':[0,0],'place':{'root':0.5}}}");
            Bad("a limb on it", Pts + On + "'bones':['b','c']", ".bones[0]", "belongs to the limb \"k\"", more: ",'ik':{'k':{'bones':['a','b'],'target':'root'}}"); Error("two paths", J("'bones':{'root':{'at':[0,0]}," + Links + "},'paths':{'p':{" + Pts + On + "'bones':['a']},'q':{" + Pts + On + "'bones':['a']}}"), "paths.q.bones[0]", "already follows the path \"p\"");
            Bad("a cycle through a limb", Pts + "'bind':['root','e']," + Run, ".bind", "\"rail\" needs \"e\", \"e\" needs \"c\", \"c\" needs \"b\", \"b\" needs \"rail\"", Links + ",'e':{'at':[300,200]}", ",'ik':{'k':{'bones':['e'],'target':'c'}}"); Error("two paths wait for each other", J("'bones':{'a':{'at':[0,0]},'b':{'at':[50,0]}},'paths':{'p':{" + Pts + "'bind':'b','bones':['a']},'q':{" + Pts + "'bind':'a','bones':['b']}}"), "paths.p.bind", "\"p\" needs \"q\", \"q\" needs \"p\"");
            Error("a cycle through a helper", J("'bones':{'a':{'at':[0,0]}},'helpers':{'h':{'at':[9,9],'place':{'a':1}}},'paths':{'p':{" + Pts + "'bind':'h','bones':['a']}}"), "helpers.h", "waits for itself"); Error("a form moves it", J("'bones':{'root':{'at':[0,0]}," + Links + "},'paths':{'rail':{" + Pts + On + Run + "}},'controls':{'v':{'drive':{'root.x':1}}},'forms':{'f':{'by':'v','bones':['a'],'points':{'p':[100,200]},'keys':[{'at':1,'move':{'p':[5,5]}}]}}"), "forms.f.bones[0]", "follows the path \"rail\"");
            Error("its channels", J("'bones':{'root':{'at':[0,0]}," + Links + "},'paths':{'rail':{" + Pts + On + Run + "}},'clips':{'c':{'length':1,'tracks':{'rail.rot':1}}}"), "clips.c.tracks.rail.rot", "slide, spacing, mix"); Error("one bone has no spacing", J("'bones':{'root':{'at':[0,0]}," + Links + "},'paths':{'rail':{" + Pts + On + "'bones':['a']}},'clips':{'c':{'length':1,'tracks':{'rail.spacing':1}}}"), "clips.c.tracks.rail.spacing", "slide, mix"); Error("its name", J("'bones':{'root':{'at':[0,0]}," + Links + "},'paths':{'a':{" + Pts + On + Run + "}}"), "paths.a", "already used");
        }
    }
}
