// Bones and constraints that belong to an outfit.
using System;
using System.Collections.Generic;
using System.Linq;
using Woora.Cli;

namespace Woora.Tests
{
    static partial class Tests
    {
        static void WearTests()
        {
            string J(string s) => s.Replace('\'', '"');
            // Everything hangs from body. cape brings a bone with a child, and a chain on that child; hair is always there
            const string Body = "'bones':{'body':{'at':[200,100]},'cape':{'parent':'body','at':[200,120]},'hem':{'parent':'cape','at':[200,160]},'upper':{'parent':'body','at':[220,100]},'lower':{'parent':'upper','at':[260,130]},'hand':{'at':[300,100]}},",
                Chains = "'chains':{'hair':{'parent':'body','path':[[190,90],[190,190]],'bones':4},'tail':{'parent':'hem','path':[[200,180],[200,280]],'bones':4},'cord':{'parent':'body','path':[[210,100],[210,200]],'bones':3,'spring':{'stretch':0.5,'gravity':20}}},",
                Ik = "'ik':{'reach':{'bones':['upper','lower'],'target':'hand'}},",
                Helpers = "'helpers':{'bag':{'parent':'body','at':[230,150],'spring':{'sag':8,'damping':0.2}},'charm':{'parent':'body','at':[200,120],'place':{'cape':1},'rotate':{'cape':0.5}},'point':{'parent':'body','at':[150,100],'aim':{'target':'cape','stretch':1}}},",
                Clips = ",'clips':{'go':{'length':1,'tracks':{'body.rot':{'wave':[[12,1,0]]},'body.x':{'wave':[[40,1,0.2]]},'cape.rot':{'base':15,'wave':[[9,2,0]]},'cape.y':10,'hem.y':7,'tail.rot':20,'reach.mix':-0.2,'wind':0.5}}}";
            string Rigged(string groups) => J(Body + Chains + Ik + Helpers + "'layers':[{'name':'L','at':[100,100],'bind':'body'}]" + (groups == "" ? "" : ",'skins':{" + groups + "}") + Clips);
            const string Cloak = "'cloak':{'default':null,'options':{'long':{'with':['cape']}}}";
            int Ix(Skel s, string bone) => s.Rig.Bones.FindIndex(b => b.Name == bone);
            float[] P(Skel s, string bone, bool tip = false) { var b = s.Rig.Bones[Ix(s, bone)]; s.BonePoint(b.Index, tip ? b.TipX : b.X, tip ? b.TipY : b.Y, out var x, out var y); return new[] { x, y }; }
            float Gap(float[] a, float[] b) => MathF.Sqrt((a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]));
            float Angle(Skel s, string bone) { var m = s.World[Ix(s, bone)]; return MathF.Atan2(m.B, m.A) * 180 / MathF.PI; }
            // how far a bone is from where its parent alone would carry it
            float Loose(Skel s, string bone) { var m = s.World[Ix(s, bone)]; var p = s.World[Ix(s, "body")]; float w = 0; foreach (var (x, y) in new[] { (0f, 0f), (400f, 0f), (0f, 400f), (400f, 400f) }) w = Math.Max(w, Math.Abs(m.X(x, y) - p.X(x, y)) + Math.Abs(m.Y(x, y) - p.Y(x, y))); return w; }
            bool Sound(Skel s) => s.World.All(m => !float.IsNaN(m.A + m.B + m.C + m.D + m.Tx + m.Ty)) && !s.Channels.Any(float.IsNaN);
            bool Alike(Skel a, Skel b, params string[] except) => Enumerable.Range(0, a.World.Length).All(i => except.Contains(a.Rig.Bones[i].Chain?.Name ?? a.Rig.Bones[i].Name) || a.World[i].Equals(b.World[i]));
            Skel Go(string groups, float at = 0) { var q = Make(Rigged(groups)); q.Play("go"); q.Settle(at); return q; }
            bool On(Skel s, string bone) => s.Active(s.Rig.Bones[Ix(s, bone)]);

