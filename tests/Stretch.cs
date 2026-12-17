// Limbs that lengthen.
using System;
using System.Linq;
using Skel2D.Cli;

namespace Skel2D.Tests
{
    static partial class Tests
    {
        static void StretchTests()
        {
            string J(string s) => s.Replace('\'', '"');
            // a leg with its knee to the right, 208.8 long and 200 from end to end in the picture. What hangs from it: a toe on the ankle, a finger on the toe, a band and a patch on the thigh, a ribbon
            string Leg(string ik, bool left = false) => J("'bones':{'root':{'at':[200,390]},'hips':{'parent':'root','at':[200,100]},'thigh':{'parent':'hips','at':[200,100]},'shin':{'parent':'thigh','at':[" + (left ? 170 : 230) + ",200]},"
                + "'toe':{'parent':'shin','at':[200,300]},'nail':{'parent':'toe','at':[230,310]},'patch':{'parent':'thigh','at':[220,140]},'foot':{'parent':'root','at':[200,300]}},"
                + "'helpers':{'band':{'parent':'shin','at':[210,250],'rotate':{'thigh':0.5}}},'chains':{'c':{'parent':'shin','path':[[200,300],[200,360]],'bones':2,'spring':{'hang':0}}},'ik':{'leg':{'bones':['thigh','shin'],'target':'foot'" + ik + "}}");
            string[] limb = { "thigh", "shin" };

            // a point on a lengthened bone goes with it, but does not skew: it keeps the angle that a hand there has
            foreach (int a in new[] { 0, 37, 90, -120 })
            {
                var s = Make(Leg(",'stretch':0.5") + J(",'points':{'p':{'bone':'shin','at':[215,250],'angle':" + a + "}}")); s.MoveTo("foot", 330, 370); s.Update(0.1f); Ok("the leg is longer", s.Lengthened(s.Rig.Iks[0]) > 0.2f);
                var m = s.World[s.Rig.Bones.Find(b => b.Name == "toe").Index]; s.Point("p", out float x, out float y, out float angle); var on = At(s, "shin", 215, 250);
                Near($"angle {a} on a longer leg", MathF.IEEERemainder(angle - a - MathF.Atan2(m.B, m.A) * 180 / MathF.PI, 360), 0, 0.01f); Near("the place goes along", Math.Abs(x - on[0]) + Math.Abs(y - on[1]), 0, 0.001f);
            }
            Mat M(Skel s, string bone) => s.World[s.Rig.Bones.Find(b => b.Name == bone).Index];
            float Apart(float[] p, float[] q) => MathF.Sqrt((p[0] - q[0]) * (p[0] - q[0]) + (p[1] - q[1]) * (p[1] - q[1]));
            float Gap(Skel s, string last, string target) { var t = s.Rig.Bones.Find(b => b.Name == target); return Apart(At(s, last, t.X, t.Y), At(s, target, t.X, t.Y)); }
            float Shape(Mat a, Mat b) => Math.Abs(a.A - b.A) + Math.Abs(a.B - b.B) + Math.Abs(a.C - b.C) + Math.Abs(a.D - b.D);
            uint seed = 9; float Rnd(float lo, float hi) { seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5; return lo + (hi - lo) * (seed & 0xFFFFFF) / 16777216f; }
            float full = 2 * MathF.Sqrt(30 * 30 + 100 * 100);

            // beyond its length the limb reaches all the same, next to a limb without stretch that gets the same commands
            foreach (string soft in new[] { "", ",'soft':8" })
                foreach (bool left in new[] { false, true })
                    foreach (var (name, set) in new[] { ("plain", 0), ("turned hips", 1), ("stretched hips", 2), ("bones with even scale", 3), ("bones with uneven scale", 4), ("mirrored hips", 5), ("mirrored thigh", 6) })
                    {
                        Skel s = Make(Leg(soft + ",'stretch':0.5", left)), z = Make(Leg(soft, left)); var k = s.Rig.Iks[0]; s.Physics = z.Physics = SkelPhysics.Off; float gap = 0, kids = 0, hang = 0, knee = 0, wide = 0, near = 0, left0 = 0; int beyond = 0, inside = 0, used = 0;
                        for (int i = 0; i < 300; i++)
                        {
                            s.ClearSet(); z.ClearSet(); void Set(string n, float v) { s.Set(n, v); z.Set(n, v); }
                            if (set > 0) { Set("hips.rot", Rnd(-170, 170)); Set("hips.x", Rnd(-40, 40)); Set("root.rot", Rnd(-20, 20)); Set("thigh.rot", Rnd(-30, 30)); Set("shin.rot", Rnd(-30, 30)); }
                            if (set == 2) { Set("hips.sx", Rnd(-0.3f, 0.5f)); Set("hips.sy", Rnd(-0.3f, 0.5f)); }
                            if (set == 3) { float e = Rnd(-0.3f, 0.4f); Set("thigh.sx", e); Set("thigh.sy", e); Set("shin.sx", Rnd(-0.3f, 0.3f)); Set("shin.sy", Rnd(-0.3f, 0.3f)); Set("shin.x", Rnd(-10, 10)); Set("shin.y", Rnd(-10, 10)); }
                            if (set == 4) { Set("thigh.sx", Rnd(-0.3f, 0.4f)); Set("thigh.sy", Rnd(-0.3f, 0.4f)); }
                            if (set == 5) Set("hips.sx", -2); if (set == 6) Set("thigh.sx", -2);
                            s.Update(Skel.Step); z.Update(Skel.Step); var h = At(s, "thigh", 200, 100); float a = Rnd(0, 6.283f), r = Rnd(60, 290);
                            s.MoveTo("foot", h[0] + r * MathF.Cos(a), h[1] + r * MathF.Sin(a)); z.MoveTo("foot", h[0] + r * MathF.Cos(a), h[1] + r * MathF.Sin(a)); s.Update(Skel.Step); z.Update(Skel.Step);
                            foreach (var b in s.Rig.Bones)
                            {
                                if (limb.Contains(b.Name)) continue; // turn and size of everything else are those without stretch
                                kids = Math.Max(kids, Shape(s.World[b.Index], z.World[b.Index]));
                            }
                            hang = Math.Max(hang, Apart(At(s, "toe", 200, 300), At(s, "shin", 200, 300)) + Apart(At(s, "c_1", 200, 300), At(s, "shin", 200, 300)) + Apart(At(s, "patch", 220, 140), At(s, "thigh", 220, 140)) + Apart(At(s, "band", 210, 250), At(s, "shin", 210, 250)));
                            float jx = (left ? 170 : 230) + s.Channels[s.Rig.Targets["shin.x"]], jy = 200 + s.Channels[s.Rig.Targets["shin.y"]]; knee = Math.Max(knee, Apart(At(s, "shin", left ? 170 : 230, 200), At(s, "thigh", jx, jy)));
                            foreach (var (bone, ux, uy) in new[] { ("thigh", jx - 200, jy - 100), ("shin", 200f - (left ? 170 : 230), 100f) }) // across a bone nothing changes, along it the share does
                            {
                                Mat m = M(s, bone), n = M(z, bone); float d = MathF.Sqrt(ux * ux + uy * uy), x = ux / d, y = uy / d, e = 1 + s.Lengthened(k);
                                wide = Math.Max(wide, Math.Abs(m.C * x - m.A * y - n.C * x + n.A * y) + Math.Abs(m.D * x - m.B * y - n.D * x + n.B * y) + Math.Abs(m.A * x + m.C * y - e * (n.A * x + n.C * y)) + Math.Abs(m.B * x + m.D * y - e * (n.B * x + n.D * y)));
                            }
                            float over = s.OutOfReach(k), g = Gap(s, "shin", "foot"); if (s.Lengthened(k) > 0) used++;
                            if (soft == "" ? z.OutOfReach(k) == 0 && Gap(z, "shin", "foot") < 0.02f : Gap(z, "shin", "foot") < 1e-4f) { inside++; if (soft == "") for (int b = 0; b < s.World.Length; b++) near = Math.Max(near, Shape(s.World[b], z.World[b]) + Math.Abs(s.World[b].Tx - z.World[b].Tx) + Math.Abs(s.World[b].Ty - z.World[b].Ty)); }
                            if (over == 0 && s.Lengthened(k) < 0.4f && z.OutOfReach(k) > 0) { beyond++; gap = Math.Max(gap, g); }
                            if (over > 0 && soft == "") left0 = Math.Max(left0, Math.Abs(g - over)); if (over > 0 && s.Lengthened(k) > 0.50001f) left0 = 99;
                        }
                        string what = $"{name}{(left ? ", knee left" : "")}{(soft == "" ? "" : ", soft")}"; Ok($"stretch, {what}: enough cases", beyond > 30 && inside > 30 && used >= beyond, $"{beyond} beyond, {inside} inside");
                        Near($"stretch reaches, {what}", gap, 0, 0.02f); Near($"stretch leaves turn and size of the rest alone, {what}", kids, 0, 1e-5f); Near($"stretch takes along what hangs from the limb, {what}", hang, 0, 0.01f); Near($"stretch keeps the knee closed, {what}", knee, 0, 0.01f);
                        Near($"stretch is along the bones only, {what}", wide, 0, 1e-5f); Ok($"stretch changes nothing within reach, {what}", near == 0, $"{near}"); if (soft == "" && set != 2 && set < 5) Near($"out of reach is what is left, {what}", left0, 0, 0.02f);
                    }

            // how long it gets, and where it ends
            var t = Make(Leg(",'stretch':0.3")); var leg = t.Rig.Iks[0]; t.MoveTo("foot", 200, 100 + 1.2f * full); t.Update(0.02f); Near("lengthened by a fifth", t.Lengthened(leg), 0.2f, 1e-5f); Near("then nothing is left", t.OutOfReach(leg), 0, 1e-3f); Near("the knee is half way", At(t, "shin", 230, 200)[1], 100 + 0.6f * full, 0.01f);
            t.MoveTo("foot", 200, 100 + 2 * full); t.Update(0.02f); Near("lengthened by all of it", t.Lengthened(leg), 0.3f, 1e-6f); Near("out of reach after that", t.OutOfReach(leg), 0.7f * full, 0.01f); Near("the end stops there", At(t, "shin", 200, 300)[1], 100 + 1.3f * full, 0.01f);
            t.Set("leg.mix", -0.5f); t.Update(0.02f); Near("half mix, half the length", t.Lengthened(leg), 0.15f, 1e-6f); var m0 = M(t, "thigh"); Near("half mix, the bone itself", m0.A * m0.D - m0.B * m0.C, 1.15f, 1e-5f); t.Set("leg.mix", -1); t.Update(0.02f); Ok("mix 0, the picture", t.Lengthened(leg) == 0 && t.OutOfReach(leg) == 0 && Shape(M(t, "shin"), new Mat { A = 1, D = 1 }) < 1e-6f);
            Near("no stretch by default", Make(Leg("")).Rig.Iks[0].Stretch, 0, 0); t = Make(Leg(",'stretch':2,'soft':8")); t.Update(0.02f); Ok("stretch leaves the picture alone", t.Lengthened(t.Rig.Iks[0]) < 1e-6f && Gap(t, "shin", "foot") < 1e-3f, $"{t.Lengthened(t.Rig.Iks[0])}");

            // soft and stretch: as the target leaves at a steady pace, the end, the joint's angle and the length go on without a jump or a kink, and the end never waits
            foreach (float most in new[] { 0.01f, 0.1f, 0.3f, 2 })
                foreach (float room in new[] { 2f, 8 })
                {
                    string ik = ",'soft':" + room; Skel s = Make(Leg(ik + ",'stretch':" + most)), z = Make(Leg(ik)); var k = s.Rig.Iks[0]; const float G = 0.125f; float stop = (1 + most) * full, soft = (1 + most) * k.Soft, off = 0, turn = 0; double[] p1 = null, p2 = null; double[] step = new double[3], kink = new double[3]; bool back = false;
                    float Bend(Skel q) { Mat a = M(q, "thigh"), b = M(q, "toe"); var h = At(q, "thigh", 200, 100); var n = At(q, "shin", 230, 200); var e = At(q, "shin", 200, 300); return MathF.Atan2((n[0] - h[0]) * (e[1] - n[1]) - (n[1] - h[1]) * (e[0] - n[0]), (n[0] - h[0]) * (e[0] - n[0]) + (n[1] - h[1]) * (e[1] - n[1])); }
                    for (float y = 190; y < stop + 5 * soft + 10; y += G)
                    {
                        foreach (var q in new[] { s, z }) { q.Set("foot.y", y - 200); q.Update(Skel.Step); }
                        float end = At(s, "shin", 200, 300)[1] - 100, want = y <= stop - soft ? y : stop - soft * MathF.Exp(-(y - stop + soft) / soft); off = Math.Max(off, Math.Abs(end - want)); turn = Math.Max(turn, Math.Abs(Bend(s) - Bend(z)));
                        var p = new double[] { end, Bend(s), s.Lengthened(k) };
                        if (p1 != null) { for (int i = 0; i < 3; i++) step[i] = Math.Max(step[i], Math.Abs(p[i] - p1[i]) / G); back |= p[0] < p1[0] - 1e-4; }
                        if (p2 != null) for (int i = 0; i < 3; i++) kink[i] = Math.Max(kink[i], Math.Abs(p[i] - 2 * p1[i] + p2[i]) / G); // change of slope from one step to the next
                        p2 = p1; p1 = p;
                    }
                    string what = $"stretch {most} with soft {room}"; Near(what + ": on the target until just before the end", off, 0, 0.005f); Near(what + ": the joint opens as without stretch", turn, 0, 1e-3f);
                    // slopes in px, radians and shares per px of the target; a smooth way changes them by about G / soft of themselves
                    Ok(what + ": no jump", step[0] < 1.005 && step[1] < 0.2 && step[2] < 0.02 && !back, $"{step[0]} {step[1]} {step[2]}"); Ok(what + ": no kink", kink[0] < 1.2 * G / soft + 0.001 && kink[1] < 0.15 * step[1] + 0.001 && kink[2] < 2 * G / room / full + 0.0005, $"{kink[0]} {kink[1]} {kink[2]}");
                }

            // one bone: longer when the target is further than in the picture, never shorter
            string Aim(string more) => J("'bones':{'p':{'at':[200,200]},'gun':{'parent':'p','at':[200,200],'tip':[260,200]},'mark':{'parent':'gun','at':[300,210]},'t':{'at':[300,210]}},'ik':{'aim':{'bones':['gun'],'target':'t'" + more + "}}");
            float reach = MathF.Sqrt(100 * 100 + 10 * 10);
            foreach (var set in new[] { "", "p.rot=40", "p.rot=70,p.sx=0.4", "p.sx=-2", "gun.sx=0.3,gun.sy=-0.2", "gun.sx=-2,p.rot=20" })
            {
                Skel s = Make(Aim(",'stretch':2")), z = Make(Aim("")); foreach (var v in set.Split(',')) if (v != "") foreach (var q in new[] { s, z }) q.Set(v.Split('=')[0], float.Parse(v.Split('=')[1])); s.Update(0.02f); z.Update(0.02f); float gap = 0, less = 0, kid = 0; int longer = 0;
                for (int i = 0; i < 60; i++)
                {
                    float a = Rnd(0, 6.283f), r = Rnd(30, 200); foreach (var q in new[] { s, z }) { q.MoveTo("t", 200 + r * MathF.Cos(a), 200 + r * MathF.Sin(a)); q.Update(0.02f); }
                    kid = Math.Max(kid, Shape(M(s, "mark"), M(z, "mark")) + Apart(At(s, "mark", 300, 210), At(s, "gun", 300, 210))); if (s.Lengthened(s.Rig.Iks[0]) > 0) { longer++; gap = Math.Max(gap, Gap(s, "gun", "t")); } else less = Math.Max(less, Shape(M(s, "gun"), M(z, "gun")));
                }
                Near($"one bone reaches, {set}", gap, 0, 0.02f); Ok($"one bone never shortens, {set}", less == 0 && longer > 10 && longer < 60, $"{less} {longer}"); Near($"one bone takes along what hangs from it, {set}", kid, 0, 1e-3f);
            }
            t = Make(Aim(",'stretch':0.5")); t.MoveTo("t", 200 + 2 * reach, 200); t.Update(0.02f); Near("one bone, out of reach", t.OutOfReach(t.Rig.Iks[0]), reach / 2, 0.01f); Near("one bone ends there", At(t, "gun", 300, 210)[0], 200 + 1.5f * reach, 0.01f);

            // a limb on a limb, and what measures and follows it
            string More(string helpers) => Leg(",'stretch':1").Replace("\"helpers\":{", "\"helpers\":{" + J(helpers) + ",");
            t = Make(More("'d':{'parent':'thigh','at':[150,150],'react':[{'from':['thigh','toe'],'to':'sx','keys':[[0,0],[400,4]]}]},'x':{'parent':'hips','at':[150,150],'react':[{'from':'shin.y','to':'y','keys':[[-100,-100],[0,0],[100,100]]}]},'a':{'parent':'thigh','at':[190,200],'aim':{'target':'toe','stretch':1,'bulge':0}}"));
            t.MoveTo("foot", 200, 100 + 1.5f * full); t.Update(0.02f); var md = M(t, "d"); Ok("a distance along a longer bone is the real one", Math.Abs(MathF.Sqrt(md.A * md.A + md.B * md.B) - 1 - 4 * new Reaction { In = new[] { 0f, 400 }, Out = new[] { 0f, 1 }, Slope = new float[2] }.Eval(1.5f * full - 200)) < 1e-3f, $"{MathF.Sqrt(md.A * md.A + md.B * md.B)}");
            Near("a longer thigh does not read as a moved shin", Apart(At(t, "x", 150, 150), At(t, "hips", 150, 150)), 0, 1e-3f); Near("aim on a longer bone reaches", Apart(At(t, "a", 200, 300), At(t, "toe", 200, 300)), 0, 0.01f);
            t.MoveTo("toe", 250, 333); t.Update(0.02f); Near("MoveTo on a longer bone", Apart(At(t, "toe", 200, 300), new[] { 250f, 333 }), 0, 0.01f);
            t = Make(J("'bones':{'a':{'at':[100,100]},'b':{'parent':'a','at':[120,180]},'c':{'parent':'b','at':[100,250]},'d':{'parent':'c','at':[120,300]},'t':{'at':[100,250]},'v':{'at':[100,350]}},'ik':{'hand':{'bones':['c','d'],'target':'v','stretch':0.6},'arm':{'bones':['a','b'],'target':'t','stretch':0.6}}"));
            t.MoveTo("t", 260, 200); t.MoveTo("v", 330, 110); t.Update(0.02f); Ok("a limb on a longer limb", Gap(t, "b", "t") + Gap(t, "d", "v") < 0.02f && t.Lengthened(t.Rig.Iks[0]) > 0.01f && t.Lengthened(t.Rig.Iks[1]) > 0.01f, $"{Gap(t, "b", "t")} {Gap(t, "d", "v")} {t.Lengthened(t.Rig.Iks[0])} {t.Lengthened(t.Rig.Iks[1])}");

            // how far the line through a joint's pivot is from the Bezier curve that leaves one bone and meets the other, however long these are
            float Off(Skel s, string first, string helper, string last, float x, float y, float fade)
            {
                float off = 0; var h = s.Rig.Bones.Find(b => b.Name == helper).Helper; float[] On(string bone, float way) => At(s, bone, x + way * h.Dx, y + way * h.Dy);
                var from = On(first, -fade / 2); var to = On(last, fade / 2); var pivot = On(last, 0);
                for (float v = 0; v <= 1; v += 0.125f) for (int c = 0; c < 2; c++)
                    { float at = fade * (v - 0.5f), p = (1 - v) * (1 - v), q = 2 * v * (1 - v), w = v * v; off = Math.Max(off, Math.Abs(p * On(first, at)[c] + q * On(helper, at)[c] + w * On(last, at)[c] - p * from[c] - q * pivot[c] - w * to[c])); }
                return off;
            }
            // a picture across the joint and one across the wrist. The elbow's pivot is on the side it folds to
            string Arm(string helper, string stretch, string hand = "") => J("'bones':{'upper':{'at':[40,150],'tip':[150,150]},'lower':{'parent':'upper','at':[150,130],'tip':[240,150]},'hand':{'parent':'lower','at':[240,150],'tip':[270,150]},'goal':{'at':[240,150]}}," + helper + "'ik':{'arm':{'bones':['upper','lower'],'target':'goal'" + stretch + "}},"
                + "'layers':[{'name':'L','at':[100,100],'mesh':6,'bind':{'base':'upper','limb':[" + (helper == "" ? "" : "'e',") + "'lower'],'fade':60}},{'name':'W','at':[190,100],'mesh':6,'bind':{'base':'lower','limb':['hand'],'fade':40}}]");
            foreach (var (name, helper) in new[] { ("bend", "'helpers':{'e':{'parent':'upper','at':[150,130],'bend':'lower'}},"), ("rotate", "'helpers':{'e':{'parent':'upper','at':[150,130],'rotate':{'lower':0.5}}},"), ("no helper", "") })
            {
                var s = Make(Arm(helper, ",'stretch':1")); int torn = 0; float curve = 0, shut = 0, moved = 0; float[] was = null;
                for (int i = 0; i <= 400; i++)
                {
                    float r = 190 + i * 0.6f, a = i * 0.01f; // a little bent, up to twice as long and past that
                    s.MoveTo("goal", 40 + r * MathF.Cos(a), 150 + r * MathF.Sin(a)); s.Update(0.02f); torn += Program.Folded(s).Sum(f => f.bad);
                    var now = s.Vertices(s.Rig.Layers[0]).ToArray(); if (was != null) for (int v = 0; v < now.Length; v++) moved = Math.Max(moved, Math.Abs(now[v] - was[v])); was = now;
                    var pivot = At(s, "lower", 150, 130); if (helper == "") continue; if (name == "rotate") { shut = Math.Max(shut, Apart(At(s, "e", 150, 130), pivot)); continue; }
                    curve = Math.Max(curve, Off(s, "upper", "e", "lower", 150, 130, 60));
                }
                Ok($"a longer limb does not tear, {name}", torn == 0, $"{torn} triangles"); Near($"the helper stays on the joint, {name}", shut, 0, 0.01f); Near($"the fold is still a Bezier curve, {name}", curve, 0, 0.01f); Ok($"a longer limb moves without a jump, {name}", moved < 8 && s.Lengthened(s.Rig.Iks[0]) == 1, $"{moved}");
            }
            t = Make(Arm("'helpers':{'e':{'parent':'upper','at':[150,130],'bend':'lower'}},", ",'stretch':1").Replace("\"goal\":{", "\"pin\":{\"parent\":\"e\",\"at\":[150,130]},\"goal\":{")); var u = Make(Arm("'helpers':{'e':{'parent':'upper','at':[150,130],'bend':'lower'}},", "").Replace("\"goal\":{", "\"pin\":{\"parent\":\"e\",\"at\":[150,130]},\"goal\":{"));
            foreach (var q in new[] { t, u }) { q.MoveTo("goal", 400, 200); q.Update(0.02f); } Near("what hangs from a bend keeps its size", Shape(M(t, "pin"), M(u, "pin")), 0, 1e-5f); Ok("the bend itself lengthens", Shape(M(t, "e"), M(u, "e")) > 0.3f);

            // bent and longer at once: a limb that is only half mixed, and a wrist, where just one of the two bones lengthens
            t = Make(Arm("'helpers':{'e':{'parent':'upper','at':[150,130],'bend':'lower'},'w':{'parent':'lower','at':[240,150],'bend':'hand'}},", ",'stretch':1").Replace("\"limb\":[\"hand\"]", "\"limb\":[\"w\",\"hand\"]"));
            foreach (float mix in new[] { -0.6f, -0.3f, 0 }) foreach (float turn in new[] { -80f, 50 })
                { t.Set("arm.mix", mix); t.Set("lower.rot", -70); t.Set("hand.rot", turn); t.Set("upper.sy", 0.2f); t.MoveTo("goal", 340, 190); t.Update(0.02f); Near($"elbow curve, mix {mix}", Off(t, "upper", "e", "lower", 150, 130, 60), 0, 0.01f); Near($"wrist curve, mix {mix}, turn {turn}", Off(t, "lower", "w", "hand", 240, 150, 40), 0, 0.01f); Ok("the elbow does bend", mix == 0 || t.Lengthened(t.Rig.Iks[0]) > 0.1f); }

            // degenerate limbs and poses stay finite, a limb without a joint reaches too, and no memory is used per frame
            foreach (var set in new[] { "foot.y=-200", "thigh.sx=-1,thigh.sy=-1", "thigh.sx=-1", "shin.sx=-1,shin.sy=-1", "hips.sx=-1", "hips.sx=-1,hips.sy=-1", "shin.x=-30,shin.y=-100", "shin.x=-30,shin.y=-100,foot.x=900", "thigh.sx=-2,foot.x=900", "thigh.sx=2,thigh.sy=-0.9,foot.x=900", "foot.x=1e7", "leg.mix=-5", "leg.mix=5,foot.y=700" })
                foreach (string ik in new[] { ",'stretch':2", ",'stretch':0.2,'soft':12" })
                {
                    var s = Make(Leg(ik)); foreach (var v in set.Split(',')) s.Set(v.Split('=')[0], float.Parse(v.Split('=')[1])); s.Update(0.02f); s.Update(0.02f);
                    Ok($"stretch finite with {set}{ik}", s.World.All(m => float.IsFinite(m.A + m.B + m.C + m.D + m.Tx + m.Ty)) && float.IsFinite(s.OutOfReach(s.Rig.Iks[0])) && s.Lengthened(s.Rig.Iks[0]) >= 0 && s.Lengthened(s.Rig.Iks[0]) <= s.Rig.Iks[0].Stretch);
                }
            foreach (string at in new[] { "[200,100]", "[200,200]" }) { var s = Make(J("'bones':{'a':{'at':[200,100]},'b':{'parent':'a','at':" + at + "},'t':{'at':[200,200]}},'ik':{'l':{'bones':['a','b'],'target':'t','stretch':1}}")); s.MoveTo("t", 350, 100); s.Update(0.02f); Near("a limb without a joint lengthens, " + at, Gap(s, "b", "t"), 0, 0.01f); }
            t = Make(Arm("'helpers':{'e':{'parent':'upper','at':[150,130],'bend':'lower'}},", ",'stretch':1")); t.MoveTo("goal", 350, 150); t.Update(0.01f); long mem = GC.GetAllocatedBytesForCurrentThread(); for (int i = 0; i < 100; i++) { t.Update(0.01f); t.Lengthened(t.Rig.Iks[0]); } Near("stretch allocates nothing", GC.GetAllocatedBytesForCurrentThread() - mem, 0, 0);

            // messages
            Error("stretch too large", Leg(",'stretch':3"), "ik.leg.stretch", "use 0..2"); Error("stretch below 0", Leg(",'stretch':-0.1"), "ik.leg.stretch", "out of range"); Error("stretch is a number", Leg(",'stretch':'yes'"), "ik.leg.stretch", "expected a number"); Error("stretch misspelled", Leg(",'strech':0.3"), "ik.leg", "unknown key \"strech\"");
        }
    }
}
