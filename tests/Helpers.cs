using System;
using System.Linq;
using Skel2D.Cli;

namespace Skel2D.Tests
{
    static partial class Tests
    {
        static void HelperTests()
        {
            string J(string s) => s.Replace('\'', '"');
            const float Deg = 180 / MathF.PI;
            // an arm along x: upper from (100,200) to the elbow at (200,200), lower on to the hand at (300,200)
            string Arm(string helper, string more = "") => J("'bones':{'root':{'at':[100,390]},'upper':{'parent':'root','at':[100,200]},'lower':{'parent':'upper','at':[200,200]},'hand':{'parent':'lower','at':[300,200]}},'helpers':{" + helper + "}" + more);
            float Angle(Skel s, string bone, float x, float y) { var p = At(s, bone, x, y); var q = At(s, bone, x + 100, y); return MathF.Atan2(q[1] - p[1], q[0] - p[0]) * Deg; }
            float Off(Skel s) { float w = 0; foreach (var b in s.Rig.Bones) { var m = s.World[b.Index]; foreach (var (x, y) in new[] { (0f, 0f), (400f, 0f), (0f, 400f), (400f, 400f) }) w = Math.Max(w, Math.Abs(m.X(x, y) - x) + Math.Abs(m.Y(x, y) - y)); } return w; }
            void Is(string what, float[] p, float x, float y, float tol = 0.02f) => Ok(what, Math.Abs(p[0] - x) <= tol && Math.Abs(p[1] - y) <= tol, $"got {p[0]}, {p[1]}, want {x}, {y}");

            // at 0 everything is the picture, whatever the helper does
            string full = "'h':{'parent':'upper','at':[180,170],'place':{'upper':0.3,'hand':0.5},'rotate':{'lower':0.5},'aim':{'target':'hand','mix':0.7,'stretch':0.8,'bulge':1},'react':[{'from':'lower.rot','to':'y','keys':[[-90,-9],[0,0],[90,20]]},{'from':['upper','hand'],'to':'sx','keys':[[-100,0.4],[0,0]]}],'spring':{'sag':10}}";
            var s = Make(Arm(full)); s.Settle(); s.Update(0.02f); Near("helper rest", Off(s), 0, 2e-4f);
            s.Set("root.x", 37); s.Set("root.rot", 0); s.Settle(); var p = At(s, "h", 180, 170); Is("helper goes along with the root", p, 217, 170);

            // rotate: half of the elbow's turn, on top of the parent's
            s = Make(Arm("'e':{'parent':'upper','at':[200,200],'rotate':{'lower':0.5}}")); s.Set("upper.rot", 20); s.Set("lower.rot", 80); s.Update(0.02f);
            Near("half the turn", Angle(s, "e", 200, 200), 60, 0.01f); var el = At(s, "lower", 200, 200); Is("helper stays on the elbow", At(s, "e", 200, 200), el[0], el[1]);
            s.Set("e.rot", 5); s.Update(0.02f); Near("own rot is added", Angle(s, "e", 200, 200), 65, 0.01f); s.Set("e.rot", 0);
            s.Set("e.mix", -1); s.Update(0.02f); Near("mix -1 turns the helper off", Angle(s, "e", 200, 200), 20, 0.01f); s.Set("e.mix", -0.5f); s.Update(0.02f); Near("half mix", Angle(s, "e", 200, 200), 40, 0.01f);

            // place: the middle of two pivots, keeping the offset it has in the picture
            s = Make(Arm("'m':{'parent':'root','at':[200,180],'place':{'upper':0.5,'hand':0.5}}")); s.Set("hand.y", 60); s.Set("upper.x", 10); s.Update(0.02f);
            var u = At(s, "upper", 100, 200); var ha = At(s, "hand", 300, 200); Is("between two bones", At(s, "m", 200, 180), (u[0] + ha[0]) / 2, (u[1] + ha[1]) / 2 - 20);
            s = Make(Arm("'m':{'parent':'root','at':[200,180],'place':{'hand':0.25}}")); s.Set("hand.y", 60); s.Update(0.02f); Is("the rest stays with the parent", At(s, "m", 200, 180), 200, 195);
            s.Set("root.rot", 90); s.Update(0.02f); var rp = At(s, "root", 200, 195); Is("place turns with the parent", At(s, "m", 200, 180), rp[0], rp[1]);

            // aim: keeps pointing at the hand; stretch brings it along, bulge 1 keeps the area
            s = Make(Arm("'b':{'parent':'root','at':[100,200],'aim':{'target':'hand','stretch':1,'bulge':1}}")); s.Set("lower.rot", -90); s.Update(0.02f);
            ha = At(s, "hand", 300, 200); Is("aim with stretch reaches", At(s, "b", 300, 200), ha[0], ha[1]); var mb = s.World[s.Rig.Bones.Find(b => b.Name == "b").Index]; Near("bulge keeps the area", mb.A * mb.D - mb.B * mb.C, 1, 1e-3f);
            s = Make(Arm("'b':{'parent':'root','at':[100,200],'aim':'hand'}")); s.Set("lower.rot", -90); s.Update(0.02f); Near("aim turns", Angle(s, "b", 100, 200), -45, 0.01f); Near("no stretch by default", s.World[4].A * s.World[4].A + s.World[4].B * s.World[4].B, 1, 1e-4f);
            s = Make(Arm("'b':{'parent':'root','at':[100,200],'aim':'hand'}")); float before = 0, jump = 0; for (int i = 0; i <= 250; i++) { s.Set("upper.rot", i); s.Update(1 / 60f); float r = At(s, "b", 100, 100)[0]; if (i > 0) jump = Math.Max(jump, Math.Abs(r - before)); before = r; } Ok("aim passes the half turn smoothly", jump < 2.5f, $"{jump}px");

            // react: measures what the bone does, also when IK turns it, and not what its channel says
            s = Make(Arm("'k':{'parent':'upper','at':[200,200],'react':[{'from':'lower.rot','to':'y','keys':[[0,0],[90,20]]}]}")); s.Set("lower.rot", 45); s.Update(0.02f); Near("react", At(s, "k", 200, 200)[1], 210, 0.01f);
            s.Set("lower.rot", 170); s.Update(0.02f); Near("react is flat past its keys", At(s, "k", 200, 200)[1], 220, 0.01f);
            string reach = "'bones':{'root':{'at':[200,390]},'thigh':{'parent':'root','at':[200,100]},'shin':{'parent':'thigh','at':[230,200]},'foot':{'parent':'root','at':[200,300]}},'ik':{'leg':{'bones':['thigh','shin'],'target':'foot'}},'helpers':{'knee':{'parent':'thigh','at':[230,200],'rotate':{'shin':0.5},'react':[{'from':'shin.rot','to':'sx','keys':[[0,0],[180,1]]}]}}";
            s = Make(J(reach)); s.Set("foot.y", -90); s.Update(0.02f); float th = Angle(s, "thigh", 230, 200), sh = Angle(s, "shin", 230, 200), kn = Angle(s, "knee", 230, 200); Near("a helper sees IK", kn, (th + sh) / 2, 0.02f); Ok("the knee did bend", Math.Abs(sh - th) > 30);
            var mk = s.World[s.Rig.Bones.Find(b => b.Name == "knee").Index]; float bent = (sh - th) / 180; Near("react sees IK", MathF.Sqrt(mk.A * mk.A + mk.B * mk.B), 1 + bent * bent * (3 - 2 * bent), 2e-3f);
            string dist = "'d':{'parent':'root','at':[150,200],'react':[{'from':['upper','hand'],'to':'sy','keys':[[-100,0.5],[0,0]]}]}";
            s = Make(Arm(dist)); s.Set("root.sx", 0.5f); s.Set("root.sy", 0.5f); s.Update(0.02f); Near("distance ignores the figure's size", s.World[4].D, 1.5f, 1e-3f);

            // order: helpers may be listed first, follow each other, be a parent, and be an IK target
            s = Make(Arm("'second':{'parent':'root','at':[250,200],'place':{'first':1}},'first':{'parent':'root','at':[300,180],'place':{'hand':1}}")); s.Set("hand.y", 40); s.Update(0.02f); Is("a helper follows a helper", At(s, "second", 250, 200), 250, 240);
            s = Make(J("'bones':{'root':{'at':[200,390]},'ball':{'parent':'root','at':[300,100]},'gun':{'parent':'root','at':[100,100]},'tag':{'parent':'h','at':[300,90]}},'ik':{'look':{'bones':['gun'],'target':'h'}},'helpers':{'h':{'parent':'root','at':[300,100],'place':{'ball':1}}}"));
            s.Set("ball.y", 200); s.Update(0.02f); Near("IK aims at a helper", Angle(s, "gun", 100, 100), 45, 0.01f); Is("a bone hangs from a helper", At(s, "tag", 300, 90), 300, 290);

            // a parent with volume: turning it moves helper and target alike, not twice
            s = Make(J("'bones':{'head':{'at':[200,300],'volume':{'center':[200,200],'radius':[100,100,80]}},'eye':{'parent':'head','at':[200,200]}},'helpers':{'lid':{'parent':'head','at':[200,200],'place':{'eye':1}}}")); s.Set("head.turn", 10); s.Set("eye.y", 5); s.Update(0.02f);
            Is("place under a volume", At(s, "lid", 200, 200), 200 + 80 * MathF.Sin(10 / Deg), 205);

            // spring: left behind, swings through at its own frequency, and comes to rest in place
            string Soft(string spring = "") => Arm("'s':{'parent':'root','at':[100,200],'spring':{'freq':2,'damping':0.1,'max':1000" + spring + "}}");
            float X(Skel q) => At(q, "s", 100, 200)[0] - At(q, "root", 100, 200)[0]; float Y(Skel q) => At(q, "s", 100, 200)[1] - At(q, "root", 100, 200)[1];
            s = Make(Soft()); s.Settle(); s.Set("root.x", 10); int up = 0, next = 0; float last = 0, least = 0, most = 0;
            for (int i = 1; i <= 240; i++) { s.Update(Skel.Step); float x = X(s); if (last < 0 && x >= 0) { if (up == 0) up = i; else if (next == 0) next = i; } last = x; least = Math.Min(least, x); most = Math.Max(most, x); }
            Near("soft mass is left behind", least, -10, 0.7f); Near("soft ring period", (next - up) * Skel.Step, 1 / (2 * MathF.Sqrt(0.99f)), 0.02f); Near("soft overshoot", most / -least, MathF.Exp(-MathF.PI * 0.1f / MathF.Sqrt(0.99f)), 0.08f);
            for (int i = 0; i < 900; i++) s.Update(Skel.Step); Near("soft mass comes to rest", Math.Abs(X(s)) + Math.Abs(Y(s)), 0, 0.01f);
            s = Make(Soft()); s.Settle(); for (int i = 0; i < 1200; i++) { s.Moved(2, 0); s.Update(Skel.Step); } Near("steady travel leaves it in place", X(s), 0, 0.05f);
            var t = Make(Soft()); s = Make(Soft()); s.Settle(); t.Settle(); float apart = 0; for (int i = 1; i <= 120; i++) { s.Set("root.x", 2 * i); t.Moved(2, 0); s.Update(Skel.Step); t.Update(Skel.Step); apart = Math.Max(apart, Math.Abs(X(s) - X(t))); } Near("moving the figure is moving its root", apart, 0, 0.02f);
            s = Make(Soft(",'max':12").Replace("\"max\":1000,", "")); s.Settle(); s.Moved(400, 0); float wide = 0; for (int i = 0; i < 400; i++) { s.Update(1 / 60f); wide = Math.Max(wide, MathF.Sqrt(X(s) * X(s) + Y(s) * Y(s))); } Ok("never past max", wide <= 12.001f && wide > 11, $"{wide}");
            s = Make(Soft()); s.Settle(); s.Moved(5000, 0); s.Update(1 / 60f); Near("a jump is not felt", X(s), 0, 0.01f);
            s = Make(Soft()); s.Set("s.swing", -1); s.Settle(); s.Set("root.x", 10); s.Update(0.1f); Near("swing -1 feels no motion", X(s), 0, 0.01f);

            // sag: the picture has its weight on already; more weight, none, or lying on the side shifts it
            s = Make(Soft(",'sag':8")); s.Settle(); Near("sag at rest", Y(s), 0, 0.01f); s.Set("gravity", 1); s.Settle(); Near("twice the weight", Y(s), 8, 0.02f); s.Set("gravity", -1); s.Settle(); Near("no weight", Y(s), -8, 0.02f);
            s.Set("gravity", 0); s.Set("root.rot", 90); s.Settle(); Near("lying down, toward the screen's bottom", Y(s), 8, 0.02f); Near("lying down, away from the old bottom", X(s), 8, 0.02f);
            t = Make(Soft(",'sag':8")); t.Settle(); for (int i = 0; i < 90; i++) { t.Turned(1, 100, 390); t.Update(1 / 60f); } for (int i = 0; i < 900; i++) t.Update(1 / 60f); Near("a turned figure sags alike", X(t), 8, 0.05f); Near("a turned figure sags alike, along", Y(t), -8, 0.05f);

            // physics modes, and frame rates
            s = Make(Soft()); s.Settle(); s.Set("root.x", 10); s.Update(0.05f); float held = X(s); s.Physics = SkelPhysics.Hold; s.Update(0.2f); Ok("hold keeps the shape", Math.Abs(X(s) - held) < 1 && held < -3, $"{held} {X(s)}");
            s.Physics = SkelPhysics.Off; s.Update(0); Near("off is stiff", X(s), 0, 1e-4f); s.Update(0.1f); s.Physics = SkelPhysics.Run; s.Update(0.1f); Near("back to run without a jolt", X(s), 0, 0.01f);
            string clip = ",'clips':{'i':{'length':2,'tracks':{'root.y':{'wave':[[9,3,0]]},'upper.rot':{'wave':[[20,1,0]]}}}}";
            string all = Arm(full.Replace("'spring':{'sag':10}", "'spring':{'freq':3,'damping':0.2,'sag':6}"), clip); s = Make(all); t = Make(all); s.Play("i"); t.Play("i"); s.Settle(); t.Settle(); var was = At(s, "h", 180, 170);
            for (int i = 0; i < 100; i++) s.Update(1 / 50f); for (int i = 0; i < 288; i++) t.Update(1 / 144f); p = At(s, "h", 180, 170); var p2 = At(t, "h", 180, 170);
            Near("loop closes with helpers", Math.Abs(p[0] - was[0]) + Math.Abs(p[1] - was[1]), 0, 0.02f); Near("helpers at 50 and 144 fps", Math.Abs(p[0] - p2[0]) + Math.Abs(p[1] - p2[1]), 0, 0.05f);
            foreach (string hard in new[] { "'freq':12,'damping':0.01,'swing':20", "'freq':12,'damping':3,'swing':20", "'freq':0.25,'damping':0,'swing':20" })
            {
                s = Make(Arm("'s':{'parent':'upper','at':[180,170],'spring':{" + hard + ",'sag':50}}")); s.Settle(); bool ok = true; var rnd = new Random(5);
                for (int i = 0; i < 2000; i++) { s.Set("upper.rot", rnd.Next(-180, 180)); s.Moved(rnd.Next(-300, 300), rnd.Next(-300, 300)); s.Turned(rnd.Next(-40, 40), 0, 0); s.Update(1 / 60f); var m = s.World[4]; ok &= !float.IsNaN(m.Tx) && MathF.Abs(m.Tx) < 3000; } Ok("never blows up: " + hard, ok);
            }
            var shaken = Program.Shake(() => { var q = Make(Soft()); q.Settle(); return q; }, Program.Impulses[0]); Ok("shake watches soft helpers", shaken.Count == 1 && shaken[0].Name == "s" && shaken[0].Lag > 5 && shaken[0].Swings > 1, $"{shaken[0].Lag} {shaken[0].Swings}");

            // a picture across a joint: the helper on it carries the middle, and the bend keeps its thickness
            string Bent(string limb, string layer = "") => J("'bones':{'upper':{'at':[100,150]},'lower':{'parent':'upper','at':[150,150],'tip':[200,150]}},'helpers':{'e':{'parent':'upper','at':[150,150],'rotate':{'lower':0.5}}},'layers':[{'name':'L','at':[100,100],'mesh':10,'bind':{'base':'upper','limb':[" + limb + "],'fade':60" + layer + "}}]");
            float[] W(Skel q, float x, float y) { var l = q.Rig.Layers[0]; int at = Enumerable.Range(0, l.Count).OrderBy(i => Math.Abs(l.Rest[2 * i] - x) + Math.Abs(l.Rest[2 * i + 1] - y)).First(); var w = new float[3]; for (int k = 4 * at; k < 4 * at + 4; k++) if (l.Weight[k] > 0) w[l.BoneIx[k]] += l.Weight[k]; return w; }
            s = Make(Bent("'e','lower'")); var mid = W(s, 150, 120); Near("helper carries the middle", mid[2], 0.5f, 0.02f); Near("both bones alike on either side", W(s, 145, 120)[0], W(s, 155, 120)[1], 1e-3f); Near("near end is the base", W(s, 100, 150)[0], 1, 1e-4f); Near("far end is the last bone", W(s, 200, 150)[1], 1, 1e-4f);
            float Thin(Skel q) { q.Set("lower.rot", 120); q.Update(0.02f); var l = q.Rig.Layers[0]; var v = q.Vertices(l); float area = 0; for (int i = 0; i < l.Tris.Length; i += 3) { int a = 2 * l.Tris[i], b = 2 * l.Tris[i + 1], c = 2 * l.Tris[i + 2]; area += ((v[b] - v[a]) * (v[c + 1] - v[a + 1]) - (v[b + 1] - v[a + 1]) * (v[c] - v[a])) / 2; } return Math.Abs(area) / (102 * 102); }
            float with = Thin(s), without = Thin(Make(Bent("'lower'"))); Ok("the helper keeps more of a bent joint", with > without + 0.02f, $"{with} {without}");
            // with the pivots on the side it folds to, and the helper filling the other side, the picture never goes through itself
            string Elbow(string y) => J("'bones':{'upper':{'at':[100,150],'tip':[150,150]},'lower':{'parent':'upper','at':[150," + y + "],'tip':[200,150]}},'helpers':{'e':{'parent':'upper','at':[150," + y + "],'rotate':{'lower':0.5},'react':[{'from':'lower.rot','to':'sy','keys':[[-90,0.3],[0,0]]}]}},'layers':[{'name':'L','at':[100,100],'mesh':5,'bind':{'base':'upper','limb':['e','lower'],'fade':75}}]");
            int Crossed(string y) { var q = Make(Elbow(y)); int n = 0; for (int d = 0; d <= 90; d += 5) { q.Set("lower.rot", -d); q.Update(0.02f); n += Program.Folded(q).Sum(f => f.bad); } return n; }
            // bend: the inside of the fold is the Bezier curve between the two bones, with the pivot as its corner
            string Curve(string bend = "'bend':'lower'") => J("'bones':{'upper':{'at':[40,150],'tip':[150,150]},'lower':{'parent':'upper','at':[150,120],'tip':[260,150]}},'helpers':{'e':{'parent':'upper','at':[150,120]," + bend + "}},'layers':[{'name':'L','at':[100,120],'mesh':6,'bind':{'base':'upper','limb':['e','lower'],'fade':60}}]");
            s = Make(Curve()); s.Update(0.02f); Near("bend rest", Off(s), 0, 1e-4f);
            foreach (float deg in new[] { -30f, -90f, -120f, 40f })
            {
                s.Set("lower.rot", deg); s.Update(0.02f); float off = 0, cs = MathF.Cos(deg / Deg), sn = MathF.Sin(deg / Deg), gap = 0;
                for (float v = 0; v <= 1; v += 0.1f)
                {
                    float dx = 60 * (v - 0.5f), a = (1 - v) * (1 - v), b = 2 * v * (1 - v), c = v * v, X0 = 0, Y0 = 0; // the skinning sum for a point on the line through the pivot
                    foreach (var (bone, w) in new[] { ("upper", a), ("e", b), ("lower", c) }) { var q = At(s, bone, 150 + dx, 120); X0 += w * q[0]; Y0 += w * q[1]; }
                    off = Math.Max(off, Math.Abs(X0 - (150 - 30 * a + 30 * c * cs)) + Math.Abs(Y0 - (120 + 30 * c * sn)));
                }
                Near($"the fold is a Bezier curve at {deg}", off, 0, 0.01f); if (deg > 0) continue;
                foreach (var (bone, w) in new[] { ("upper", 0.25f), ("e", 0.5f), ("lower", 0.25f) }) { var q = At(s, bone, 150, 180); gap += w * ((q[0] - 150) * MathF.Sin(-deg / 2 / Deg) + (q[1] - 120) * MathF.Cos(deg / 2 / Deg)); }
                Near($"the outside keeps its distance at {deg}", gap, 60, 0.05f);
            }
            s = Make(Curve().Replace("150,150]", "150,170]").Replace("260,150]", "260,170]").Replace("\"fade\":60", "\"fade\":80")); int crossed = 0; // the picture is 100 thick, so its middle is at 170
            for (int d = 0; d <= 90; d += 5) { s.Set("lower.rot", -d); s.Update(0.02f); crossed += Program.Folded(s).Sum(f => f.bad); } Ok("bend never folds over itself", crossed == 0, $"{crossed} triangles");
            Error("bend with rotate", Curve("'bend':'lower','rotate':{'lower':0.5}"), "helpers.e.bend", "already turns"); Error("bend off the pivot", Curve().Replace("\"at\":[150,120],\"bend\"", "\"at\":[150,150],\"bend\""), "helpers.e.bend", "on the pivot");
            Ok("bend needs a limb", Load(Arm("'h':{'parent':'upper','at':[200,200],'bend':'lower'}")).Issues.Any(i => i.Level == "warning" && i.Path == "helpers.h.bend"));
            Ok("an elbow pivoting on its inside does not fold over itself", Crossed("100") == 0, $"{Crossed("100")} triangles"); Ok("one pivoting in the middle does, and is reported", Crossed("150") > 0);
            Error("limb ends with a helper", Bent("'lower','e'"), "layers[0].bind.limb[1]", "ends with a bone"); Error("limb with the base again", Bent("'upper'"), "layers[0].bind.limb[0]", "on the joint before it"); Error("limb misspelled", Bent("'lowre'"), "layers[0].bind.limb[0]", "did you mean \"lower\"");

            // messages
            string H(string body) => Arm("'h':{'parent':'upper','at':[150,150]," + body + "}");
            Error("helper: misspelled bone", H("'rotate':{'lowre':0.5}"), "helpers.h.rotate.lowre", "did you mean \"lower\"");
            Error("helper: unknown key", H("'rotat':{'lower':0.5}"), "helpers.h", "unknown key \"rotat\"");
            Error("helper: shares", H("'place':{'lower':0.7,'hand':0.6}"), "helpers.h.place", "more than 1");
            Error("helper: follows itself", H("'place':{'h':0.5}"), "helpers.h", "cannot follow itself");
            Error("helpers wait for each other", Arm("'h':{'parent':'root','at':[1,1],'place':{'g':1}},'g':{'parent':'root','at':[2,2],'place':{'h':1}}"), "helpers.h", "waits for itself");
            Error("helper follows its own child", J("'bones':{'root':{'at':[0,0]},'kid':{'parent':'h','at':[9,9]}},'helpers':{'h':{'parent':'root','at':[5,5],'rotate':{'kid':1}}}"), "helpers.h", "\"h\" needs \"kid\", \"kid\" needs \"h\"");
            Error("helper: not the picture at 0", H("'react':[{'from':'lower.rot','to':'x','keys':[[0,3],[90,9]]}]"), "helpers.h.react[0].keys", "add the key [0, 0]");
            Error("helper: what to measure", H("'react':[{'from':'lower.sx','to':'x','keys':[[0,0],[90,9]]}]"), "helpers.h.react[0].from", "cannot be measured");
            Error("helper: no volume to measure", H("'react':[{'from':'lower.turn','to':'x','keys':[[0,0],[90,9]]}]"), "helpers.h.react[0].from", "has no volume");
            Error("helper: unknown channel", H("'react':[{'from':'lower.rot','to':'turn','keys':[[0,0],[90,9]]}]"), "helpers.h.react[0].to", "not a channel of a helper");
            Error("helper: aim at its own place", Arm("'h':{'parent':'upper','at':[200,200],'aim':'lower'}"), "helpers.h.aim", "no direction");
            Error("helper with volume", H("'spring':{},'volume':{}"), "helpers.h.volume", "cannot have a volume");
            Error("helper shares the names of bones", Arm("'hand':{'parent':'root','at':[1,1],'spring':{}}"), "helpers.hand", "already used");
            Error("helper in a limb", J("'bones':{'root':{'at':[0,0]},'t':{'parent':'root','at':[50,0]}},'helpers':{'h':{'parent':'root','at':[0,9],'spring':{}}},'ik':{'k':{'bones':['h'],'target':'t'}}"), "ik.k.bones[0]", "is a helper");
            Error("helper has no turn", H("'rotate':{'lower':0.5}") + J(",'clips':{'i':{'length':1,'tracks':{'h.swing':1}}}"), "clips.i.tracks.h.swing", "channels of this helper: rot, x, y, sx, sy, mix");
            Ok("idle helper is pointed out", Load(Arm("'h':{'parent':'upper','at':[150,150]}")).Issues.Any(i => i.Level == "warning" && i.Path == "helpers.h"));
        }
    }
}