            // ---- off: fixed to the parent, with everything that hangs from it ----
            var s = Go(Cloak); Ok("off with its descendants", !On(s, "cape") && !On(s, "hem") && !On(s, "tail_1") && !On(s, "tail_4") && On(s, "body") && On(s, "hair_1") && On(s, "charm"));
            float off = 0; for (int i = 0; i < 60; i++) { s.Update(1 / 60f); foreach (var b in new[] { "cape", "hem", "tail_1", "tail_4", "charm", "point" }) off = Math.Max(off, Loose(s, b)); } Near("what is off ignores its channels, and its followers see it stand still", off, 0, 2e-3f); Ok("no NaN", Sound(s));
            s.Set("cape.x", 30); s.Set("cape.sx", 0.5f); s.Update(0); Near("Set() waits", Loose(s, "cape"), 0, 1e-3f); Near("the channels say so too", s.Channels[s.Rig.Targets["cape.x"]] + s.Channels[s.Rig.Targets["cape.rot"]], 0, 0);
            s.Wear("cloak", "long"); Ok("Active knows at once, the pose does not yet", On(s, "tail_4") && Loose(s, "cape") < 1e-3f); s.Update(0); Ok("and shows once it is worn", Loose(s, "cape") > 30);
            s = Make(Rigged(Cloak)); s.Wear("cloak", "long"); s.Set("cape.y", 25); s.Set("cape.rot", 40); s.Update(0); Near("the follower goes along", Gap(P(s, "charm"), P(s, "cape")), 0, 1e-3f); Near("and turns", Angle(s, "charm"), 20, 1e-2f);
            s.Wear("cloak", "none"); s.Update(0); Near("taken off", Loose(s, "cape") + Loose(s, "charm") + Loose(s, "tail_4"), 0, 2e-3f);

            // a volume that is off does not turn, whoever asks
            s = Make(J("'bones':{'body':{'at':[200,300]},'head':{'parent':'body','at':[200,200],'volume':{'center':[200,150],'radius':[60,60,50]}},'nose':{'parent':'head','at':[200,150]}},'helpers':{'h':{'parent':'body','at':[200,150],'react':[{'from':'head.turn','to':'y','keys':[[0,0],[10,20]]}]}},'skins':{'m':{'default':null,'options':{'mask':{'with':['head']}}}}"));
            s.Set("head.turn", 10); s.Update(0); Near("no turn while off", Gap(P(s, "nose"), new[] { 200f, 150f }) + Gap(P(s, "h"), new[] { 200f, 150f }), 0, 1e-3f); s.Wear("m", "mask"); s.Update(0); Ok("turns when worn", P(s, "nose")[0] > 205); Near("and is measured", P(s, "h")[1], 170, 1e-3f);

            // a chain that is off is like mix -1 without rot
            s = Go("'t':{'default':null,'options':{'on':{'with':['cord']}}}"); s.Set("cord.rot", 30); var stiff = Go(""); stiff.Set("cord.mix", -1); off = 0;
            for (int i = 0; i < 60; i++) { s.Update(1 / 60f); stiff.Update(1 / 60f); for (int k = 1; k <= 3; k++) off = Math.Max(off, Gap(P(s, "cord_" + k, true), P(stiff, "cord_" + k, true))); } Near("a chain that is off is stiff", off, 0, 1e-3f); Ok("the rest is not", Alike(s, stiff, "cord"));

            // a helper that is off computes nothing; a soft one neither
            string pack = "'pack':{'default':null,'options':{'on':{'with':['bag','charm','point','cape']},'bare':{'with':['bag','charm']}}}";
            s = Go(pack); off = 0; for (int i = 0; i < 60; i++) { s.Moved(i % 7, 0); s.Update(1 / 60f); foreach (var b in new[] { "bag", "charm", "point" }) off = Math.Max(off, Loose(s, b)); } Near("helpers that are off go along with the parent", off, 0, 1e-3f);
            s.Wear("pack", "on"); off = 0; for (int i = 0; i < 60; i++) { s.Moved(i % 7, 0); s.Update(1 / 60f); off = Math.Max(off, Loose(s, "bag")); } Ok("the bag swings", off > 1); Ok("the others follow", Loose(s, "charm") > 1 && Loose(s, "point") > 1);

