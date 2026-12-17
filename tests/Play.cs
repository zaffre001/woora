// Lanes and events.
using System;
using System.Collections.Generic;
using System.Linq;
using Skel2D.Cli;

namespace Skel2D.Tests
{
    static partial class Tests
    {
        static void PlayTests()
        {
            // a fade that is cut short by another one goes on from where it was
            string three = Bones + ",\"clips\":{\"u\":{\"length\":1,\"tracks\":{\"a.x\":0}},\"v\":{\"length\":1,\"tracks\":{\"a.x\":50}},\"w\":{\"length\":1,\"tracks\":{\"a.x\":-30}}}";
            var s = Make(three); s.Play("u"); s.Play("v", 0.4f); s.Update(0.2f); float half = At(s, "a", 100, 100)[0]; Near("half way through a fade", half, 125, 0.5f);
            s.Play("w", 0.4f); s.Update(0.0001f); Near("a fade cut short does not jump", At(s, "a", 100, 100)[0], half, 0.5f);
            for (int i = 0; i < 30; i++) s.Update(0.02f); Near("and ends at the newest clip", At(s, "a", 100, 100)[0], 70, 0.01f);
            s.Play("u"); s.Play("v", 5); s.Settle(); Near("settling finishes a fade", At(s, "a", 100, 100)[0], 150, 0.01f);
            LaneTests(); EventTests();
        }

        /// <summary>'single quotes' stand for double ones. Clips only: each is name, length and what follows it.</summary>
        static string Clips(params string[] c) => ",\"clips\":{" + string.Join(",", c.Select(x => x.Replace('\'', '"'))) + "}";
        static float X(Skel s) => At(s, "a", 100, 100)[0] - 100;
        static float Y(Skel s) => At(s, "a", 100, 100)[1] - 100;
        static float Bx(Skel s) => At(s, "b", 200, 100)[0] - At(s, "a", 200, 100)[0];
        static float Gap(float[] p, float[] q) => MathF.Sqrt((p[0] - q[0]) * (p[0] - q[0]) + (p[1] - q[1]) * (p[1] - q[1]));
        static void Throws(string what, string says, Action a) { string got = "nothing thrown"; try { a(); } catch (ArgumentException e) { got = e.Message; } Ok(what, got.Contains(says), "got: " + got); }

