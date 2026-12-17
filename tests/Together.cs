// Lanes, events, draw order, areas, skin bones, stretch and shapes in one rig.
using System;
using System.Collections.Generic;
using System.Linq;
using Skel2D.Cli;

namespace Skel2D.Tests
{
    static partial class Tests
    {
        static void TogetherTests()
        {
            string J(string s) => s.Replace('\'', '"');
            const string Figure = "'bones':{'root':{'at':[200,390]},'body':{'parent':'root','at':[200,300]},'upper':{'parent':'body','at':[200,100]},'lower':{'parent':'upper','at':[225,150],'tip':[200,200]},'goal':{'parent':'root','at':[200,200]},'grip':{'parent':'lower','at':[200,200]}},"
                + "'helpers':{'elbow':{'parent':'upper','at':[225,150],'tip':[210,150],'bend':'lower'},'bag':{'parent':'grip','at':[200,200],'spring':{'sag':5}}},'chains':{'cape':{'parent':'body','path':[[150,110],[150,210]],'bones':3,'spring':{'freq':2}}},"
                + "'ik':{'reach':{'bones':['upper','lower'],'target':'goal','soft':4,'stretch':0.5}},"
                + "'layers':[{'name':'cloak','at':[100,100],'mesh':20,'bind':{'base':'body','chains':['cape']}},{'name':'trunk','at':[150,200],'bind':'body'},{'name':'arm','at':[150,100],'mesh':10,'bind':{'base':'upper','limb':['elbow','lower'],'fade':20}}],"
                + "'skins':{'cloak':{'default':null,'options':{'red':{'show':['cloak'],'with':['cape']}}},'arm':{'default':'long','options':{'long':{'with':['reach']}}},'bag':{'default':null,'options':{'small':{'with':['bag']}}}},"
                + "'shapes':{'puff':{'layers':['trunk'],'points':[[200,250,12,-6],[200,290,0,0]],'radius':40}},"
                + "'areas':{'arm':{'bind':{'base':'upper','limb':['elbow','lower'],'fade':20},'polygon':[[160,110],[240,110],[240,190],[160,190]]}},'points':{'held':{'bone':'bag','at':[200,200]}},"
                + "'clips':{'walk':{'length':1,'tracks':{'body.x':{'wave':[[12,1,0]]},'body.rot':{'wave':[[4,1,0.3]]},'puff':{'base':0.2}},'events':{'step':[0.25,0.75]}},"
                + "'wave':{'length':0.8,'tracks':{'goal.x':{'base':40,'wave':[[20,1,0]]},'goal.y':35,'puff':1},'order':[[0.4,{'arm':{'behind':'trunk'}}],[0.6,{}]],'events':{'top':[[0.4,7]]}}}";
            var rig = Load(J(Figure)); Ok("all features in one rig", rig.Issues.Count == 0, string.Join(" | ", rig.Issues)); if (!rig.Ok) return;

            // nothing moves: the picture
            var s = new Skel(rig); s.Wear("cloak", "red"); s.Wear("bag", "small"); s.Settle();
            Near("untouched it is the picture", rig.Layers.Max(l => Enumerable.Range(0, 2 * l.Count).Max(i => Math.Abs(s.Vertices(l)[i] - l.Rest[i]))), 0, 0.002f); Ok("in its own order", s.DrawOrder.SequenceEqual(new[] { 0, 1, 2 }));

            // both lanes at once
            var heard = new List<string>(); s.Event += e => heard.Add($"{e.Name}{e.Lane}"); s.Play("walk"); s.Play("wave", 0, 1); s.Update(0); s.Update(0.2f); s.Update(0.2f); s.Update(0.05f);
            Ok("events of both lanes", string.Join(" ", heard) == "step0 top1", string.Join(" ", heard)); Ok("the upper lane's draw order", s.DrawOrder.SequenceEqual(new[] { 0, 2, 1 }));
            Near("its shape covers the one below", s.Channels[rig.Targets["puff"]], 1, 1e-5f); Ok("the arm lengthens", s.Lengthened(rig.Iks[0]) > 0.05f, $"{s.Lengthened(rig.Iks[0])}");
            float ox, oy, gx, gy, a; var lower = rig.Bones.Find(b => b.Name == "lower").Index; s.BonePoint(lower, 200, 200, out ox, out oy); s.BonePoint(rig.Bones.Find(b => b.Name == "goal").Index, 200, 200, out gx, out gy); Near("and reaches", Math.Abs(ox - gx) + Math.Abs(oy - gy), 0, 0.01f);
            s.BonePoint(rig.Bones.Find(b => b.Name == "bag").Index, 200, 200, out gx, out gy); s.Point("held", out ox, out oy, out a); Near("the point is on the bag", Math.Abs(ox - gx) + Math.Abs(oy - gy), 0, 0.001f);
            var arm = rig.Layers[2]; var v = s.Vertices(arm); int near = Enumerable.Range(0, arm.Count).First(i => Math.Abs(arm.Rest[2 * i] - 200) < 6 && Math.Abs(arm.Rest[2 * i + 1] - 170) < 6); Ok("the area lies on the arm", s.Hit(v[2 * near], v[2 * near + 1]) == "arm");

            // what an option brings goes away with it, stretch and all
            s.Wear("arm", null); s.Update(0.05f); Near("no limb, no lengthening", s.Lengthened(rig.Iks[0]), 0, 0); var m = s.World[lower]; Near("the arm has its own length", MathF.Sqrt(m.A * m.A + m.B * m.B), 1, 1e-4f);
            s.Wear("arm", "long"); s.Update(0.05f); Ok("and back", s.Lengthened(rig.Iks[0]) > 0.05f);

            // a listener changes clothes and clips in the middle; however time is cut, the same comes out, and no frame allocates
            float[] Run(float fps, out string told)
            {
                var q = new Skel(rig); var all = new List<string>(); bool Once() => all.Count(x => x.StartsWith("step")) == 3;
                q.Event += e => { all.Add($"{e.Name}{e.Lane}"); if (e.Name == "step") { if (all.Count(x => x == "step0") == 2) q.Wear("cloak", "red"); if (Once()) { q.Stop(1, 0.2f); q.Wear("bag", "small"); } } };
                q.Play("walk"); q.Play("wave", 0.3f, 1); q.Settle(); for (int i = 0; i < (int)MathF.Round(3 * fps); i++) q.Update(1 / fps); told = string.Join(" ", all);
                return rig.Layers.SelectMany(l => q.Vertices(l)).ToArray();
            }
            var slow = Run(40, out var t1); var fast = Run(120, out var t2); Ok("same events at 40 and 120 fps", t1 == t2 && t1.Length > 0, t1 + " / " + t2); Near("same picture at 40 and 120 fps", slow.Zip(fast, (x, y) => Math.Abs(x - y)).Max(), 0, 0.6f);
            s = new Skel(rig); s.Wear("cloak", "red"); s.Wear("bag", "small"); s.Play("walk"); s.Play("wave", 0, 1); s.Settle(); int n = 0; s.Event += e => n++; void Frame() { s.Update(1 / 60f); foreach (var l in rig.Layers) s.Vertices(l); s.Hit(200, 150); s.Point("held", out _, out _, out _); }
            for (int i = 0; i < 100; i++) Frame(); long bytes = GC.GetAllocatedBytesForCurrentThread(); for (int i = 0; i < 300; i++) Frame(); Near("a frame allocates nothing", GC.GetAllocatedBytesForCurrentThread() - bytes, 0, 0); Ok("with events on the way", n > 5);

            // an area that only bends in some clothes is looked at in them
            const string Elbow = "'bones':{'up':{'at':[100,200]},'low':{'parent':'up','at':[200,200],'tip':[300,200]}},'layers':[{'name':'A','at':[100,150],'bind':'up'}],'areas':{'arm':{'bind':{'base':'up','limb':['low'],'fade':20},'polygon':[[110,150],[300,150],[300,250],[110,250]]}},'controls':{'fold':{'range':[0,1],'drive':{'low.rot':-170}}}";
            foreach (bool dressed in new[] { false, true })
            {
                var l = new List<string>(); Program.CheckAreas(Rigged(J(Elbow + (dressed ? ",'skins':{'g':{'default':null,'options':{'on':{'with':['low']}}}}" : ""))), (at, why, hint) => l.Add(at + ": " + why));
                Ok($"an outline that folds, {(dressed ? "in an outfit" : "always")}", l.Count == 1 && l[0].Contains("at fold=1" + (dressed ? ", with g=on" : "")), string.Join(" | ", l));
            }
            var mix = Rigged(J("'bones':{'b':{'at':[100,100]}},'helpers':{'soft':{'parent':'b','at':[110,110],'spring':{}}},'layers':[{'name':'A','at':[100,100],'bind':{'base':'b','zones':{'soft':[105,105,8,8]}}},{'name':'B','at':[100,100],'bind':'b'}],'skins':{'fur':{'default':'x','options':{'x':['A'],'y':{'show':['A'],'hide':['B']}}},'jelly':{'default':null,'options':{'on':{'with':['soft']}}}}"));
            Ok("a small part that another group sets loose", !Doubts(mix).Exists(x => x.StartsWith("layers.A")), string.Join(" | ", Doubts(mix)));

            // numbers that would overflow, and gaps in lists
            void Bad(string what, string extra, string path, string says) => Error(what, J("'bones':{'b':{'at':[100,100]}},'layers':[{'name':'A','at':[100,100],'bind':'b'}]," + extra), path, says);
            Bad("a huge push", "'shapes':{'p':{'layers':['A'],'points':[[150,150,1e39,0]]}}", "shapes.p.points[0]", "out of range"); Bad("a huge ellipse", "'areas':{'a':{'bind':'b','ellipse':[1e39,160,5,5]}}", "areas.a.ellipse", "out of range"); Bad("a point far away", "'points':{'q':{'bone':'b','at':[1e30,300]}}", "points.q.at", "out of range");
            Bad("a hole in a polygon", "'areas':{'a':{'bind':'b','polygon':[[100,100],[140,100],null,[140,140]]}}", "areas.a.polygon[2]", "got nothing"); Bad("an empty zone", "'areas':{'a':{'bind':{'base':'b','zones':{'b':null}},'ellipse':[100,160,5,5]}}", "areas.a.bind.zones.b", "got nothing");
            var big = Rigged(J("'bones':{'b':{'at':[100,100]}},'layers':[{'name':'A','at':[100,100],'bind':'b'}],'shapes':{'p':{'layers':['A'],'points':[[150,150,9e8,9e8]]}},'areas':{'a':{'bind':'b','ellipse':[9e8,-9e8,5,5]}},'points':{'q':{'bone':'b','at':[-9e8,9e8]}}")); s = new Skel(big); s.Set("p", 1); s.Set("b.rot", 33); s.Update(0); s.Point("q", out ox, out oy, out a); Ok("the largest numbers still work", !s.Vertices(big.Layers[0]).Concat(s.Area("a")).Append(ox).Append(oy).Append(a).Any(x => float.IsNaN(x) || float.IsInfinity(x)));
            var past = Load(J("'bones':{'b':{'at':[100,100]}},'layers':[{'name':'A','at':[100,100],'bind':'b'}],'clips':{'c':{'length':2,'events':{'step':[3]}}}")); Ok("one error for a time past the end", past.Issues.Count == 1 && past.Issues[0].Message.Contains("out of range"), string.Join(" | ", past.Issues));

            // what is written for one moment happens in one frame: event, order key and step key
            int late = 0, told = 0;
            foreach (float fps in new[] { 30f, 60f, 144f }) for (int k = 0; k < 20; k++)
            {
                string t = (k * 0.05f).ToString("0.00"), next = (k * 0.05f + 0.04f).ToString("0.00");
                var q = Make(J("'bones':{'b':{'at':[0,0]}},'layers':[{'name':'A','at':[100,100],'bind':'b'},{'name':'B','at':[100,100],'bind':'b'}],'clips':{'c':{'length':1,'events':{'e':[" + t + "]},'order':[[" + t + ",{'A':{'front':'B'}}],[" + next + ",{}]],'tracks':{'b.x':{'keys':[[" + t + ",50,'step'],[" + next + ",0,'step']]}}}}"));
                q.Event += e => { told++; if (q.DrawOrder[0] != 1 || q.Channels[q.Rig.Targets["b.x"]] < 49) late++; }; q.Play("c"); for (int i = 0; i < 5 * fps; i++) q.Update(1 / fps);
            }
            Ok("one moment is one frame", told > 280 && late == 0, $"{late} of {told}");

            // a quicker stop counts, a slower one does not, and no length of time breaks anything
            s = new Skel(rig); s.Play("wave", 0, 1); s.Stop(1, 10); s.Update(0.1f); float was = s.Channels[rig.Targets["goal.y"]]; s.Stop(1, 0.1f); s.Update(0); Near("a quicker stop starts where things are", s.Channels[rig.Targets["goal.y"]], was, 0.01f);
            s.Stop(1, 5); s.Update(0.2f); Near("and is done soon", s.Channels[rig.Targets["goal.y"]], 0, 1e-4f);
            s = new Skel(rig); s.Wear("cloak", "red"); s.Play("walk"); s.Play("wave", float.PositiveInfinity, 1); s.Update(0.02f); s.Update(float.NaN); s.Settle(float.PositiveInfinity); s.Stop(1, float.PositiveInfinity); s.Update(0.02f); Ok("endless fades and times", !s.World.Any(x => float.IsNaN(x.A + x.Tx)) && !s.Channels.Any(float.IsNaN));

            // check knows that points and areas use bones too
            var said = new List<string>(); Program.CheckSkins(rig, (at, why, hint) => said.Add(at + ": " + why)); Ok("an option that moves only a point is of use", said.Count == 0, string.Join(" | ", said));
        }
    }
}