            // a limb that is off turns nothing, and its bones keep their own channels
            s = Make(Rigged("'w':{'default':null,'options':{'sword':{'with':['reach']}}}")); var limb = s.Rig.Iks[0]; s.Set("hand.y", 60); s.Set("upper.rot", 25); s.Update(0); Near("a limb that is off", Angle(s, "upper"), 25, 1e-2f); Ok("its bones are on", On(s, "upper") && !s.Active(limb)); Near("out of reach of nothing", s.OutOfReach(limb), 0, 0);
            s.Wear("w", "sword"); s.Update(0); Ok("the limb is on", s.Active(limb)); var hand = P(s, "hand"); var low = s.Rig.Bones[Ix(s, "lower")]; s.BonePoint(low.Index, 300, 100, out var ex, out var ey); Near("and reaches", Gap(hand, new[] { ex, ey }), 0, 0.05f);
            s = Make(Rigged("'w':{'default':null,'options':{'arm':{'with':['lower']}}}")); s.Set("hand.y", 60); s.Update(0); Ok("a limb without its second bone does nothing", !s.Active(s.Rig.Iks[0])); Near("nor does its first", Loose(s, "upper") + Loose(s, "lower"), 0, 1e-3f);
            s = Make(Rigged("'w':{'default':null,'options':{'on':{'with':['hand']}}}")); s.Set("hand.y", 60); s.Set("body.y", 10); s.Update(0); s.BonePoint(Ix(s, "lower"), 300, 100, out ex, out ey); Near("a target that is off stands still", Gap(new[] { ex, ey }, new[] { 300f, 100f }), 0, 0.05f);
            // a limb that had gone the long way round starts again from the shorter one
            string gun = J("'bones':{'g':{'at':[200,200]},'t':{'at':[300,200]}},'ik':{'aim':{'bones':['g'],'target':'t'}},'skins':{'w':{'options':{'on':{'with':['aim']}}}}");
            void Aim(Skel q, float deg) { q.Set("t.x", 100 * MathF.Cos(deg * MathF.PI / 180) - 100); q.Set("t.y", 100 * MathF.Sin(deg * MathF.PI / 180)); q.Set("aim.mix", -0.5f); q.Update(1 / 60f); }
            s = Make(gun); for (int i = 0; i <= 200; i += 5) Aim(s, i); Near("half mixed past the half turn", Angle(s, "g"), 100, 0.1f); s.Wear("w", null); s.Update(1 / 60f); Near("let go", Angle(s, "g"), 0, 0.01f); s.Wear("w", "on"); s.Update(1 / 60f); Near("starts from the shorter way", Angle(s, "g"), -80, 0.1f);

            // MoveTo on a bone that is off does not add up, and holds once it is worn
            s = Make(Rigged(Cloak)); for (int i = 0; i < 50; i++) { s.MoveTo("cape", 250, 180); s.Update(1 / 60f); } Near("still at home", Loose(s, "cape"), 0, 1e-3f); s.Wear("cloak", "long"); s.Update(1 / 60f); Near("there when it comes on", Gap(P(s, "cape"), new[] { 250f, 180f }), 0, 0.01f);

