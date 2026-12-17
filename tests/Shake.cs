using System;
using System.Linq;
using Skel2D.Cli;

namespace Skel2D.Tests
{
    static partial class Tests
    {
        static void ShakeTests()
        {
            string J(string s) => s.Replace('\'', '"');
            var step = Program.Impulses[0]; var hop = Program.Impulses[1]; var tilt = Program.Impulses[2];
            foreach (var p in new[] { hop, tilt }) { var e = p.At(1); Near($"{p.Name} ends where it began", Math.Abs(e.x) + Math.Abs(e.y) + Math.Abs(e.turn), 0, 1e-5f); }
            Near("a step goes on", step.At(1).x, 0.1f, 1e-6f); Ok("a hop goes up", hop.At(0.5f).y < -0.09f);

            // two ropes of 100 px, down and to the right, at 2 Hz
            string Two(string spring, string rest = "") => J("'bones':{'a':{'at':[200,100]}},'chains':{'d':{'parent':'a','path':[[200,100],[200,200]],'bones':2,'spring':{" + spring + "}},'r':{'parent':'a','path':[[200,100],[300,100]],'bones':2,'spring':{" + spring + "}}}" + rest);
            Func<Skel> Still(string body, string clip = null) => () => { var q = Make(body); if (clip != null) q.Play(clip); q.Settle(); return q; };
            const string Ring = "'freq':2,'soft':1,'hang':0";
            var c = Program.Shake(Still(Two(Ring + ",'damping':0.1")), step); var d = c[0];
            Ok("a step swings what hangs, not what lies along it", d.Lag > 15 && d.Lag < 60 && c[1].Lag < 0.1f, $"{d.Lag} {c[1].Lag}");
            Near("no stretch unless asked", d.Long - d.Short, 0, 1e-5f); Ok("it passes its place four times a second", d.Settle > 1 && Math.Abs(d.Swings - 4 * d.Settle.Value) <= 1.5f, $"{d.Swings} in {d.Settle}s");
            var firm = Program.Shake(Still(Two(Ring + ",'damping':1")), step)[0]; Ok("more damping rests sooner, and hardly swings back", firm.Settle < d.Settle / 2 && firm.Swings <= 1, $"{firm.Swings} in {firm.Settle}s"); Ok("the peak is near the end of the step", firm.PeakAt > 0.05f && firm.PeakAt < 0.4f, $"{firm.PeakAt}");
            Ok("what never rests has no time", Program.Shake(Still(Two(Ring + ",'damping':0")), step)[0].Settle == null);
            c = Program.Shake(Still(Two(Ring + ",'damping':0.3,'stretch':1")), hop); Ok("a hop stretches what hangs and swings what lies", c[0].Long > 0.05f && c[0].Short < -0.02f && c[1].Lag > 5, $"{c[0].Short} {c[0].Long} {c[1].Lag}");
            c = Program.Shake(Still(Two("'freq':12,'damping':1,'soft':1,'hang':1,'swing':0")), tilt); Near("a tilt leaves stiff hanging hair pointing down", c[0].Lag, 200 * MathF.Sin(7.5f * MathF.PI / 180), 1); Near("and it rests with the figure", c[0].Settle.Value, 0, 0.1f);
            // a clip of its own does not count as swinging
            string sway = ",'clips':{'i':{'length':1,'tracks':{'a.rot':{'wave':[[20,1,0]]}}}}"; c = Program.Shake(Still(Two(Ring + ",'damping':0.5", sway), "i"), step); Ok("settles back into the clip", c[0].Settle < 1.5f, $"{c[0].Settle}");

            var at = Program.Moments(c, 6); Ok("moments go forward from rest", at[0] == 0 && Enumerable.Range(1, 5).All(i => at[i] > at[i - 1]), string.Join(" ", at)); Ok("one picture is the peak", Program.Moments(c, 1)[0] is int top && at.Contains(top)); Ok("two pictures: rest and peak", Program.Moments(c, 2)[0] == 0 && Program.Moments(c, 2)[1] == Program.Moments(c, 1)[0]);

            var rig = Load(Two(Ring, J(",'ik':{'k':{'bones':['a'],'target':'t'}}")).Replace("\"a\":{\"at\":[200,100]}", "\"a\":{\"at\":[200,100]},\"t\":{\"at\":[200,50]}")); Ok("range rig", rig.Ok, string.Join(" | ", rig.Issues));
            foreach (var (n, lo, hi) in new[] { ("gravity", -1f, 1f), ("d.mix", -1, 0), ("d.freq", -1, 1), ("d.wind", -1, 1), ("d.damping", -0.3f, 0.3f), ("d.rot", -10, 10), ("d_1.rot", -10, 10), ("k.mix", -1, 0), ("a.sx", -0.1f, 0.1f), ("a.x", -10, 10) }) Ok("range of " + n, Program.Span(rig, n) == (lo, hi), $"{Program.Span(rig, n)}");

            // a view that turns: a point right of the middle goes below it
            var s = Make(Bones + "," + Layer.Replace("[100,100]", "[300,150]")); s.Update(0); var pic = new Raster(s.Rig, i => Img).Draw(s, new View { W = 400, H = 400, Scale = 1, Turn = MathF.PI / 2 }, null);
            Ok("a turned view", pic.Px[4 * (350 * 400 + 200) + 3] > 100 && pic.Px[4 * (200 * 400 + 350) + 3] == 0);
        }
    }
}