        static void LaneTests()
        {
            string rig = Bones + ",\"controls\":{\"k\":{\"range\":[-50,50],\"drive\":{\"b.x\":1}}}" + Clips(
                "'low':{'length':1,'tracks':{'a.x':40,'a.y':10,'k':20}}", "'x':{'length':1,'tracks':{'a.x':100}}", "'xk':{'length':1,'tracks':{'a.x':-60,'k':-10}}", "'none':{'length':1,'tracks':{}}",
                "'ramp':{'length':1,'loop':false,'tracks':{'a.x':{'keys':[[0,0],[1,30,'linear']]}}}");

            // a lane covers what its clip has tracks for and nothing else
            var s = Make(rig); s.Play("low"); s.Play("x", lane: 2); s.Update(0.1f); Near("the upper lane covers", X(s), 100, 1e-3f); Near("but only its own channels", Y(s), 10, 1e-3f); Near("and its own controls", Bx(s), 20, 1e-3f);
            Ok("lane 0 is the main one", s.Playing == "low" && s.PlayingOn(0) == "low" && s.PlayingOn(1) == null && s.PlayingOn(2) == "x"); Near("time of lane 0", s.Time, 0.1f, 1e-3f);
            s.Strength(2, 0.25f); s.Update(0); Near("strength: 40 * 0.75 + 100 * 0.25", X(s), 55, 1e-3f); s.Play("xk", lane: 2); s.Update(0); Near("strength stays with the lane", X(s), 40 * 0.75f - 60 * 0.25f, 1e-3f);
            Near("a control by the same rule", Bx(s), 20 * 0.75f - 10 * 0.25f, 1e-3f); s.Strength(2, 7); s.Update(0); Near("strength is kept in 0..1", X(s), -60, 1e-3f); s.Strength(2, float.NaN); s.Update(0); Near("and off for what is no number", X(s), 40, 1e-3f);
            s.Strength(2, 1); s.Play("x", 0, 1); s.Update(0); Near("the highest lane wins", X(s), -60, 1e-3f); s.Strength(2, 0.5f); s.Update(0); Near("lanes go from the bottom up", X(s), 20, 1e-3f);
            s.Set("a.x", 5); s.Update(0); Near("Set goes on top of every lane", X(s), 25, 1e-3f);

            // add
            s = Make(rig); s.Play("low"); s.Play("xk", 0, 3, true); s.Update(0); Near("add", X(s), -20, 1e-3f); Near("add to a control", Bx(s), 10, 1e-3f); s.Strength(3, 0.5f); s.Update(0); Near("add half", X(s), 10, 1e-3f);
            s.Play("x", 0, 2); s.Update(0); Near("add to what covers below it", X(s), 70, 1e-3f); s = Make(rig); s.Play("x", lane: 5); s.Update(0); Near("a lane above an empty one", X(s), 100, 1e-3f);
            s = Make(rig); s.Strength(0, 0.5f); s.Play("low"); s.Update(0); Near("lane 0 has a strength too", X(s), 20, 1e-3f);

            // a fade in the lane: both clips cover a.x, only the old one covers k
            s = Make(rig); s.Play("low"); s.Play("xk", 0, 1); s.Play("x", 0.4f, 1); s.Update(0.2f); Near("half of each", X(s), 20, 0.5f); Near("half of it uncovered", Bx(s), 20 * 0.5f - 10 * 0.5f, 0.2f); Near("the rest is left alone", Y(s), 10, 1e-3f);
            s.Update(0.21f); Near("fully taken over", X(s), 100, 1e-3f); Near("fully uncovered", Bx(s), 20, 1e-3f);
            s = Make(rig); s.Play("low"); s.Play("xk", 0, 1); s.Play("x", 0.4f, 1, true); s.Update(0.2f); Near("from covering to adding: 40 * 0.5 - 60 * 0.5 + 100 * 0.5", X(s), 40, 0.5f); s.Update(0.21f); Near("only adding", X(s), 140, 1e-3f);

            // coming in from nothing and going out to nothing; on lane 0 the first clip is there at once
            s = Make(rig); s.Play("low", 0.4f); s.Update(0); Near("no fade when nothing was playing", X(s), 40, 1e-3f);
            s.Play("x", 0.4f, 1); s.Update(0); Near("an upper lane comes in from nothing", X(s), 40, 1e-3f); s.Update(0.2f); Near("half in", X(s), 70, 0.5f); s.Update(0.21f); Near("in", X(s), 100, 1e-3f);
            s.Stop(1, 0.4f); Ok("a lane that is being stopped plays nothing", s.PlayingOn(1) == null); s.Update(0); Near("stopping starts where it was", X(s), 100, 0.1f); s.Update(0.2f); Near("half out", X(s), 70, 0.5f); s.Stop(1, 5); s.Update(0.21f); Near("out, and a second stop does not start over", X(s), 40, 1e-3f);
            s.Play("x", 0, 1); s.Stop(1); s.Update(0); Near("stop at once", X(s), 40, 1e-3f); s.Stop(7); s.Stop(7, 1); s.Stop(0, 0.4f); s.Update(0.2f); Near("lane 0 fades to the picture", X(s), 20, 1); Ok("nothing is playing", s.Playing == null && s.Time == 0);
            s.Update(0.21f); Near("the original picture", X(s), 0, 1e-4f); s.Play("x"); s.Play("low", 1); s.Stop(); s.Update(0); Near("stop takes the whole lane", X(s), 0, 1e-4f);

            // whatever is started or stopped in the middle of a fade, nothing jumps
            var rnd = new Random(5); s = Make(rig); s.Play("low"); float was = 40, worst = 0; string[] names = { "low", "x", "xk", "none", "ramp" };
            for (int i = 0; i < 20000; i++)
            {
                if (rnd.Next(60) == 0) { int lane = rnd.Next(4); if (rnd.Next(3) == 0) s.Stop(lane, 0.3f + (float)rnd.NextDouble()); else if (lane > 0 || s.Playing != null) s.Play(names[rnd.Next(5)], 0.3f + (float)rnd.NextDouble(), lane, lane == 3 || rnd.Next(4) == 0); }
                s.Update(0.001f * rnd.Next(1, 4)); worst = Math.Max(worst, Math.Abs(X(s) - was)); was = X(s);
            }
            Ok("no jump in 20000 frames of changing minds", worst < 7, $"{worst}px in one frame");

            // clips of each lane run on their own clocks, and one that does not loop holds its end
            s = Make(rig); s.Play("ramp", 0, 1); s.Update(0.25f); s.Update(0.25f); Near("half way", X(s), 15, 0.05f); for (int i = 0; i < 8; i++) s.Update(0.25f); Near("it holds its last pose", X(s), 30, 1e-3f); Ok("and is still there", s.PlayingOn(1) == "ramp");

            // the wind of a lane covers and adds like a channel, at each place at its own time
            string rope = "\"bones\":{\"a\":{\"at\":[100,100]}},\"chains\":{\"c\":{\"parent\":\"a\",\"path\":[[100,100],[100,300]],\"bones\":4,\"spring\":{\"freq\":2,\"wind\":30}}}", wave = "'wind':{'base':BASE,'wave':[[AMP,1,0]]}";
            string Wave(string b, string a) => wave.Replace("BASE", b).Replace("AMP", a); string C(string n, string t) => $"'{n}':{{'length':2,'wind':{{'travel':1.5}},'tracks':{{{t}}}}}";
            string winds = rope + Clips(C("w", Wave("0.4", "1")), C("still", "'wind':0"), C("half", Wave("0.2", "0.5")), C("up", "'wind':0.5"), C("more", Wave("0.9", "1")), C("quiet", "'a.x':0"));
            void Same(string what, Action<Skel> one, Action<Skel> two) { var p = Make(winds); var q = Make(winds); one(p); two(q); p.Settle(); q.Settle(); float off = 0, moves = 0; for (int i = 0; i < 100; i++) { p.Update(0.021f); q.Update(0.021f); var u = At(p, "c_4", 100, 300); var v = At(q, "c_4", 100, 300); off = Math.Max(off, Gap(u, v)); moves = Math.Max(moves, Math.Abs(u[0] - 100)); } Ok(what, off < 0.01f && moves > 5, $"{off}px apart, moves {moves}"); }
            Same("wind at half strength", s => { s.Play("w"); s.Play("still", 0, 1); s.Strength(1, 0.5f); }, s => s.Play("half")); Same("wind that adds", s => { s.Play("w"); s.Play("up", 0, 1, true); }, s => s.Play("more"));
            Same("wind that covers", s => { s.Play("up"); s.Play("more", 0, 2); }, s => s.Play("more")); Same("a clip without wind lets it through", s => { s.Play("more"); s.Play("quiet", 0, 1); }, s => s.Play("more"));

            // settling: fades end, lane 0 goes to its time, the others keep theirs and the springs know their rhythm
            string sway = rope + Clips("'p':{'length':2,'tracks':{'a.rot':{'wave':[[20,1,0]]}}}", "'q':{'length':3,'tracks':{'a.x':{'wave':[[30,1,0.3]]}}}", "'lin':{'length':4,'loop':false,'tracks':{'a.y':{'keys':[[0,0,'linear'],[4,40]]}}}");
            s = Make(sway); s.Play("p"); s.Play("q", 2, 1); s.Play("lin", 0, 2); for (int i = 0; i < 12; i++) s.Update(0.1f); s.Settle(0.5f); Near("lane 0 goes there", s.Time, 0.5f, 1e-6f);
            Near("lane 1 stays where it was, its fade done", X(s), 30 * MathF.Sin(2 * MathF.PI * (1.2f / 3 + 0.3f)), 0.05f); Near("so does one that does not loop", Y(s), 12, 0.02f);
            s.Stop(2); s.Settle(0.5f); var p0 = At(s, "c_4", 100, 300); float far = 0; for (int i = 0; i < 180; i++) { s.Update(1 / 30f); far = Math.Max(far, Gap(p0, At(s, "c_4", 100, 300))); } Near("two lanes close after their common time", Gap(p0, At(s, "c_4", 100, 300)), 0, 0.05f); Ok("having swung about", far > 30);
            s = Make(sway); s.Play("q", 0, 1); s.Settle(); p0 = At(s, "c_4", 100, 300); for (int i = 0; i < 90; i++) s.Update(1 / 30f); Near("a rhythm without lane 0", Gap(p0, At(s, "c_4", 100, 300)), 0, 0.05f); s.Stop(1, 3); s.Settle(); Near("settling finishes a stop", X(s), 0, 1e-4f);

            // frames do not allocate
            s = Make(rig); s.Play("low"); s.Play("xk", 0, 1); s.Play("x", 60, 1); s.Play("ramp", 0, 2, true); s.Update(0.25f); long bytes = GC.GetAllocatedBytesForCurrentThread(); for (int i = 0; i < 500; i++) s.Update(0.03f); Ok("no memory is taken per frame", GC.GetAllocatedBytesForCurrentThread() == bytes, $"{GC.GetAllocatedBytesForCurrentThread() - bytes} bytes");

            Throws("lane too high", "lane must be 0..15, got 16", () => s.Play("x", 0, 16)); Throws("lane too low", "lane must be 0..15, got -1", () => s.Stop(-1)); Throws("strength lane", "got 99", () => s.Strength(99, 1)); Throws("playing lane", "got 16", () => s.PlayingOn(16)); Throws("clip name", "did you mean \"ramp\"", () => s.Play("rmp", 0, 1));
        }