            // ---- coming on ----
            // in the middle of fast motion: at rest for that pose and no jolt, compared with a figure that always wore it
            string run = J("'bones':{'body':{'at':[200,100]}},'chains':{'cord':{'parent':'body','path':[[200,100],[200,200]],'bones':4,'spring':{'stretch':0.4}}},'helpers':{'bag':{'parent':'body','at':[230,150],'spring':{'sag':8,'damping':0.2}}},'skins':{'k':{'default':null,'options':{'on':{'with':['cord','bag']}}}},'clips':{'run':{'length':3,'loop':false,'tracks':{'body.x':{'keys':[[0,0,'linear'],[3,1200]]}}}}");
            foreach (string how in new[] { "a clip", "Moved", "Set" })
            {
                int n = 0; void Frame(Skel q) { if (how == "Moved") q.Moved(400 / 60f, 0); if (how == "Set") q.Set("body.x", 400 / 60f * n); q.Update(1 / 60f); }
                float Away(Skel q, string bone) { var p = P(q, bone, true); var b = q.Rig.Bones[Ix(q, bone)]; q.BonePoint(0, b.TipX, b.TipY, out var x, out var y); return Gap(p, new[] { x, y }); }
                s = Make(run); var always = Make(run); always.Wear("k", "on"); if (how == "a clip") { s.Play("run"); always.Play("run"); } for (; n < 60; n++) { Frame(s); Frame(always); }
                Near(how + ": stiff before", Away(s, "cord_4") + Away(s, "bag"), 0, 2e-3f); s.Wear("k", "on"); float soon = 0, most = 0, normal = 0, bag = 0;
                for (int i = 0; i < 60; i++, n++) { Frame(s); Frame(always); if (i < 6) soon = Math.Max(soon, Away(s, "cord_4")); most = Math.Max(most, Away(s, "cord_4")); normal = Math.Max(normal, Away(always, "cord_4")); bag = Math.Max(bag, Away(s, "bag")); }
                // at 60 fps Set() moves the body in jerks, which leaves a little more
                Ok(how + ": the tip starts at rest", soon < (how == "Set" ? 9 : 3), $"{soon}px in 0.1s"); Ok(how + ": and swings out to where it would be", most > 0.8f * normal && most < 1.7f * normal, $"{most}px, usually {normal}px"); Ok(how + ": the bag feels no blow", bag < (how == "Set" ? 7 : 0.05f), $"{bag}px");
            }
            // the wind and the weight of the moment are part of the rest
            s = Make(Rigged("'k':{'default':null,'options':{'on':{'with':['cord','bag']}}}")); s.Set("wind", 1); s.Set("gravity", 1); s.Set("body.rot", 25); s.Settle(); s.Wear("k", "on"); s.Update(0); var first = P(s, "cord_3", true); var sack = P(s, "bag"); for (int i = 0; i < 300; i++) s.Update(1 / 60f);
            Near("on at rest: nothing moves after it", Gap(first, P(s, "cord_3", true)) + Gap(sack, P(s, "bag")), 0, 0.05f); Ok("which is not the picture", Gap(sack, new[] { 230f, 150f }) > 5);

