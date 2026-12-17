using System;
using System.Linq;
using Skel2D.Cli;

namespace Skel2D.Tests
{
    static partial class Tests
    {
        static void IkTests()
        {
            string J(string s) => s.Replace('\'', '"');
            const float Deg = 180 / MathF.PI;
            // a leg with its knee to the right, under hips that can move, and a foot under the root. The foot comes last in the file
            string LegBones(string more = "") => "'bones':{'root':{'at':[200,390]},'hips':{'parent':'root','at':[200,100]},'thigh':{'parent':'hips','at':[200,100]},'shin':{'parent':'thigh','at':[230,200]},"
                                              + "'toe':{'parent':'shin','at':[215,310]}" + more + ",'foot':{'parent':'root','at':[200,300]}}";
            string Leg(string ik = "", string more = "", string rest = "") => J(LegBones(more) + ",'ik':{'leg':{'bones':['thigh','shin'],'target':'foot'" + ik + "}}" + rest);
            float Gap(Skel s, string last, string target) { var t = s.Rig.Bones.Find(b => b.Name == target); var p = At(s, last, t.X, t.Y); var q = At(s, target, t.X, t.Y); return MathF.Sqrt((p[0] - q[0]) * (p[0] - q[0]) + (p[1] - q[1]) * (p[1] - q[1])); }
            float Off(Skel s) { float w = 0; foreach (var b in s.Rig.Bones) { var m = s.World[b.Index]; foreach (var (x, y) in new[] { (0f, 0f), (400f, 0f), (0f, 400f), (400f, 400f) }) w = Math.Max(w, Math.Abs(m.X(x, y) - x) + Math.Abs(m.Y(x, y) - y)); } return w; }

            // rest: at 0 every bone is exactly where the picture has it
            var s = Make(Leg()); s.Update(0.02f); Near("ik rest", Off(s), 0, 1e-4f); Ok("ik bend from the picture", s.Rig.Iks[0].Bend == 1);
            Near("ik rest with soft", Off(Make(Leg(",'soft':500"))), 0, 1e-4f); Ok("ik soft is cut to the room in the picture", Math.Abs(s.Rig.Iks[0].Soft) < 1e-6f && Math.Abs(Make(Leg(",'soft':500")).Rig.Iks[0].Soft - 8.806f) < 0.01f, $"soft {Make(Leg(",'soft':500")).Rig.Iks[0].Soft}");
            foreach (var (x, y) in new[] { (200, 200), (200.004f, 200), (190, 150), (204, 250), (120, 210), (201, 105) })
                foreach (var (tx, ty) in new[] { (200, 300), (203, 297), (330, 100), (200.5f, 101) })
                {
                    s = new Skel(Load(J($"'bones':{{'a':{{'at':[200,100]}},'b':{{'parent':'a','at':[{x},{y}]}},'t':{{'at':[{tx},{ty}]}}}},'ik':{{'l':{{'bones':['a','b'],'target':'t','soft':9}}}}"))); s.Update(0.02f);
                    Near($"ik rest with the joint at {x},{y} and the target at {tx},{ty}", Off(s), 0, 0.01f);
                }

            // reach: many targets, both sides, through a hip that is moved, turned and stretched unevenly, and bones with their own scale
            float worst = 0; int wrong = 0, n = 0; uint seed = 5; float Rnd(float lo, float hi) { seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5; return lo + (hi - lo) * (seed & 0xFFFFFF) / 16777216f; }
            var flipped = J(LegBones() + ",'ik':{'leg':{'bones':['thigh','shin'],'target':'foot'}}").Replace("[230,200]", "[170,200]").Replace("[215,310]", "[185,310]");
            foreach (var (name, set) in new[] { ("plain", 0), ("moved and turned hips", 1), ("stretched hips", 2), ("bones with even scale", 3), ("bones with uneven scale", 4) })
                foreach (var body in new[] { Leg(), flipped })
                {
                    s = Make(body); int bend = s.Rig.Iks[0].Bend; float kx = body == flipped ? 170 : 230; worst = 0; wrong = 0; n = 0;
                    for (int i = 0; i < 400; i++)
                    {
                        s.ClearSet(); float sx = 1, sy = 1;
                        if (set > 0) { s.Set("hips.rot", Rnd(-170, 170)); s.Set("hips.x", Rnd(-40, 40)); s.Set("hips.y", Rnd(-40, 40)); s.Set("root.rot", Rnd(-20, 20)); s.Set("thigh.rot", Rnd(-30, 30)); s.Set("shin.rot", Rnd(-30, 30)); }
                        if (set == 2) { s.Set("hips.sx", Rnd(-0.3f, 0.5f)); s.Set("hips.sy", Rnd(-0.3f, 0.5f)); }
                        if (set == 3) { sx = sy = Rnd(0.7f, 1.4f); s.Set("shin.sx", Rnd(-0.3f, 0.3f)); s.Set("shin.sy", Rnd(-0.3f, 0.3f)); s.Set("shin.x", Rnd(-10, 10)); s.Set("shin.y", Rnd(-10, 10)); }
                        if (set == 4) { sx = Rnd(0.7f, 1.4f); sy = Rnd(0.7f, 1.4f); }
                        s.Set("thigh.sx", sx - 1); s.Set("thigh.sy", sy - 1); s.Update(Skel.Step);
                        float a = Rnd(0, 6.283f), r = set < 2 ? Rnd(5, 205) : set == 2 ? Rnd(10, 135) : Rnd(62, 112), px = At(s, "thigh", 200, 100)[0], py = At(s, "thigh", 200, 100)[1]; // inside every limb's range
                        s.MoveTo("foot", px + r * MathF.Cos(a), py + r * MathF.Sin(a)); s.Update(Skel.Step); n++;
                        Near("ik target placed", At(s, "foot", 200, 300)[0], px + r * MathF.Cos(a), 0.01f);
                        worst = Math.Max(worst, Gap(s, "shin", "foot")); Ok("ik says within reach", s.OutOfReach(s.Rig.Iks[0]) == 0);
                        var h = At(s, "thigh", 200, 100); var k = At(s, "shin", kx, 200); var e = At(s, "shin", 200, 300);
                        if (((k[0] - h[0]) * (e[1] - k[1]) - (k[1] - h[1]) * (e[0] - k[0])) * bend <= 0) wrong++;
                    }
                    Near($"ik reach, {name}, bend {bend}, {n} targets", worst, 0, 0.05f); Ok($"ik joint side, {name}, bend {bend}", wrong == 0, $"{wrong} on the wrong side");
                }

            // a chest that breathes wider but not taller moves the shoulder, and the hand still stays where it was
            s = Make(J("'bones':{'chest':{'at':[200,380],'volume':{'center':[200,200],'radius':[100,150,80]}},'arm':{'parent':'chest','at':[120,150]},'fore':{'parent':'arm','at':[60,200]},'hand':{'at':[90,260]}},'ik':{'a':{'bones':['arm','fore'],'target':'hand'}}"));
            s.Set("chest.sx", 0.2f); s.Set("chest.rot", 5); s.Set("chest.turn", 12); s.Update(0.02f); Near("ik under a stretched, turned volume", Gap(s, "fore", "hand"), 0, 0.01f); Ok("the shoulder did move", Math.Abs(At(s, "arm", 120, 150)[0] - 120) > 5);

            // out of reach: straight at the target, as far as it goes. Too close: folded, and still pointing at it
            float full = 2 * MathF.Sqrt(30 * 30 + 100 * 100);
            foreach (float a in new[] { 0f, 0.7f, 2, 3.1f, 4.4f })
            {
                s = Make(Leg()); s.MoveTo("foot", 200 + 400 * MathF.Cos(a), 100 + 400 * MathF.Sin(a)); s.Update(0.02f); var k = At(s, "shin", 230, 200); var e = At(s, "shin", 200, 300);
                Near("ik stretched end x", e[0], 200 + full * MathF.Cos(a), 0.01f); Near("ik stretched end y", e[1], 100 + full * MathF.Sin(a), 0.01f); Near("ik stretched joint x", k[0], 200 + full / 2 * MathF.Cos(a), 0.01f); Near("ik out of reach by", s.OutOfReach(s.Rig.Iks[0]), 400 - full, 0.01f);
            }
            string shortShin = J("'bones':{'a':{'at':[200,100]},'b':{'parent':'a','at':[210,200]},'t':{'at':[200,240]}},'ik':{'l':{'bones':['a','b'],'target':'t'}}");
            s = Make(shortShin); s.MoveTo("t", 230, 100); s.Update(0.02f); var p = At(s, "b", 200, 240); float least = MathF.Sqrt(100 * 100 + 10 * 10) - MathF.Sqrt(40 * 40 + 10 * 10); Near("ik too close x", p[0], 200 + least, 0.01f); Near("ik too close y", p[1], 100, 0.01f);

            // degenerate poses stay finite
            bool Finite(Skel q) { foreach (var m in q.World) if (!float.IsFinite(m.A + m.B + m.C + m.D + m.Tx + m.Ty)) return false; return true; }
            foreach (var set in new[] { "foot.y=-200", "thigh.sx=-1,thigh.sy=-1", "thigh.sx=-1", "shin.sx=-1,shin.sy=-1", "hips.sx=-1", "hips.sx=-1,hips.sy=-1", "shin.x=-30,shin.y=-100", "thigh.sx=-2", "thigh.sx=2,thigh.sy=-0.9,foot.x=90", "foot.x=1e7", "leg.mix=-5", "leg.mix=5" })
            {
                s = Make(Leg(",'soft':12")); foreach (var v in set.Split(',')) s.Set(v.Split('=')[0], float.Parse(v.Split('=')[1])); s.Update(0.02f); s.Update(0.02f); Ok("ik finite with " + set, Finite(s));
            }
            s = Make(Leg()); s.Set("thigh.sx", -2); s.Set("foot.x", 40); s.Set("foot.y", -60); s.Update(0.02f); Near("ik with a mirrored bone", Gap(s, "shin", "foot"), 0, 0.05f);
            s = Make(Leg()); s.Set("hips.sx", -2); s.Set("foot.x", 40); s.Set("foot.y", -60); s.Update(0.02f); Near("ik under a mirrored parent", Gap(s, "shin", "foot"), 0, 0.05f);
            s = Make(J("'bones':{'a':{'at':[200,100]},'b':{'parent':'a','at':[200,100]},'t':{'at':[200,200]}},'ik':{'l':{'bones':['a','b'],'target':'t'}}")); s.MoveTo("t", 300, 100); s.Update(0.02f); Near("ik without a first length still aims", At(s, "b", 200, 200)[0], 300, 0.01f);
            s = Make(J("'bones':{'a':{'at':[200,100]},'b':{'parent':'a','at':[200,200]},'t':{'at':[200,200]}},'ik':{'l':{'bones':['a','b'],'target':'t'}}")); s.MoveTo("t", 300, 100); s.Update(0.02f); Near("ik without a second length still aims", At(s, "b", 200, 200)[0], 300, 0.01f);

            // soft: the reach has no step and no kink, the knee never moves fast, and before the soft part nothing changes
            (float end, float knee) Pull(Skel q, float y) { q.MoveTo("foot", 200, 100 + y); q.Update(Skel.Step); float e = At(q, "shin", 200, 300)[1] - 100; var h = At(q, "thigh", 200, 100); var k = At(q, "shin", 230, 200); return (e, MathF.Abs(k[0] - h[0])); }
            var hard = Make(Leg()); var soft = Make(Leg(",'soft':8")); float stepMax = 0, kinkMax = 0, kneeSoft = 0, kneeHard = 0, before = 0; const float G = 0.05f; float? e1 = null, e2 = null, ks = null, kh = null;
            for (float y = 190; y < 260; y += G)
            {
                var a = Pull(soft, y); var b = Pull(hard, y);
                if (y < full - 8) before = Math.Max(before, Math.Abs(a.end - y));
                if (e1 != null) { stepMax = Math.Max(stepMax, Math.Abs(a.end - e1.Value)); kneeSoft = Math.Max(kneeSoft, Math.Abs(a.knee - ks.Value) / G); kneeHard = Math.Max(kneeHard, Math.Abs(b.knee - kh.Value) / G); }
                if (e2 != null) kinkMax = Math.Max(kinkMax, Math.Abs(a.end - 2 * e1.Value + e2.Value) / G); // change of slope from one step to the next
                e2 = e1; e1 = a.end; ks = a.knee; kh = b.knee;
            }
            Near("ik before the soft part", before, 0, 0.01f); Ok("ik soft has no step", stepMax < 1.05f * G, $"{stepMax} for a {G}px move"); Ok("ik soft has no kink", kinkMax < 0.02f, $"slope changes by {kinkMax}"); Ok("ik soft keeps the knee calm", kneeSoft < 2 && kneeHard > 5 * kneeSoft, $"soft {kneeSoft} px per px, hard {kneeHard}");
            Near("ik soft behind at full stretch", full - Pull(soft, full).end, 8 * MathF.Exp(-1), 0.01f); Near("ik soft end of the way", Pull(soft, full + 100).end, full, 0.01f);

            // mix: 0 follows its own channels, 1 the target, half way is half the angle
            float Rot(Skel q, string bone) { var b = q.Rig.Bones.Find(z => z.Name == bone); var u = At(q, bone, 0, 0); var v = At(q, bone, 100, 0); return MathF.Atan2(v[1] - u[1], v[0] - u[0]) * Deg; }
            float Turned(float a) => a - 360 * MathF.Round(a / 360);
            float[] Mixed(string ik, float mix, float own) { var q = Make(Leg(ik)); q.Set("leg.mix", mix); q.Set("thigh.rot", own); q.Set("shin.rot", -10); q.Set("foot.x", 60); q.Set("foot.y", -40); q.Update(0.02f); float t = Rot(q, "thigh"); return new[] { t, Turned(Rot(q, "shin") - t), Gap(q, "shin", "foot") }; }
            var m0 = Mixed("", -1, 20); var mh = Mixed("", -0.5f, 20); var m1 = Mixed("", 0, 20); Near("ik mix 0, first", m0[0], 20, 0.001f); Near("ik mix 0, second", m0[1], -10, 0.001f); Near("ik mix 1", m1[2], 0, 0.01f); Ok("ik mix 1 covers the own turn", Math.Abs(m1[0] - Mixed("", 0, 0)[0]) < 0.01f);
            Near("ik mix half, first", mh[0], (m0[0] + m1[0]) / 2, 0.01f); Near("ik mix half, second", mh[1], (m0[1] + m1[1]) / 2, 0.01f); Near("ik rig mix", Mixed(",'mix':0.5", 0, 20)[0], mh[0], 0.001f); Near("ik mix stops at 1", Mixed(",'mix':0.5", 3, 20)[0], m1[0], 0.001f);
            s = Make(Leg("", "", ",'clips':{'c':{'length':2,'tracks':{'leg.mix':{'keys':[[0,0],[1,-1]]},'foot.x':30,'thigh.rot':{'wave':[[25,1,0]]}}}}")); s.Play("c"); s.Settle(); float was = Rot(s, "thigh"), jump = 0; for (int i = 0; i < 480; i++) { s.Update(Skel.Step); float a = Rot(s, "thigh"); jump = Math.Max(jump, Math.Abs(a - was)); was = a; } Ok("ik mix in a clip has no jump", jump < 1.5f, $"{jump} degrees in one step");

            // one bone aims along the line from its pivot to where the target was in the picture
            string aim = J("'bones':{'p':{'at':[200,200]},'gun':{'parent':'p','at':[200,200],'tip':[260,200]},'t':{'at':[300,210]}},'ik':{'aim':{'bones':['gun'],'target':'t'}}");
            s = Make(aim); s.Update(0.02f); Near("ik aim rest", Off(s), 0, 1e-4f); s.Set("p.rot", 40); s.Set("p.sx", 0.4f);
            for (int i = 0; i < 12; i++) { float a = i * MathF.PI / 6 + 0.1f; s.MoveTo("t", 200 + 70 * MathF.Cos(a), 200 + 70 * MathF.Sin(a)); s.Update(0.02f); var e = At(s, "gun", 300, 210); Near($"ik aim {i}", Turned((MathF.Atan2(e[1] - 200, e[0] - 200) - a) * Deg), 0, 0.01f); }
            // half mixed, an aim that passes straight behind keeps turning instead of flipping to the other side
            s = Make(aim); s.Set("aim.mix", -0.5f); s.Update(0.02f); was = 0; jump = 0; for (int i = 0; i <= 230; i++) { float a = i / Deg + MathF.Atan2(10, 100); s.MoveTo("t", 200 + 100 * MathF.Cos(a), 200 + 100 * MathF.Sin(a)); s.Update(Skel.Step); float r = Rot(s, "gun"); jump = Math.Max(jump, Math.Abs(Turned(r - was))); was = r; } Ok("ik half aim passes behind", jump < 0.6f, $"{jump} degrees"); Near("ik half aim past behind", Turned(was), 115, 0.1f);

            // what came before Settle() does not matter
            s = Make(aim); s.Set("aim.mix", -0.5f); foreach (float a in new[] { 1.5f, 3, 3.5f }) { s.MoveTo("t", 200 + 100 * MathF.Cos(a), 200 + 100 * MathF.Sin(a)); s.Update(Skel.Step); } was = Rot(s, "gun"); s.Settle(); var fresh = Make(aim); fresh.Set("aim.mix", -0.5f); fresh.MoveTo("t", 200 + 100 * MathF.Cos(3.5f), 200 + 100 * MathF.Sin(3.5f)); fresh.Settle(); Near("ik settles the same", Rot(s, "gun"), Rot(fresh, "gun"), 0.001f); Ok("ik had gone the long way", Math.Abs(Turned(was - Rot(s, "gun"))) > 170);

            // what hangs from the limb sees the solved turn: a child bone, and a chain that keeps its angle to the hand
            string sleeve = ",'chains':{'c':{'parent':'shin','path':[[200,300],[200,360]],'bones':1,'spring':{'hang':HANG}}}";
            foreach (var (hang, part) in new[] { ("0", 1f), ("1", 0f), ("0.5", 0.5f) })
            {
                s = Make(J(LegBones() + sleeve.Replace("HANG", hang) + ",'ik':{'leg':{'bones':['thigh','shin'],'target':'foot'}}")); s.Set("foot.x", -70); s.Set("foot.y", -50); s.Settle(); float r = Rot(s, "shin"); Ok("ik turned the shin", Math.Abs(r) > 10);
                Near($"ik chain with hang {hang}", Rot(s, "c_1"), part * r, 0.1f); Near("ik chain root", At(s, "c_1", 200, 300)[0], 130, 0.01f); Near("ik child bone", Rot(s, "toe"), r, 0.001f);
            }
            // an arm that swings over the top from side to side does not spin the sleeve on it
            s = Make(J("'bones':{'a':{'at':[200,200]},'b':{'parent':'a','at':[190,260]},'t':{'at':[200,320]}},'chains':{'c':{'parent':'b','path':[[200,320],[200,380]],'bones':1,'spring':{'hang':0.3}}},'ik':{'l':{'bones':['a','b'],'target':'t'}}"));
            s.MoveTo("t", 290, 150); s.Settle(); was = Rot(s, "c_1"); jump = 0; for (int i = 0; i < 960; i++) { float a = -MathF.PI / 2 + 0.9f * MathF.Cos(i * MathF.PI / 240); s.MoveTo("t", 200 + 105 * MathF.Cos(a), 200 + 105 * MathF.Sin(a)); s.Update(Skel.Step); float r = Rot(s, "c_1"); if (i > 5) jump = Math.Max(jump, Math.Abs(Turned(r - was))); was = r; } Ok("ik arm overhead leaves the chain calm", jump < 3, $"{jump} degrees in one step");

            // order: bone numbers stay, the foot and the bones above it come before the thigh, parents stay first
            s = Make(Leg("", ",'ground':{'parent':'root','at':[200,380]}").Replace("\"foot\":{\"parent\":\"root\"", "\"foot\":{\"parent\":\"ground\"")); int At2(string b) => Array.IndexOf(s.Rig.Order, s.Rig.Bones.FindIndex(q => q.Name == b));
            Ok("ik order", At2("ground") < At2("foot") && At2("foot") < At2("thigh") && s.Rig.Bones.All(b => b.Parent < 0 || Array.IndexOf(s.Rig.Order, b.Parent) < Array.IndexOf(s.Rig.Order, b.Index)) && s.Rig.Order.OrderBy(q => q).SequenceEqual(Enumerable.Range(0, s.Rig.Bones.Count)), string.Join(" ", s.Rig.Order.Select(i => s.Rig.Bones[i].Name)));
            Ok("ik keeps bone numbers", s.Rig.Bones[2].Name == "thigh" && s.Rig.Bones.Last().Name == "foot"); s.Set("ground.x", 30); s.Update(0.02f); Near("ik follows in the same step", Gap(s, "shin", "foot"), 0, 0.01f);
            Ok("without ik the order is the file's", Load(Bones).Order.SequenceEqual(new[] { 0, 1 }));
            // a hand that holds the other hand: the second limb's target hangs from the first limb
            s = Make(Leg("},'arm':{'bones':['up','low'],'target':'grip'", ",'up':{'parent':'hips','at':[200,60]},'low':{'parent':'up','at':[150,150]},'grip':{'parent':'shin','at':[190,220]}")); s.Set("foot.x", 40); s.Set("foot.y", -30); s.Update(0.02f); Near("ik limb on a limb", Gap(s, "low", "grip") + Gap(s, "shin", "foot"), 0, 0.02f);

            // MoveTo
            s = Make(Leg()); s.Set("root.rot", 35); s.Set("root.sx", 0.3f); s.Set("root.x", 12); s.MoveTo("foot", 260, 240); s.Update(1 / 60f); p = At(s, "foot", 200, 300); Near("MoveTo under a turned parent x", p[0], 260, 0.01f); Near("MoveTo under a turned parent y", p[1], 240, 0.01f);
            s.MoveTo("foot", 150, 250); s.MoveTo("foot", 160, 270); s.Update(1 / 60f); p = At(s, "foot", 200, 300); Near("MoveTo twice x", p[0], 160, 0.01f); Near("MoveTo twice y", p[1], 270, 0.01f);
            s.MoveTo("root", 100, 380); s.Update(1 / 60f); Near("MoveTo without a parent", At(s, "root", 200, 390)[0], 100, 0.01f);
            s = Make(Leg("", "", ",'controls':{'push':{'drive':{'foot.y':-20}}},'clips':{'c':{'length':2,'tracks':{'foot.x':{'wave':[[30,1,0]]},'hips.x':{'wave':[[9,2,0.2]]},'root.rot':{'wave':[[6,1,0.4]]},'push':{'base':0.5,'wave':[[0.5,1,0]]}}},'d':{'length':1,'tracks':{'foot.x':40}}}")); s.Play("c"); s.Settle(); worst = 0;
            for (int i = 0; i < 150; i++) { if (i == 60) s.Play("d", 0.5f); s.Update(1 / 50f); s.MoveTo("foot", 180, 280); s.Update(0); p = At(s, "foot", 200, 300); worst = Math.Max(worst, Math.Max(Math.Abs(p[0] - 180) + Math.Abs(p[1] - 280), Gap(s, "shin", "foot"))); } Near("MoveTo while a clip moves the bone", worst, 0, 0.01f);
            string Throws(Action a) { try { a(); return ""; } catch (ArgumentException e) { return e.Message; } }
            Ok("MoveTo names the bone", Throws(() => s.MoveTo("foto", 0, 0)).Contains("did you mean \"foot\"")); s = Make(J(LegBones() + sleeve.Replace("HANG", "1"))); Ok("MoveTo refuses chains", Throws(() => s.MoveTo("c_1", 0, 0)).Contains("chain"));

            // the same limb at any frame rate, and no memory used per frame
            s = Make(Leg(",'soft':5", "", ",'clips':{'c':{'length':2,'tracks':{'foot.x':{'wave':[[30,1,0]]},'hips.y':{'wave':[[12,2,0.2]]}}}}")); s.Play("c"); s.Settle(); for (int i = 0; i < 10; i++) { s.Update(0.01f); s.MoveTo("toe", 200, 300); }
            long mem = GC.GetAllocatedBytesForCurrentThread(); for (int i = 0; i < 100; i++) { s.Update(0.01f); s.MoveTo("toe", 200, 300); } Near("ik allocates nothing", GC.GetAllocatedBytesForCurrentThread() - mem, 0, 0);

            // messages
            void Bad(string what, string ik, string path, string says, string more = "") => Error("ik " + what, J(LegBones(more) + sleeve.Replace("HANG", "1") + ",'ik':{" + ik + "}"), path, says);
            void Warns(string what, string body, string path, string says) { var r = Load(J(body)); Ok("ik " + what, r.Ok && r.Issues.Any(i => i.Level == "warning" && i.Path == path && (i.Message + i.Hint).Contains(says)), "got: " + string.Join(" | ", r.Issues)); }
            Bad("misspelled bone", "'l':{'bones':['thihg','shin'],'target':'foot'}", "ik.l.bones[0]", "did you mean \"thigh\""); Bad("misspelled target", "'l':{'bones':['thigh','shin'],'target':'foto'}", "ik.l.target", "did you mean \"foot\"");
            Bad("misspelled key", "'l':{'bones':['thigh','shin'],'target':'foot','sotf':3}", "ik.l", "unknown key \"sotf\""); Bad("no target", "'l':{'bones':['thigh','shin']}", "ik.l.target", "required"); Bad("no bones", "'l':{'target':'foot'}", "ik.l.bones", "required"); Bad("empty bones", "'l':{'bones':[],'target':'foot'}", "ik.l.bones", "required");
            Bad("three bones", "'l':{'bones':['thigh','shin','toe'],'target':'foot'}", "ik.l.bones", "one or two bones, got 3"); Bad("not a child", "'l':{'bones':['hips','shin'],'target':'foot'}", "ik.l.bones[1]", "its parent is \"thigh\""); Bad("wrong way round", "'l':{'bones':['shin','thigh'],'target':'foot'}", "ik.l.bones[1]", "[\"thigh\", \"shin\"]");
            Bad("chain bone", "'l':{'bones':['c_1'],'target':'foot'}", "ik.l.bones[0]", "is a chain"); Bad("chain", "'l':{'bones':['thigh','shin'],'target':'c'}", "ik.l.target", "is a chain"); Bad("volume", "'l':{'bones':['ball'],'target':'foot'}", "ik.l.bones[0]", "has a volume", ",'ball':{'at':[50,50],'volume':{'center':[50,50],'radius':[9,9,9]}}");
            Bad("target in the limb", "'l':{'bones':['thigh','shin'],'target':'shin'}", "ik.l.target", "part of the limb"); Bad("target on the limb", "'l':{'bones':['thigh','shin'],'target':'toe'}", "ik.l.target", "hangs from \"shin\""); Bad("bone in two limbs", "'l':{'bones':['thigh','shin'],'target':'foot'},'m':{'bones':['shin'],'target':'foot'}", "ik.m.bones[0]", "already belongs to the limb \"l\"");
            Bad("circle", "'l':{'bones':['thigh','shin'],'target':'hand'},'m':{'bones':['arm'],'target':'toe'}", "ik.l.target", "\"m\" reaches for \"toe\", which moves with \"l\"", ",'arm':{'at':[300,100]},'hand':{'parent':'arm','at':[300,200]}");
            Bad("bend value", "'l':{'bones':['thigh','shin'],'target':'foot','bend':2}", "ik.l.bend", "1 or -1"); Bad("mix value", "'l':{'bones':['thigh','shin'],'target':'foot','mix':2}", "ik.l.mix", "out of range"); Bad("bend against the picture", "'l':{'bones':['thigh','shin'],'target':'foot','bend':-1}", "ik.l.bend", "30px to the right"); Bad("shared name", "'hips':{'bones':['thigh','shin'],'target':'foot'}", "ik.hips", "already used");
            Bad("nothing to aim along", "'l':{'bones':['thigh'],'target':'hips'}", "ik.l.target", "no direction");
            string Straight(string x, string ik) => "'bones':{'a':{'at':[200,100]},'b':{'parent':'a','at':[" + x + ",200]},'t':{'at':[200,300]}},'ik':{'l':{'bones':['a','b'],'target':'t'" + ik + "}}";
            Warns("straight limb", Straight("200", ""), "ik.l", "a guess: 1, the joint points right"); Warns("almost straight limb", Straight("199", ""), "ik.l", "a guess: -1, the joint points left"); Ok("ik bend set, no warning", Load(J(Straight("200", ",'bend':-1"))).Issues.Count == 0);
            var moved = Load(J(Straight("199", ""))).Issues[0].Hint; Ok("ik the hint's joint bends the other way", moved.Contains("[206, 200]") && Load(J(Straight("206", ",'bend':1"))).Issues.Count == 0, moved);
            Warns("soft without room", Straight("190", ",'soft':12"), "ik.l.soft", "cut to 1px"); Warns("limb without length", "'bones':{'a':{'at':[200,100]},'b':{'parent':'a','at':[200,100]},'t':{'at':[200,300]}},'ik':{'l':{'bones':['a','b'],'target':'t'}}", "ik.l", "cannot bend"); Warns("bend on one bone", "'bones':{'a':{'at':[200,100]},'t':{'at':[200,300]}},'ik':{'l':{'bones':['a'],'target':'t','bend':1}}", "ik.l", "do nothing");
        }
    }
}