        static void EventTests()
        {
            string rig = Bones + Clips("'walk':{'length':1,'tracks':{'a.x':{'keys':[[0,0],[0.5,50]]}},'events':{'step':[0.3,0.7],'start':[0],'hit':[[0.4,12],[0.7,'heavy']]}}", "'wave':{'length':0.7,'events':{'w':[0.1,0.5]}}", "'tick':{'length':0.05,'events':{'t':[0.02]}}",
                "'once':{'length':0.5,'loop':false,'events':{'a':[0],'m':[0.1,0.2],'z':[0.5]}}", "'calm':{'length':1}");
            List<string> Log(Skel s) { var l = new List<string>(); s.Event += e => l.Add($"{e.Lane}{e.Name}{e.Time:0.###}"); s.Ended += (c, lane) => l.Add($"{lane}END {c}"); return l; }
            void Is(string what, List<string> got, string want) { Ok(what, string.Join(" ", got) == want, $"got {string.Join(" ", got)}"); got.Clear(); }

            // at any frame rate the same events come in the same order, and that is the order of time; of one moment, the lower lane first
            var due = new List<(float at, int lane, string what)>(); float span = 5.03f;
            void Add(int lane, float L, string n, params float[] at) { foreach (float t in at) for (int k = 0; t + k * L < span; k++) due.Add((MathF.Round((t + k * L) * 1000), lane, $"{lane}{n}{t:0.###}")); }
            Add(0, 1, "start", 0); Add(0, 1, "step", 0.3f); Add(0, 1, "hit", 0.4f); Add(0, 1, "step", 0.7f); Add(0, 1, "hit", 0.7f); Add(1, 0.7f, "w", 0.1f, 0.5f); Add(2, 0.05f, "t", 0.02f); string all = string.Join(" ", due.OrderBy(d => d.at).ThenBy(d => d.lane).Select(d => d.what));
            foreach (float fps in new[] { 4, 7.3f, 24, 30, 60, 120, 144, 240, 1000 })
            {
                var r = Make(rig); var got = Log(r); r.Play("walk"); r.Play("wave", 0, 1); r.Play("tick", 0, 2); float left = span; for (; left > 1e-5f; left -= 1 / fps) r.Update(Math.Min(left, 1 / fps)); Is($"events at {fps} fps", got, all);
            }
            var rnd = new Random(3); var s = Make(rig); var log = Log(s); s.Play("walk"); s.Play("wave", 0, 1); s.Play("tick", 0, 2); for (float left = span; left > 1e-5f;) { float dt = Math.Min(left, 0.2f * (float)(rnd.NextDouble() * rnd.NextDouble())); s.Update(dt); left -= dt; } Is("events at uneven frames", log, all);

            // what comes along, when they come, and that the pose is ready
            s = Make(rig); s.Play("walk"); SkelEvent last = default; float pose = -1; s.Event += e => { last = e; pose = X(s); }; s.Update(0.25f); s.Update(0.15f); Ok("a number", last.Name == "hit" && last.Number == 12 && last.Text == null && last.Clip == "walk" && last.Lane == 0); Near("its time", last.Time, 0.4f, 1e-6f); Near("the pose is of now", pose, X(s), 0); Ok("and has moved", pose > 30);
            s.Update(0.25f); s.Update(0.05f); Ok("a text", last.Text == "heavy" && last.Number == 0);
            s = Make(rig); log = Log(s); s.Play("walk"); Is("Play itself tells nothing", log, ""); s.Update(0); Is("time 0 comes with the first Update", log, "0start0"); s.Update(0); s.Update(0.001f); Is("once", log, "");
            s = Make(rig); log = Log(s); s.Play("walk"); s.Update(2); Is("a long frame is cut like the rest of Update", log, "0start0");

            // the end of a clip that does not loop
            s = Make(rig); log = Log(s); s.Play("once", 0, 1); for (int i = 0; i < 20; i++) s.Update(0.06f); Is("the end is told once, after what is at the end", log, "1a0 1m0.1 1m0.2 1z0.5 1END once");
            s.Play("once"); for (int i = 0; i < 4; i++) s.Update(0.05f); log.Clear(); s.Play("calm", 1); for (int i = 0; i < 20; i++) s.Update(0.05f); Is("a clip that fades out says nothing more", log, "");
            s.Play("once", 0, 1); s.Update(0.05f); log.Clear(); s.Stop(1, 2); for (int i = 0; i < 20; i++) s.Update(0.05f); Is("nor does one being stopped", log, "");
            s.Strength(1, 0); s.Play("once", 0, 1); for (int i = 0; i < 4; i++) s.Update(0.051f); Is("nor a lane without strength", log, ""); s.Strength(1, 0.01f); for (int i = 0; i < 8; i++) s.Update(0.051f); Is("what it missed is not told later", log, "1z0.5 1END once");
            s = Make(rig); log = Log(s); s.Play("calm"); s.Play("once", 0.3f); s.Update(0.15f); Is("one that comes in does", log, "0a0 0m0.1");

            // settling tells nothing; what is written at the very moment is still to come, and upper lanes go on as if nothing had happened
            s = Make(rig); log = Log(s); s.Play("walk"); s.Play("wave", 0, 1); s.Update(0.2f); log.Clear(); s.Settle(0.5f); Is("no events from settling", log, ""); s.Update(0.1f); Is("nor what lies before it", log, ""); s.Update(0.15f); Is("only what comes after", log, "0step0.7 0hit0.7"); s.Update(0.1f); Is("the other lane keeps its place", log, "1w0.5");
            s.Settle(0.7f); Is("settling onto an event", log, ""); s.Update(0); Is("leaves it to the next Update", log, "0step0.7 0hit0.7"); s.Settle(); s.Update(0.01f); Is("and the start", log, "0start0"); s.Settle(7.9f); for (int i = 0; i < 3; i++) s.Update(0.1f); Is("far ahead", log.Where(l => l[0] == '0').ToList(), "0start0");
            s = Make(rig); log = Log(s); s.Play("once"); s.Settle(3); s.Update(0.1f); Is("settled past the end", log, ""); s.Settle(0.45f); s.Update(0.1f); Is("settled before it", log, "0z0.5 0END once");

            // listeners may do anything
            s = Make(rig); log = Log(s); s.Event += e => { if (e.Name == "m") s.Play("walk"); }; s.Play("once"); s.Update(0.25f); Is("the clip that is replaced says no more", log, "0a0 0m0.1"); s.Update(0.01f); Is("the new one begins at the next Update", log, "0start0");
            s = Make(rig); log = Log(s); s.Ended += (c, lane) => s.Play("once", 0.1f, lane); s.Play("once", 0, 1); for (int i = 0; i < 24; i++) s.Update(0.05f); Is("one after another", log, "1a0 1m0.1 1m0.2 1z0.5 1END once 1a0 1m0.1 1m0.2 1z0.5 1END once 1a0 1m0.1 1m0.2");
            s = Make(rig); log = Log(s); s.Event += e => { s.Stop(); s.Set("a.x", 3); s.ClearSet(); s.ResetPhysics(); s.Strength(2, 0.5f); }; s.Play("once"); s.Play("tick", 0, 1); s.Update(0.11f); Is("stopping one lane leaves the other", log, "0a0 1t0.02 1t0.02");
            s = Make(rig); log = Log(s); s.Event += e => { if (e.Name == "a") s.Settle(0.3f); }; s.Play("once"); s.Update(0.25f); Is("settling", log, "0a0"); s.Update(0.25f); Is("and on from there", log, "0z0.5 0END once");
            s = Make(rig); log = Log(s); s.Event += e => { if (e.Name == "a") s.Update(0.12f); }; s.Play("once"); s.Update(0.05f); Is("an Update inside", log, "0a0 0m0.1");
            s = Make(rig); log = Log(s); bool threw = false; s.Event += e => { if (e.Name == "a") throw new InvalidOperationException(); }; s.Play("once"); try { s.Update(0.15f); } catch (InvalidOperationException) { threw = true; } s.Update(0); Ok("a listener's error gets out", threw); Is("and the rest comes with the next Update", log, "0a0 0m0.1");

            s = Make(rig); int count = 0; s.Event += e => count++; s.Play("walk"); s.Play("wave", 0, 1); s.Play("tick", 0, 2); for (int i = 0; i < 20; i++) s.Update(0.25f); long bytes = GC.GetAllocatedBytesForCurrentThread(); for (int i = 0; i < 100; i++) s.Update(0.25f); Ok("telling takes no memory", GC.GetAllocatedBytesForCurrentThread() == bytes && count > 700, $"{GC.GetAllocatedBytesForCurrentThread() - bytes} bytes, {count} events");

            // what trace lists: each event of one pass once, also those of other lanes
            s = Make(rig); s.Play("walk"); s.Play("wave", 0, 1); s.Settle(); var heard = Program.Hear(s, s.Rig.Clips["walk"]); for (int i = 0; i < 60; i++) s.Update(1 / 60f); Ok("one pass", heard.Count == 8, $"{heard.Count}"); // 5, and at 0.1, 0.5 and 0.8
            s = Make(rig); s.Play("once"); s.Settle(); heard = Program.Hear(s, s.Rig.Clips["once"]); for (int i = 0; i < 30; i++) s.Update(1 / 60f); Ok("with both ends if it does not loop", heard.Count == 4, $"{heard.Count}");

            // messages
            void Bad(string what, string events, string path, string says, string rest = "'length':1") => Error(what, Bones + Clips("'c':{" + rest + ",'events':" + events + "}"), "clips.c.events" + path, says.Replace('\'', '"'));
            Bad("event name with a dot", "{'a.b':[0.1]}", ".a.b", "must not be empty or contain a dot"); Bad("event without a name", "{'':[0.1]}", ".", "must not be empty"); Bad("not a list", "{'e':0.3}", ".e", "expected a list of times"); Bad("no list", "{'e':null}", ".e", "write [0.4]"); Bad("no times", "{'e':[]}", ".e", "has no times");
            Bad("late", "{'e':[0.2,1.5]}", ".e[1]", "use 0..1"); Bad("early", "{'e':[[-1,2]]}", ".e[0][0]", "out of range"); Bad("backwards", "{'e':[0.5,[0.4,1]]}", ".e[1]", "must increase"); Bad("twice", "{'e':[0.5,0.5]}", ".e[1]", "must increase");
            Bad("pair not wrapped", "{'e':[0.4,'heavy']}", ".e[1]", "[[0.4, 12], [0.9, 'heavy']]"); Bad("time missing", "{'e':[['heavy',1]]}", ".e[0]", "expected a time"); Bad("too much", "{'e':[[0.1,1,2]]}", ".e[0]", "expected a time"); Bad("empty item", "{'e':[null]}", ".e[0]", "expected a time"); Bad("bad value", "{'e':[[0.1,true]]}", ".e[0][1]", "a number or a text"); Bad("no value", "{'e':[[0.1,null]]}", ".e[0][1]", "a number or a text");
            Bad("end of a loop", "{'e':[1]}", ".e[0]", "same moment as its start"); Ok("end of a clip that does not loop", Load(Bones + Clips("'c':{'length':1,'loop':false,'events':{'e':[1]}}")).Ok); Bad("events as a list", "[0.1]", "", "expected an object"); Bad("name twice", "{'e':[0.1],'e':[0.2]}", "", "appears twice"); Bad("hardly a loop", "{'e':[0]}", "", "too short for events", "'length':0.001");
            Error("misspelled", Bones + Clips("'c':{'length':1,'event':{}}"), "clips.c", "unknown key \"event\"");
        }
    }
}