            // the springs that were on do not notice, to the last bit, and neither do they when it comes off; nor is anything allocated
            var still = Go(Cloak); var busy = Go(Cloak); bool same = true; var own = new[] { "cape", "hem", "tail", "charm", "point" };
            for (int i = 0; i < 200; i++)
            {
                if (i % 9 == 4) busy.Wear("cloak", "long"); if (i % 9 == 8) busy.Wear("cloak", null);
                foreach (var q in new[] { still, busy }) { q.Moved(i % 5, 0); q.Turned(i % 3 - 1, 200, 380); q.Set("body.y", i % 4); q.Update(1 / 70f); } same &= Alike(still, busy, own) && Sound(busy);
            }
            Ok("untouched springs do not notice", same);
            long bytes = GC.GetAllocatedBytesForCurrentThread(); for (int i = 0; i < 100; i++) { busy.Wear("cloak", (i & 1) == 0 ? "long" : null); busy.Update(1 / 60f); } Ok("bringing bones allocates nothing", GC.GetAllocatedBytesForCurrentThread() == bytes);
            // off and on again before anything is drawn is no change at all
            var one = Go(Cloak); one.Wear("cloak", "long"); one.Settle(); var two = Go(Cloak); two.Wear("cloak", "long"); two.Settle(); for (int i = 0; i < 40; i++) { two.Wear("cloak", null); two.Wear("cloak", "long"); one.Update(1 / 60f); two.Update(1 / 60f); } Ok("put back at once", Alike(one, two));
            // when a limb comes on, the arm is suddenly elsewhere: a sleeve on it goes along and is not thrown
            string sleeve = J("'bones':{'up':{'at':[100,100]},'low':{'parent':'up','at':[200,130]},'hand':{'at':[300,100]}},'ik':{'hold':{'bones':['up','low'],'target':'hand'}},'chains':{'sleeve':{'parent':'low','path':[[300,100],[300,200]],'bones':3,'spring':{'hang':1}}},'skins':{'w':{'default':null,'options':{'gun':{'with':['hold']}}}}");
            s = Make(sleeve); s.Set("hand.x", -120); s.Set("hand.y", 40); s.Settle(); var root = P(s, "sleeve_1"); s.Wear("w", "gun"); float thrown = 0; for (int i = 0; i < 60; i++) { s.Update(1 / 60f); var p = P(s, "sleeve_1"); thrown = Math.Max(thrown, Gap(P(s, "sleeve_3", true), new[] { p[0], p[1] + 100 })); }
            Ok("the arm is elsewhere", Gap(root, P(s, "sleeve_1")) > 100); Near("the sleeve hangs on as before", thrown, 0, 0.1f);
            foreach (var hang in new[] { "0", "0.5", "1" }) foreach (var mode in new[] { SkelPhysics.Run, SkelPhysics.Hold })
            {
                // the place of rest in the new outfit is where it is at once, and a lump on the arm does the same
                s = Make(sleeve.Replace("\"hang\":1", "\"hang\":" + hang).Replace("\"skins\"", "\"helpers\":{\"pad\":{\"parent\":\"low\",\"at\":[250,115],\"spring\":{\"sag\":8,\"max\":20}}},\"skins\"")); s.Set("gravity", 0.5f); s.Set("hand.x", -120); s.Set("hand.y", 40); s.Settle();
                float[] Seen() { var tip = P(s, "sleeve_3", true); var pad = P(s, "pad"); return new[] { tip[0], tip[1], pad[0], pad[1] }; } float Off(float[] a, float[] b) => Math.Max(Gap(a, b), Gap(new[] { a[2], a[3] }, new[] { b[2], b[3] }));
                s.Physics = mode; s.Wear("w", "gun"); s.Update(0); var at = Seen(); float far = 0; for (int i = 0; i < 120; i++) { s.Update(1 / 60f); far = Math.Max(far, Off(at, Seen())); } Near($"nothing on the arm stirs, hang {hang}, {mode}", far, 0, 0.1f);
                if (mode == SkelPhysics.Run) { s.Settle(); Near($"and it is at rest, hang {hang}", Off(at, Seen()), 0, 0.5f); }
            }

            // ---- before the first Update, Settle, ResetPhysics, Hold and Off ----
            // what is worn from the start is like a rig in which nothing can be taken off
            foreach (bool settle in new[] { false, true })
            {
                s = Make(Rigged(Cloak)); var plain = Make(Rigged("")); s.Play("go"); plain.Play("go"); s.Wear("cloak", "long"); s.Update(0); plain.Update(0); same = Alike(s, plain); if (settle) { s.Wear("cloak", null); s.Update(0.1f); s.Wear("cloak", "long"); s.Settle(0.3f); plain.Settle(0.3f); same &= Alike(s, plain); }
                for (int i = 0; i < 60; i++) { s.Update(1 / 45f); plain.Update(1 / 45f); same &= Alike(s, plain); } Ok(settle ? "Settle right after Wear" : "worn before the first Update", same);
            }
            s = Go(Cloak, 0.4f); s.Wear("cloak", "long"); s.ResetPhysics(); var reset = Go("", 0.4f); reset.ResetPhysics(); Ok("ResetPhysics right after Wear", Alike(s, reset));
            s = Go("'k':{'default':null,'options':{'on':{'with':['cord','bag']}}}"); s.Physics = SkelPhysics.Hold; s.Wear("k", "on"); s.Update(0); var kept = Angle(s, "cord_2") - Angle(s, "body"); float bend = 0; for (int i = 0; i < 40; i++) { s.Update(1 / 60f); bend = Math.Max(bend, Math.Abs(Angle(s, "cord_2") - Angle(s, "body") - kept)); }
            // chains are drawn up to one step behind the body
            Ok("held: at rest first, then fixed", Math.Abs(kept) > 1 && bend < 0.7f, $"{kept} {bend}"); float was = Angle(s, "cord_3"); s.Physics = SkelPhysics.Run; s.Update(1 / 60f); Near("and lets go without a jolt", Angle(s, "cord_3"), was, 3);
            s = Go("'k':{'default':null,'options':{'on':{'with':['cord','bag']}}}"); s.Physics = SkelPhysics.Off; s.Wear("k", "on"); s.Update(0); Near("stiff without physics", Loose(s, "cord_3") + Loose(s, "bag"), 0, 1e-3f); s.Physics = SkelPhysics.Run; was = Angle(s, "cord_3"); s.Update(Skel.Step); Near("and starts from there", Angle(s, "cord_3"), was, 2);
            s = Go(Cloak); for (int i = 0; i < 30; i++) { s.Wear("cloak", i % 2 == 0 ? "long" : null); s.Moved(i % 4 * 300, 0); s.Turned(i % 5 * 40, 200, 300); s.Update(i % 3 * 0.004f); } Ok("jumps, turns and changes at once", Sound(s));

