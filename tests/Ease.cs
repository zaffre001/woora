// Easings, and tracks that play their keys several times or on several targets.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Woora.Tests
{
    static partial class Tests
    {
        static string Moves(string tracks, string length = "4", bool loop = true) => Bones + Clips("'i':{'length':" + length + (loop ? "" : ",'loop':false") + ",'tracks':{" + tracks + "}}");
        static Track One(string track, string length = "4", bool loop = true)
        {
            var r = Load(Moves("'a.x':" + track, length, loop)); if (!r.Ok) throw new Exception(string.Join("\n", r.Issues)); return r.Clips["i"].Tracks[0];
        }

        static void EaseTests()
        {
            // the formulas as everybody writes them (easings.net), in double
            const double c1 = 1.70158, c2 = c1 * 1.525, c4 = 2 * Math.PI / 3, c5 = 2 * Math.PI / 4.5; double P(double x, double n) => Math.Pow(x, n);
            double Bounce(double x) => x < 1 / 2.75 ? 7.5625 * x * x : x < 2 / 2.75 ? 7.5625 * P(x - 1.5 / 2.75, 2) + 0.75 : x < 2.5 / 2.75 ? 7.5625 * P(x - 2.25 / 2.75, 2) + 0.9375 : 7.5625 * P(x - 2.625 / 2.75, 2) + 0.984375;
            var known = new Dictionary<string, Func<double, double>>
            {
                ["inSine"] = x => 1 - Math.Cos(x * Math.PI / 2), ["outSine"] = x => Math.Sin(x * Math.PI / 2), ["inOutSine"] = x => -(Math.Cos(Math.PI * x) - 1) / 2,
                ["inExpo"] = x => P(2, 10 * x - 10), ["outExpo"] = x => 1 - P(2, -10 * x), ["inOutExpo"] = x => x < 0.5 ? P(2, 20 * x - 10) / 2 : (2 - P(2, -20 * x + 10)) / 2,
                ["inCirc"] = x => 1 - Math.Sqrt(1 - x * x), ["outCirc"] = x => Math.Sqrt(1 - P(x - 1, 2)), ["inOutCirc"] = x => x < 0.5 ? (1 - Math.Sqrt(1 - P(2 * x, 2))) / 2 : (Math.Sqrt(1 - P(-2 * x + 2, 2)) + 1) / 2,
                ["inBack"] = x => (c1 + 1) * x * x * x - c1 * x * x, ["outBack"] = x => 1 + (c1 + 1) * P(x - 1, 3) + c1 * P(x - 1, 2), ["inOutBack"] = x => x < 0.5 ? P(2 * x, 2) * ((c2 + 1) * 2 * x - c2) / 2 : (P(2 * x - 2, 2) * ((c2 + 1) * (x * 2 - 2) + c2) + 2) / 2,
                ["inElastic"] = x => -P(2, 10 * x - 10) * Math.Sin((x * 10 - 10.75) * c4), ["outElastic"] = x => P(2, -10 * x) * Math.Sin((x * 10 - 0.75) * c4) + 1,
                ["inOutElastic"] = x => x < 0.5 ? -(P(2, 20 * x - 10) * Math.Sin((20 * x - 11.125) * c5)) / 2 : P(2, -20 * x + 10) * Math.Sin((20 * x - 11.125) * c5) / 2 + 1,
                ["inBounce"] = x => 1 - Bounce(1 - x), ["outBounce"] = Bounce, ["inOutBounce"] = x => x < 0.5 ? (1 - Bounce(1 - 2 * x)) / 2 : (1 + Bounce(2 * x - 1)) / 2,
            };
            foreach (var (name, n) in new[] { ("Quad", 2), ("Cubic", 3), ("Quart", 4), ("Quint", 5) }) { known["in" + name] = x => P(x, n); known["out" + name] = x => 1 - P(1 - x, n); known["inOut" + name] = x => x < 0.5 ? P(2, n - 1) * P(x, n) : 1 - P(-2 * x + 2, n) / 2; }
            Ok("every easing has a name", Easing.Names.Count() == known.Count + 3 && known.Keys.All(Easing.Names.Contains), string.Join(" ", Easing.Names));
            foreach (var (name, f) in known)
            {
                var e = Easing.Find(name); float off = 0, step = 0, was = 0, turn = 0; var back = e.Reverse();
                for (int i = 1; i < 2000; i++) { float u = i / 2000f, v = e.At(u); off = Math.Max(off, (float)Math.Abs(v - f(u))); step = Math.Max(step, Math.Abs(v - was)); was = v; turn = Math.Max(turn, Math.Abs(back.At(u) - 1 + e.At(1 - u))); }
                Near(name + " is the usual curve", off, 0, name.Contains("Expo") || name.Contains("Elastic") ? 0.0011f : 2e-6f); Ok(name + " has no jump", Math.Max(step, Math.Abs(1 - was)) < (name.Contains("Circ") ? 0.05f : 0.012f), $"{step}");
                Ok(name + " meets both ends", e.At(0) == 0 && e.At(1) == 1 && e.At(-1) == 0 && e.At(2) == 1 && e.At(float.NaN) == 0); Ok(name + " leaves and arrives there", Math.Abs(e.At(1e-6f)) < 2e-3f && Math.Abs(1 - e.At(1 - 1e-6f)) < 2e-3f, $"{e.At(1e-6f)} {e.At(1 - 1e-6f)}"); Near(name + " backwards", turn, 0, 1e-5f);
            }

            // with parameters
            Easing With(string ease) => One("{'keys':[[0,0," + ease + "],[1,1]]}").KeyCurve[0];
            float Top(Easing e) => Enumerable.Range(0, 1001).Max(i => e.At(i / 1000f)); bool Same(Easing p, Easing q) => Enumerable.Range(0, 101).All(i => p.At(i / 100f) == q.At(i / 100f));
            Near("back goes 10% past", Top(Easing.Find("outBack")), 1.1f, 1e-3f); Near("no overshoot is a cubic", With("{'outBack':{'overshoot':0}}").At(0.3f), 1 - 0.343f, 1e-5f); Ok("more overshoot", Top(With("{'outBack':{'overshoot':4}}")) > 1.35f);
            Ok("left out parameters are the usual ones", Same(With("{'inOutBack':{}}"), Easing.Find("inOutBack")) && Same(With("{'inOutElastic':{'amplitude':1}}"), Easing.Find("inOutElastic")) && Same(With("{'outElastic':{'period':0.3}}"), Easing.Find("outElastic")));
            foreach (var (a, p) in new[] { (1f, 0.5f), (2f, 0.3f), (3f, 0.8f) }) // Penner's formula
            {
                var e = With($"{{'outElastic':{{'amplitude':{a},'period':{p}}}}}"); double s0 = p / (2 * Math.PI) * Math.Asin(1 / a); float off = 0; for (int i = 1; i < 500; i++) { double x = i / 500.0; off = Math.Max(off, (float)Math.Abs(e.At((float)x) - (a * P(2, -10 * x) * Math.Sin((x - s0) * 2 * Math.PI / p) + 1))); }
                Near($"elastic {a} {p}", off, 0, 0.0011f * a); Ok("its ends", e.At(0) == 0 && e.At(1) == 1 && Math.Abs(e.At(1e-5f)) < 0.01f);
            }
            // CSS: x(s) and y(s) of the curve itself are the answer
            foreach (var q in new[] { new[] { 0.2f, 0, 0, 1 }, new[] { 0.25f, 0.1f, 0.25f, 1 }, new[] { 0.68f, -0.6f, 0.32f, 1.6f }, new[] { 0f, 1, 1, 0 }, new[] { 1f, 0, 0, 1 }, new[] { 0f, 0, 0, 0 }, new[] { 1f, 1, 1, 1 } })
            {
                string text = string.Join(",", q.Select(v => v.ToString(System.Globalization.CultureInfo.InvariantCulture))); var e = With("{'bezier':[" + text + "]}"); float off = 0, turn = 0, step = 0, was = 0; var back = e.Reverse();
                for (int i = 1; i < 400; i++)
                {
                    double t = i / 400.0, r = 1 - t; double C(float m, float n) => 3 * r * r * t * m + 3 * r * t * t * n + t * t * t; double dx = 3 * r * r * q[0] + 6 * r * t * (q[2] - q[0]) + 3 * t * t * (1 - q[2]);
                    if (dx > 0.01) off = Math.Max(off, (float)Math.Abs(e.At((float)C(q[0], q[2])) - C(q[1], q[3]))); turn = Math.Max(turn, Math.Abs(back.At((float)t) - 1 + e.At((float)r)));
                }
                for (int i = 1; i <= 20000; i++) { float v = e.At(i / 20000f); step = Math.Max(step, Math.Abs(v - was)); was = v; }
                Near($"bezier {text}", off, 0, 1e-4f); Near($"bezier {text} backwards", turn, 0, text == "1,0,0,1" ? 0.02f : 1e-3f); Ok($"bezier {text} has no jump", step < 0.06f && e.At(0) == 0 && e.At(1) == 1, $"{step}");
            }

            // a key's word rules the way to the next key, the last one's the way back to the first; a track can have a usual one
            var tr = One("{'keys':[[0,10,'inQuad'],[1,20,'outQuad'],[2,-20,{'bezier':[0.2,0,0,1]}],[3,0.3,'outBack']]}"); float At4(float t) => tr.Eval(t, 4, true);
            Ok("keys are met exactly", At4(0) == 10 && At4(1) == 20 && At4(2) == -20 && At4(3) == 0.3f && At4(4) == 10 && At4(7) == 0.3f); Near("in", At4(0.5f), 12.5f, 1e-4f); Near("out", At4(1.5f), -10, 1e-4f); Near("the way back", At4(3.5f), 0.3f + 9.7f * Easing.Find("outBack").At(0.5f), 1e-4f);
            float worst = 0; for (int i = 0; i < 8000; i++) worst = Math.Max(worst, Math.Abs(At4((i + 1) / 2000f) - At4(i / 2000f))); Ok("no jump anywhere in the loop", worst < 0.2f, $"{worst}");
            tr = One("{'ease':'inCubic','keys':[[0,0],[1,1],[2,0,'linear'],[3,1,'smooth']]}"); Ok("the usual one of a track", tr.KeyEase.SequenceEqual(new byte[] { 3, 3, 1, 0 })); Near("it counts", At4(0.5f), 0.125f, 1e-6f); Near("unless a key has its own", At4(2.5f), 0.5f, 1e-6f);
            tr = One("{'ease':'step','keys':[[0,0],[1,1]]}"); Ok("the old words work there too", At4(0.9f) == 0 && At4(1) == 1 && At4(3.9f) == 1);
            Near("with a base and a wave", One("{'base':5,'delay':1,'wave':[[2,1,0.25]],'ease':'linear','keys':[[0,0],[2,4],[4,0]]}").Eval(2, 4, true), 5 + 2 * MathF.Cos(MathF.PI / 2) + 2, 1e-4f);

            RepeatTests(); StaggerTests();
            // fades
            string two = Moves("'a.x':0").TrimEnd('}') + "}},\"v\":{\"length\":1,\"tracks\":{\"a.x\":100}}}"; float Half(string ease, float t = 0.2f) { var f = Make(two); f.Play("i"); f.Update(0.1f); f.Play("v", 0.4f, ease: ease); f.Update(t / 2); f.Update(t / 2); return X(f); }
            Near("a fade as ever", Half(null), 50, 1); Near("smooth is the usual one", Half("smooth", 0.1f), Half(null, 0.1f), 0); Near("linear", Half("linear", 0.1f), 25, 1); Near("outCubic", Half("outCubic"), 87.5f, 1); Near("a fade does not go past", Half("outBack", 0.3f), 100, 1e-3f); Near("step waits", Half("step", 0.39f), 0, 1e-3f); Near("and is there", Half("step", 0.42f), 100, 1e-3f);
            var g = Make(two); g.Play("v", 0, 1); g.Stop(1, 0.4f, "inCubic"); g.Update(0.2f); Near("a stop too", X(g), 87.5f, 1); Throws("no such ease", "did you mean \"outBack\"", () => g.Play("v", 1, ease: "outBak"));

            g = Make(Moves("'a.x, a.y, b.x':{'stagger':0.1,'repeat':3,'yoyo':true,'pause':0.1,'ease':'outElastic','keys':[[0,0],[0.5,9,{'bezier':[0.2,0,0,1]}],[1,3]]},'wind':{'ease':'inOutBack','keys':[[0,0],[2,1]]}")); g.Play("i"); g.Settle(); g.Play("i", 60, ease: "outBounce"); g.Update(0.1f);
            long bytes = GC.GetAllocatedBytesForCurrentThread(); for (int i = 0; i < 500; i++) g.Update(0.03f); Near("easing allocates nothing", GC.GetAllocatedBytesForCurrentThread() - bytes, 0, 0);
            g = Make(Moves("'a.x':{'repeat':3,'yoyo':true,'ease':'outElastic','keys':[[0,0],[1,9]]}")); g.Play("i"); for (int i = 0; i < 50; i++) g.Update(1 / 50f); var h = Make(Moves("'a.x':{'repeat':3,'yoyo':true,'ease':'outElastic','keys':[[0,0],[1,9]]}")); h.Play("i"); h.Settle(1); h.Update(0); Near("the same by playing and by seeking", X(g), X(h), 0.01f);

            // the example of the specification
            var spec = Load(Moves("'a.rot':{'keys':[[0,0],[0.4,30,'outBack'],[1,10,{'bezier':[0.2,0,0,1]}],[1.5,0]],'ease':'inOutSine','repeat':2,'yoyo':true,'pause':0.2},'a.x, a.y, b.rot':{'stagger':0.1,'keys':[[0,0],[0.3,12,{'outElastic':{'amplitude':1.2,'period':0.4}}],[1.1,0]]}")); Ok("the example of the specification", spec.Issues.Count == 0, string.Join(" | ", spec.Issues));

            // messages
            void Bad(string what, string track, string at, string says) => Error("ease: " + what, Moves("'a.x':" + track), "clips.i.tracks.a.x" + at, says);
            Bad("misspelled", "{'keys':[[0,0,'outBak'],[1,1]]}", ".keys[0][2]", "did you mean \"outBack\""); Bad("other spelling", "{'keys':[[0,0,'easeOutBack'],[1,1]]}", ".keys[0][2]", "did you mean \"outBack\""); Bad("nothing like it", "{'ease':'wobblywobbly','keys':[[0,0],[1,1]]}", ".ease", "in, out or inOut with Sine, Quad");
            Bad("no text", "{'keys':[[0,0,3],[1,1]]}", ".keys[0][2]", "expected text"); Bad("bare bezier", "{'ease':'bezier','keys':[[0,0],[1,1]]}", ".ease", "[0.2, 0, 0, 1]"); Bad("short bezier", "{'ease':{'bezier':[0,1]},'keys':[[0,0],[1,1]]}", ".ease.bezier", "[x1, y1, x2, y2]"); Bad("bezier back in time", "{'ease':{'bezier':[0,1,1.2,1]},'keys':[[0,0],[1,1]]}", ".ease.bezier", "0..1");
            Bad("unknown parameter", "{'ease':{'outBack':{'overshot':3}},'keys':[[0,0],[1,1]]}", ".ease.outBack", "unknown key \"overshot\""); Bad("bare parameter", "{'ease':{'outBack':3},'keys':[[0,0],[1,1]]}", ".ease.outBack", "expected an object"); Bad("small amplitude", "{'ease':{'outElastic':{'amplitude':0.5}},'keys':[[0,0],[1,1]]}", ".ease.outElastic.amplitude", "use 1..100");
            Bad("nothing to set", "{'ease':{'outQuad':{'overshoot':3}},'keys':[[0,0],[1,1]]}", ".ease.outQuad", "no parameters"); Bad("two at once", "{'ease':{'outBack':{},'inBack':{}},'keys':[[0,0],[1,1]]}", ".ease", "one ease"); Bad("unknown with parameters", "{'ease':{'outBackk':{}},'keys':[[0,0],[1,1]]}", ".ease.outBackk", "did you mean \"outBack\"");
            Bad("no keys", "{'ease':'outBack','wave':[[1,1,0]]}", ".ease", "has none"); Bad("loop jump", "{'ease':'outBack','keys':[[0,0],[4,3]]}", ".keys", "leave out the last key");
        }

        static void RepeatTests()
        {
            // the value is that of the keys at a time that runs to and fro
            foreach (bool yoyo in new[] { false, true }) foreach (float pause in new[] { 0, 0.15f }) foreach (int n in new[] { 1, 2, 3, 4 })
                    {
                        if (yoyo && n == 1) continue;
                        string keys = "'ease':'outBack','keys':[[0.2,1],[0.5,4,'inQuad'],[0.9,-3,{'bezier':[0.2,0,0,1]}],[1.1," + (yoyo ? "6" : "1") + "]]"; var once = One("{" + keys + "}", "6", false); var many = One("{'repeat':" + n + ",'yoyo':" + (yoyo ? "true" : "false") + (n > 1 ? ",'pause':" + pause.ToString(System.Globalization.CultureInfo.InvariantCulture) : "") + "," + keys + "}", "6", false);
                        float off = 0, p = n > 1 ? pause : 0; for (int i = 0; i < 3000; i++)
                        {
                            float t = i / 500f, x = Math.Max(0, t - 0.2f); int k = Math.Min(n - 1, (int)(x / (0.9f + p))); x = Math.Min(0.9f, x - k * (0.9f + p)); if (yoyo && k % 2 == 1) x = 0.9f - x;
                            off = Math.Max(off, Math.Abs(many.Eval(t, 6, false) - once.Eval(0.2f + x, 6, false)));
                        }
                        Near($"{n} plays, yoyo {yoyo}, pause {pause}", off, 0, 2e-3f); Ok("it ends where it should", many.Eval(6, 6, false) == (!yoyo ? 1 : n % 2 == 0 ? 1 : 6));
                    }

            // loops close, whether the plays fill the clip or leave time; rounding does not open them
            foreach (var (track, length) in new[] { ("{'repeat':4,'yoyo':true,'ease':'outElastic','keys':[[0,0],[1,10]]}", 4f), ("{'repeat':3,'yoyo':true,'ease':'inOutBack','keys':[[0,0],[1,10]]}", 4f), ("{'repeat':3,'keys':[[0,2],[0.1,10],[0.4,2]]}", 1.2f), ("{'repeat':7,'ease':'outBounce','keys':[[0,0],[0.05,9],[0.1,0]]}", 0.7f), ("{'repeat':2,'yoyo':true,'pause':0.1,'delay':0.3,'keys':[[0.1,0],[0.4,10,'inExpo']]}", 0.8f) })
            {
                var tr = One(track, length.ToString(System.Globalization.CultureInfo.InvariantCulture)); float step = 0, d = length / 8000; for (int i = 0; i < 16000; i++) step = Math.Max(step, Math.Abs(tr.Eval((i + 1) * d, length, true) - tr.Eval(i * d, length, true)));
                Ok($"no jump in {track}", step < 0.25f, $"{step}"); Near("the loop closes", tr.Eval(length, length, true), tr.Eval(0, length, true), 1e-4f);
            }
            var b = One("{'repeat':7,'keys':[[0,0],[0.05,9],[0.1,0]]}", "0.7"); Ok("the end is the beginning", b.KeyT.Length == 14 && b.KeyT[0] == 0); Ok("smooth plays do not overshoot", Enumerable.Range(0, 7000).All(i => { float v = b.Eval(i / 10000f, 0.7f, true); return v > -1e-3f && v < 9.001f; }));
            b = One("{'yoyo':true,'keys':[[0,0],[1,10]]}"); Ok("yoyo alone goes there and back", b.Eval(1, 4, true) == 10 && b.Eval(2, 4, true) == 0 && b.Eval(3, 4, true) == 0); Near("half way back", b.Eval(1.5f, 4, true), 5, 1e-4f);
            b = One("{'yoyo':true,'repeat':4,'ease':'step','keys':[[0,0],[1,10]]}"); Ok("a step holds the value it has come to, both ways", b.Eval(0.5f, 4, true) == 0 && b.Eval(1.5f, 4, true) == 10 && b.Eval(2.5f, 4, true) == 0 && b.Eval(3.5f, 4, true) == 10);

            void Bad(string what, string track, string at, string says) => Error("repeat: " + what, Moves("'a.x':" + track), "clips.i.tracks.a.x" + at, says);
            Bad("a jump between plays", "{'repeat':2,'keys':[[0,0],[1,3]]}", ".repeat", "\"yoyo\": true"); Bad("too long", "{'repeat':5,'yoyo':true,'keys':[[0,0],[1,3]]}", ".repeat", "5 plays end at 5s"); Bad("half a play", "{'repeat':2.5,'keys':[[0,0],[1,0]]}", ".repeat", "whole number"); Bad("none", "{'repeat':0,'keys':[[0,0],[1,0]]}", ".repeat", "out of range");
            Bad("one key", "{'repeat':2,'keys':[[0,1]]}", ".repeat", "one key"); Bad("nothing to pause", "{'pause':1,'keys':[[0,0],[1,0]]}", ".pause", "add repeat"); Bad("no way back", "{'repeat':1,'yoyo':true,'keys':[[0,0],[1,0]]}", ".repeat", "at least 2"); Bad("no keys", "{'repeat':2,'wave':[[1,1,0]]}", ".repeat", "has none"); Bad("misspelled", "{'repeats':2,'keys':[[0,0],[1,0]]}", "", "unknown key \"repeats\"");
            Bad("an odd number of plays ends away from the start", "{'repeat':1,'keys':[[0,0],[4,3]]}", ".keys", "leave out"); Error("repeat: the loop jumps", Moves("'a.x':{'repeat':3,'yoyo':true,'keys':[[0,0],[1,3]]}", "3"), "clips.i.tracks.a.x.keys", "even number");
        }

        static void StaggerTests()
        {
            string keys = "'ease':'outQuad','keys':[[0,0],[1,10]]"; var all = Load(Moves("'a.x, a.y,b.x':{'delay':0.5,'stagger':0.2," + keys + "},'b.y':{" + keys + "}")); Ok("stagger loads", all.Ok, string.Join(" | ", all.Issues)); var tr = all.Clips["i"].Tracks;
            Ok("a track for each target", tr.Select(t => t.Name).SequenceEqual(new[] { "a.x", "a.y", "b.x", "b.y" }) && tr.All(t => t.Target == all.Targets[t.Name])); for (int i = 0; i < 3; i++) Near("one after the other", tr[i].Eval(0.5f + 0.2f * i + 0.3f, 4, true), tr[3].Eval(0.3f, 4, true), 1e-4f);
            tr = Load(Moves("'a.x,a.y,b.x':{'stagger':-0.2," + keys + "}")).Clips["i"].Tracks; Near("from the last", tr[0].Delay, 0.4f, 1e-6f); Near("which does not wait", tr[2].Delay, 0, 0);
            tr = Load(Moves("'a.x, a.y':3")).Clips["i"].Tracks; Ok("several targets without it move together", tr.Count == 2 && tr[1].Eval(1, 4, true) == 3 && tr[1].Delay == 0);
            string odd = "\"layers\":[{\"name\":\"arm, left\",\"at\":[0,0],\"bind\":\"a\"}]," + Moves("'arm, left.alpha':-1"); Ok("a name with a comma is one name", Load(odd).Ok);

            Error("stagger: one target", Moves("'a.x':{'stagger':1," + keys + "}"), "clips.i.tracks.a.x.stagger", "several targets"); Error("stagger: unknown target", Moves("'a.x, a.z':{'stagger':1," + keys + "}"), "clips.i.tracks.a.x, a.z", "\"a.z\"");
            Error("stagger: twice", Moves("'a.x, a.y':1,'a.y':2"), "clips.i.tracks.a.y", "already has a track"); Error("stagger: twice in one", Moves("'a.x, a.x':1"), "clips.i.tracks.a.x, a.x", "already has a track");
        }
    }
}