            // ---- who wears it ----
            s = Make(Rigged("'cloak':{'options':{'long':{'with':['cape']},'short':[]}}")); Ok("the default outfit brings its own", On(s, "cape") && On(s, "tail_2")); s.Wear("cloak", "short"); Ok("the other option does not", !On(s, "cape"));
            s = Make(Rigged("'cloak':{'options':{'long':{'with':['cape','tail']},'red':{'with':['cape']}}},'hat':{'default':null,'options':{'hood':{'with':['tail','cape']}}}")); Ok("a part can be left at home", On(s, "tail_1")); s.Wear("cloak", "red"); Ok("shared by two options of a group", On(s, "cape") && !On(s, "tail_1"));
            s.Wear("hat", "hood"); Ok("and by another group", On(s, "tail_1")); s.Wear("cloak", null); Ok("either is enough", On(s, "cape") && On(s, "tail_1")); s.Wear("hat", null); Ok("until both are off", !On(s, "cape") && !On(s, "tail_1"));
            s = Make(Rigged("'cloak':{'options':{'long':{'with':['cape']}}},'x':{'default':null,'options':{'y':{'with':['hem']}}}")); Ok("a part of something", On(s, "cape") && !On(s, "hem")); s.Wear("x", "y"); s.Wear("cloak", null); Ok("needs what it hangs from", !On(s, "hem"));
            s = Make(Rigged(Cloak)); int look = s.LookVersion; s.Wear("cloak", "long"); Ok("the look is about layers", s.LookVersion == look);
            s = Make(Rigged("")); Ok("without with everything is on", s.Rig.Bones.All(s.Active) && s.Rig.Iks.All(s.Active));
            Ok("a list still shows", Load(J(Bones.Replace('"', '\'') + ",'layers':[{'name':'L','at':[0,0],'bind':'a'}],'skins':{'o':{'options':{'x':['L']}}}")).SkinGroups[0].Options[0] is Skin k0 && k0.Show.Length == 1 && k0.With.Length == 0);

            // ---- messages ----
            string At1(string list) => Rigged("'o':{'options':{'x':{'with':" + list + "}}}"); const string Where = "skins.o.options.x.with";
            Error("unknown name", At1("['cape','haor']"), Where + "[1]", "no bone, helper, chain, IK limb or path named \"haor\"did you mean \"hair\""); Error("a limb is suggested too", At1("['raech']"), Where + "[0]", "did you mean \"reach\"");
            Error("one link", At1("['tail_2']"), Where + "[0]", "one link of the chain \"tail\"name the whole chain: \"tail\""); Error("a layer", At1("['L']"), Where + "[0]", "list it under show"); Error("with is a list", At1("'cape'"), Where, "expected a list"); Error("not a name", At1("[3]"), Where + "[0]", "expected text"); Error("null", At1("[null]"), Where + "[0]", "a name is required");
            Error("wind cannot be worn", At1("['wind']"), Where + "[0]", "no bone, helper"); Ok("one name twice is one", Load(At1("['cape','cape','reach','reach']")) is Rig r2 && r2.Ok && r2.SkinGroups[0].Options[0].With.Length == 1 && r2.SkinGroups[0].Options[0].Limbs.Length == 1);

            // ---- what check finds ----
            string Dress(string layers, string groups) => J(Body + Chains + Ik + Helpers + "'layers':[" + string.Join(",", ("L>body," + layers).Split(',').Select(l => { var q = l.Split('>'); return $"{{'name':'{q[0]}','at':[180,100],'bind':" + (q[1].StartsWith("{") ? q[1].Replace(';', ',') : $"'{q[1]}'") + "}"; })) + "],'skins':{" + groups + "}");
            void Finds(string what, string body, params string[] want) { var r = Load(body); var d = r.Ok ? Doubts(r) : r.Issues.Select(i => i.ToString()).ToList(); Ok(what, d.Count == want.Length && want.All(w => d.Any(x => x.Contains(w))), "got: " + string.Join(" | ", d)); }
            Finds("a sound cloak", Dress("C>cape", "'cloak':{'default':null,'options':{'long':{'show':['C'],'with':['cape']}}}"));
            Finds("with alone is enough", Dress("C>charm", "'cloak':{'default':null,'options':{'long':{'with':['cape']}}}"));
            Finds("a limb alone is enough", Dress("C>lower", "'w':{'default':null,'options':{'sword':{'with':['reach']}}}"));
            Finds("nothing is bound to it", Dress("C>hand", "'cloak':{'default':null,'options':{'long':{'with':['cape']}}}"), "skins.cloak.options.long: the option changes nothing");
            Finds("a forgotten with", Dress("C>cape", "'cloak':{'default':null,'options':{'long':{'show':['C'],'with':['cape']},'short':['C']}}"), "layers.C: the layer is visible while \"cape\", which moves it, is off: with cloak=short");
            Finds("a forgotten show", Dress("C>cape", "'cloak':{'default':null,'options':{'long':{'with':['cape']}}}"), "layers.C: the layer is visible while \"cape\", which moves it, is off: in the default outfit");
            Finds("a part of a layer may rest", Dress("C>{'base':'body';'zones':{'bag':[200;150;20;20]}}", "'p':{'default':null,'options':{'on':{'with':['bag']}}}"));
            Finds("two at once are one message", Dress("C>{'base':'cape';'zones':{'bag':[200;150;60;60]}}", "'p':{'default':null,'options':{'on':{'show':['C'],'with':['bag','cape']},'half':['C']}}"), "layers.C: the layer is visible while \"cape\", \"bag\", which move it, are off: with p=half");
            Finds("twins that bring different things", Dress("C>cape,D>bag", "'p':{'default':null,'options':{'a':{'show':['C','D'],'with':['cape','bag']},'b':{'show':['C','D'],'with':['bag','cape']}}}"), "skins.p.options.b: the option changes nothing: it looks the same as \"a\"");
            Finds("not twins", Dress("C>{'base':'body';'zones':{'bag':[200;150;20;20]}},D>{'base':'body';'zones':{'cape':[200;150;20;20]}}", "'p':{'default':null,'options':{'a':{'with':['cape']},'b':{'with':['bag']}}}"));

            // the reasoning gives the same answers as trying every outfit
            uint seed = 11; int Rnd(int m) { seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5; return (int)(seed >> 8) % m; } int wrong = 0, found = 0, fine = 0; string example = ""; var names = new[] { "b0", "b1", "b2", "b3" };
            for (int round = 0; round < 400; round++)
            {
                // b1 hangs from b0, b3 from b2 or b1; every layer is on one bone
                string Some(string letter, int mask) => "[" + string.Join(",", Enumerable.Range(0, 4).Where(i => (mask >> i & 1) != 0).Select(i => $"'{letter}{i}'")) + "]";
                string Group(int g) => $"'g{g}':{{{(Rnd(2) == 0 ? "'default':null," : "")}'options':{{" + string.Join(",", Enumerable.Range(0, 1 + Rnd(3)).Select(k => { int show = Rnd(16) & Rnd(16), hide = Rnd(16) & Rnd(16) & Rnd(16) & ~show; return $"'o{k}':{{'show':{Some("L", show)},'hide':{Some("L", hide)},'with':{Some("b", Rnd(16) & Rnd(16))}}}"; })) + "}}";
                string body = J($"'bones':{{'r':{{'at':[200,390]}},'b0':{{'parent':'r','at':[150,150]}},'b1':{{'parent':'b0','at':[160,150]}},'b2':{{'parent':'r','at':[170,150]}},'b3':{{'parent':'{(Rnd(2) == 0 ? "b2" : "b1")}','at':[180,150]}}}},'layers':[" + string.Join(",", Enumerable.Range(0, 4).Select(i => $"{{'name':'L{i}','at':[100,100],'mesh':60,'bind':'{(Rnd(5) == 0 ? "r" : "b" + Rnd(4))}'}}")) + "],'skins':{" + string.Join(",", Enumerable.Range(0, 3).Select(Group)) + "}");
                s = Make(body); var gs = s.Rig.SkinGroups; var doubts = Doubts(s.Rig); var choices = gs.Select(g => g.Options.Select(o => o.Name).Concat(g.Default < 0 || g.Options.Count == 1 ? new[] { "none" } : new string[0]).ToArray()).ToArray();
                IEnumerable<string[]> All(params string[][] c) => from a in c[0] from b in c[1] from d in c[2] select new[] { a, b, d };
                // what can be seen in an outfit: each layer hidden, at rest because its bone is off, or moved by the bones that are on above it
                string[] Look(string[] wear) { for (int g = 0; g < 3; g++) s.Wear("g" + g, wear[g]); return s.Rig.Layers.Select(l => { if (!s.Visible(l)) return "-"; string m = ""; for (int b = l.BoneIx[0]; b >= 0; b = s.Rig.Bones[b].Parent) m += s.Active(s.Rig.Bones[b]) ? "1" : "0"; return m; }).ToArray(); }
                var looks = All(choices).Select(Look).ToList(); var said = new HashSet<string>(); for (int l = 0; l < 4; l++) if (looks.Any(x => x[l].Contains("0"))) said.Add($"layers.L{l} off");
                for (int g = 0; g < 3; g++) foreach (var o in gs[g].Options)
                    { var with = choices.ToArray(); with[g] = new[] { o.Name }; var without = choices.ToArray(); without[g] = new[] { "none" }; if (All(with).Select(Look).Zip(All(without).Select(Look), (a, b) => a.SequenceEqual(b)).All(x => x)) said.Add($"skins.g{g}.options.{o.Name} nothing"); else fine++; }
                var got = new HashSet<string>(doubts.Where(d => d.Contains("which move") || d.Contains("wearing none")).Select(d => d.Substring(0, d.IndexOf(':')) + (d.Contains("which move") ? " off" : " nothing"))); bool ok = said.SetEquals(got); found += said.Count;
                foreach (var d in doubts.Where(d => d.Contains("which move"))) // the outfit it names really shows the problem
                {
                    s = new Skel(s.Rig); int w = d.LastIndexOf(": with "); if (w > 0) foreach (var p in d.Substring(w + 7).Split(',')) s.Wear(p.Split('=')[0], p.Split('=')[1]);
                    var l = s.Rig.Layers[d[8] - '0']; ok &= s.Visible(l) && !s.Active(s.Rig.Bones[l.BoneIx[0]]);
                }
                if (!ok) { wrong++; example = body + "\n said " + string.Join(", ", said) + "\n got " + string.Join(" | ", doubts); }
            }
            Ok("checks agree with a full search", wrong == 0 && found > 200 && fine > 200, $"{wrong} of 400 differ, {found} problems, {fine} sound\n{example}");
        }
    }
}
