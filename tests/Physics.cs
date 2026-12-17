using System;
using System.Linq;

namespace Skel2D.Tests
{
    static partial class Tests
    {
        static void PhysicsTests()
        {
            string J(string s) => s.Replace('\'', '"');
            const float Deg = 180 / MathF.PI, W2 = 2 * MathF.PI * 2; // W2: the spring of most rigs below, 2 Hz
            // a chain of 100 px from (200,100); down unless told otherwise
            string Rope(string spring, int links = 1, string path = "[[200,100],[200,200]]", string rest = "") => J("'bones':{'a':{'at':[200,100]}},'chains':{'c':{'parent':'a','path':" + path + ",'bones':" + links + ",'spring':{" + spring + "}}}" + rest);
            const string Right = "[[200,100],[300,100]]", Plain = "'freq':2,'damping':0.5,'soft':1,'hang':0";
            Bone Link(Skel s, int i) => s.Rig.Bones[s.Rig.Chains[0].First + i];
            float[] Tip(Skel s, int i = 0) { var b = Link(s, i); s.BonePoint(b.Index, b.TipX, b.TipY, out var x, out var y); return new[] { x, y }; }
            float Long(Skel s, int i = 0) { var b = Link(s, i); s.BonePoint(b.Index, b.X, b.Y, out var x, out var y); var t = Tip(s, i); return MathF.Sqrt((t[0] - x) * (t[0] - x) + (t[1] - y) * (t[1] - y)) / b.Length; }
            float Angle(Skel s, int i = 0) { var b = Link(s, i); s.BonePoint(b.Index, b.X, b.Y, out var x, out var y); var t = Tip(s, i); float a = MathF.Atan2(t[1] - y, t[0] - x) - MathF.Atan2(b.TipY - b.Y, b.TipX - b.X); return (a - 2 * MathF.PI * MathF.Round(a / (2 * MathF.PI))) * Deg; }
            float Turn(float d) => d - 360 * MathF.Round(d / 360);
            float Apart(Skel p, Skel q) { float w = 0; foreach (var b in p.Rig.Bones) { p.BonePoint(b.Index, b.TipX, b.TipY, out var x, out var y); q.BonePoint(b.Index, b.TipX, b.TipY, out var u, out var v); w = Math.Max(w, Math.Abs(x - u) + Math.Abs(y - v)); } return w; }
            void Run(Skel s, int steps, Action<int> each = null) { for (int i = 0; i < steps; i++) { each?.Invoke(i); s.Update(Skel.Step); } }
            float RingPeriod(Skel s) { float prev = 0, first = 0, second = 0; for (int i = 1; i <= 480 && second == 0; i++) { s.Update(Skel.Step); float a = Angle(s); if (prev < 10 && a >= 10) { if (first == 0) first = i - (a - 10) / (a - prev); else second = i - (a - 10) / (a - prev); } prev = a; } return (second - first) * Skel.Step; }
            float Overshoot(Skel s) { float peak = 0; Run(s, 240, i => peak = Math.Max(peak, Angle(s))); return Math.Max(peak, Angle(s)) / 10 - 1; }

            // stretch: carried along at a steady speed v, a hanging lock is longer by 2 damping v / (omega length)
            float e = 2 * 0.5f * 240 / (W2 * 100);
            var s = Make(Rope(Plain + ",'stretch':1")); s.Settle(); Near("stretch at rest", Long(s), 1, 1e-6f); Run(s, 8, i => s.Moved(0, -2)); Ok("a root yanked up makes the lock longer", Long(s) > 1.02f, $"{Long(s)}");
            Run(s, 600, i => s.Moved(0, -2)); Near("stretch on the way up", Long(s), 1 + e, 1e-3f); Near("no swing on the way up", Angle(s), 0, 1e-3f);
            Run(s, 5); Ok("stopping the rise lets it fly up, shorter", Long(s) < 1 + e - 0.03f, $"{Long(s)}"); Run(s, 600); Near("stretch settles", Long(s), 1, 1e-5f);
            Run(s, 600, i => s.Moved(0, 2)); Near("stretch on the way down", Long(s), 1 - e, 1e-3f); float least = 9, most = 0; Run(s, 120, i => { least = Math.Min(least, Long(s)); most = Math.Max(most, Long(s)); }); Ok("landing: drawn out, then shorter than at rest", most > 1.02f && Long(s) < 1.01f, $"{most}");
            s = Make(Rope(Plain + ",'stretch':0.5")); s.Settle(); Run(s, 600, i => s.Moved(0, -2)); Near("half the stretch", Long(s), 1 + e / 2, 1e-3f);
            s = Make(Rope(Plain)); s.Settle(); Run(s, 60, i => s.Moved(0, -2)); Near("no stretch unless asked", Long(s), 1, 1e-6f);
            s = Make(Rope(Plain + ",'stretch':1", 1, Right)); s.Settle(); Run(s, 600, i => s.Moved(-1, 0)); Near("stretch goes along the link, whatever its direction", Long(s), 1 + e / 2, 1e-3f); var p = At(s, "c_1", 200, 110); Near("and keeps its width", p[1] - 100, 10, 0.01f);
            s = Make(Rope(Plain + ",'stretch':1", 4)); s.Settle(); float gap = 0, over = 0, under = 9;
            Run(s, 600, i => { s.Set("a.y", 60 * MathF.Sin(i * 0.2f)); s.Set("a.x", 60 * MathF.Sin(i * 0.13f)); for (int k = 0; k < 3; k++) { var t = Tip(s, k); var n = At(s, "c_" + (k + 2), Link(s, k + 1).X, Link(s, k + 1).Y); gap = Math.Max(gap, Math.Abs(t[0] - n[0]) + Math.Abs(t[1] - n[1])); } });
            Near("the next link hangs on the moved tip", gap, 0, 1e-3f); Run(s, 600, i => { s.Set("a.y", 300 * MathF.Sin(i * 0.3f)); over = Math.Max(over, Long(s, 3)); under = Math.Min(under, Long(s, 3)); }); Near("longest", over, 1.5f, 1e-4f); Near("shortest", under, 0.7f, 1e-4f);
            foreach (int links in new[] { 2, 6, 12, 24 })
            {
                s = Make(J("'bones':{'a':{'at':[200,0]}},'chains':{'c':{'parent':'a','path':[[200,0],[200,360]],'bones':" + links + ",'spring':{'stretch':1}}}")); s.Settle(); float wide = 0;
                Run(s, 1200, i => { s.Set("a.y", 10 * MathF.Sin(2 * MathF.PI * i / 120f)); if (i > 600) wide = Math.Max(wide, Math.Abs(Tip(s, links - 1)[1] - 360)); }); Ok($"no whip along the chain with {links} links", wide < 45, $"tip moves {wide:0}px for a 10px shake");
            }

            // limit: faster than this is the same as this, in every direction
            float Lag(string spring, float dx, float dy) { var q = Make(Rope(Plain + spring)); q.Settle(); Run(q, 600, i => q.Moved(dx, dy)); return Angle(q); }
            Near("limit", Lag(",'limit':120", 4, 0), Lag("", 1, 0), 0.02f); Ok("limit matters", Lag("", 4, 0) > Lag("", 1, 0) + 10); Near("no limit below it", Lag(",'limit':1000", 4, 0), Lag("", 4, 0), 1e-4f);
            Near("limit keeps the direction", Lag(",'limit':120", 4, 3), Lag("", 0.8f, 0.6f), 0.02f);
            var q1 = Make(Rope(Plain + ",'limit':1")); q1.Settle(); Run(q1, 1, i => q1.Moved(300, 0)); Run(q1, 30); Near("limit takes the jerk too", Angle(q1), 0, 0.1f);

            // gravity: bends toward the world's down, with no effect on what already hangs
            float bal = 0.5f; for (int i = 0; i < 60; i++) bal = 0.5f * MathF.Cos(bal); string heavy = Plain + ",'gravity':" + (0.5f * Deg).ToString(System.Globalization.CultureInfo.InvariantCulture);
            s = Make(Rope(heavy, 1, Right)); s.Settle(); Near("gravity 0 is the picture", Angle(s), 0, 1e-5f); s.Set("gravity", 1); s.Settle(); Near("gravity", Angle(s), bal * Deg, 0.01f);
            s = Make(Rope(heavy, 1, "[[200,100],[100,100]]")); s.Set("gravity", 1); s.Settle(); Near("gravity on the other side", Angle(s), -bal * Deg, 0.01f); s.Set("gravity", -1); s.Settle(); Near("floating", Angle(s), bal * Deg, 0.01f);
            s = Make(Rope(heavy + ",'stretch':0.4", 3)); s.Set("gravity", 1); s.Settle(); Near("gravity does not turn a hanging lock", Angle(s, 2), 0, 1e-4f); Near("gravity lengthens it", Long(s, 2), 1.2f, 1e-4f); Near("less near the root", Long(s, 0), 1 + 0.2f / 3, 1e-4f);
            s.Set("gravity", -1); s.Settle(); Near("floating shortens it", Long(s, 2), 0.8f, 1e-4f);
            string fall = ",'controls':{'space':{'drive':{'gravity':-1}}},'clips':{'i':{'length':1,'tracks':{'gravity':1}}}";
            s = Make(Rope(heavy, 1, Right, fall)); s.Play("i"); s.Settle(); Near("gravity in a clip", Angle(s), bal * Deg, 0.01f); s.Set("space", 1); s.Settle(); Near("gravity from a control", Angle(s), 0, 0.01f);

            // channels of the whole chain
            string ring = "'freq':2,'damping':0.1,'hang':0,'swing':0";
            Skel Rung(string ch, float v) { var q = Make(Rope(ring)); if (ch != null) q.Set(ch, v); q.Settle(); q.Set("a.rot", 10); return q; }
            float period = 1 / (2 * MathF.Sqrt(0.99f)); Near("period", RingPeriod(Rung(null, 0)), period, 0.01f); Near("freq channel +1", RingPeriod(Rung("c.freq", 1)), period / 2, 0.01f); Near("freq channel -0.5", RingPeriod(Rung("c.freq", -0.5f)), period * 2, 0.01f);
            float Rings(float z) => MathF.Exp(-MathF.PI * z / MathF.Sqrt(1 - z * z));
            Near("damping channel", Overshoot(Rung("c.damping", 0.3f)), Rings(0.4f), 0.02f); Near("damping never below 0", Overshoot(Rung("c.damping", -5)), 1, 0.02f);
            s = Rung("c.freq", -5); Run(s, 120); Ok("freq never stops the spring", Angle(s) > 0.5f && Angle(s) < 9, $"{Angle(s)}");
            float LagSet(string ch, float v) { var q = Make(Rope(Plain)); q.Set(ch, v); q.Settle(); Run(q, 600, i => q.Moved(0.5f, 0)); return Angle(q); }
            float Balance(float pull) { float a = 0; for (int i = 0; i < 99; i++) a = pull * MathF.Cos(a); return a * Deg; }
            Near("lag", LagSet("c.rot", 0), Balance(60 / (W2 * 100)), 0.01f); Near("swing channel +1", LagSet("c.swing", 1), Balance(120 / (W2 * 100)), 0.01f); Near("swing channel -3 is none", LagSet("c.swing", -3), 0, 1e-3f);
            float Blown(float v) { var q = Make(Rope(Plain + ",'wind':20")); q.Set("wind", 1); q.Set("c.wind", v); q.Settle(); return Angle(q); }
            Near("wind", Blown(0), -Balance(20 / Deg), 0.01f); Near("wind channel +1", Blown(1), -Balance(40 / Deg), 0.01f); Near("wind channel -1", Blown(-1), 0, 1e-4f);
            s = Make(Rope(Plain, 3)); s.Set("c_2.rot", 10); s.Set("c.rot", 6); s.Settle(); Near("links still bend one by one", Angle(s, 2), 16, 0.01f); Near("the first one too", Angle(s, 0), 2, 0.01f);

            // mix -1 is stiff, half is half way, and the springs go on underneath
            string lively = "'freq':1.5,'damping':0.2,'hang':0.6,'stretch':0.8,'gravity':20,'wind':15";
            s = Make(Rope(lively, 4)); var free = Make(Rope(lively, 4)); s.Set("c.mix", -1); s.Set("c.rot", 8); free.Set("c.rot", 8); s.Settle(); free.Settle(); float stiff = 0, loose = 0, length = 0;
            Run(s, 300, i => { foreach (var q in new[] { s, free }) { q.Moved(6 * MathF.Sin(i * 0.2f), 5 * MathF.Cos(i * 0.1f)); q.Set("a.rot", 20 * MathF.Sin(i * 0.05f)); q.Set("wind", 1); q.Set("gravity", 1); } free.Update(Skel.Step);
                if (i > 0) { stiff = Math.Max(stiff, Math.Abs(Angle(s, 3) - 20 * MathF.Sin((i - 1) * 0.05f) - 8)); loose = Math.Max(loose, Math.Abs(Angle(free, 3) - Angle(s, 3))); } length = Math.Max(length, Math.Abs(Long(s, 2) - 1)); });
            Near("mix -1 follows the parent, plus rot", stiff, 0, 0.01f); Near("mix -1 does not stretch", length, 0, 1e-5f); Ok("the free one swings meanwhile", loose > 10);
            float full = Angle(free, 2), none = Angle(s, 2); foreach (var q in new[] { s, free }) { q.Set("c.mix", -0.5f); q.Update(0); } Near("half mix", Angle(s, 2), (full + none) / 2, 0.01f); s.Set("c.mix", 3); s.Update(0); free.Set("c.mix", 0); free.Update(0); Near("mixed back it is as if never off", Apart(s, free), 0, 0);
            s.Set("c.mix", -7); s.Update(0); Near("mix stops at -1", Angle(s, 2), none, 1e-3f);

            // turning the figure. World: where a canvas point is after the figure turned by deg about (cx, cy)
            float[] World(float[] q, float deg, float cx, float cy) { float a = deg / Deg, x = q[0] - cx, y = q[1] - cy; return new[] { cx + x * MathF.Cos(a) - y * MathF.Sin(a), cy + x * MathF.Sin(a) + y * MathF.Cos(a) }; }
            s = Make(Rope("'freq':2,'hang':0.6")); s.Settle(); s.Set("a.rot", 10); s.Turned(40, 70, 300); s.Settle(); Near("hang in a turned figure", Angle(s), 0.4f * 10 - 0.6f * 40, 0.01f); s.Settle(); Near("settling keeps the figure turned", Angle(s), -20, 0.01f);
            s = Make(Rope("'hang':1", 3)); s.Turned(-150, 0, 0); s.Settle(); Near("it hangs straight down in the world", Angle(s, 2), 150, 0.01f);
            s = Make(Rope("'hang':1")); s.Settle(); s.Turned(30, 200, 100); s.Update(Skel.Step); Near("a link keeps its world direction at first", Angle(s), -30, 0.5f);
            s = Make(Rope("'hang':1")); s.Settle(); s.Turned(30, 200, 100); s.Update(Skel.Step / 4); Near("and even before the first step", Angle(s), -30, 0.01f); s.Physics = SkelPhysics.Hold; s.Update(0); Near("but not when held", Angle(s), 0, 0.01f);
            // the same turn made by the root bone: the same picture in the world
            foreach (var (cx, cy) in new[] { (200f, 100f), (40f, 390f) })
            {
                string body = J("'bones':{'r':{'at':[" + cx + "," + cy + "]},'a':{'parent':'r','at':[200,100]}},'chains':{'c':{'parent':'a','path':[[200,100],[230,180],[210,290]],'bones':5,'spring':{'freq':1.5,'damping':0.2,'hang':0.6,'stretch':0.7,'gravity':25,'limit':2000}}}");
                var bone = Make(body); s = Make(body); foreach (var q in new[] { bone, s }) { q.Set("gravity", 1); q.Settle(); } float deg = 0, off = 0, moved = 0;
                for (int i = 0; i < 400; i++)
                {
                    float d = i < 200 ? 2.5f * MathF.Sin(i * 0.05f) : 0; deg += d; bone.Set("r.rot", deg); s.Turned(d, cx, cy); bone.Moved(0, 2); float a = deg / Deg; s.Moved(2 * MathF.Sin(a), 2 * MathF.Cos(a)); bone.Update(Skel.Step); s.Update(Skel.Step);
                    var t = Tip(bone, 4); var u = World(Tip(s, 4), deg, cx, cy); off = Math.Max(off, Math.Abs(t[0] - u[0]) + Math.Abs(t[1] - u[1])); moved = Math.Max(moved, Math.Abs(Angle(s, 4)));
                }
                Near($"turning the figure about {cx},{cy} is turning its root bone", off, 0, 0.2f); Ok("and it does swing", moved > 20, $"{moved}");
            }
            // wind and gravity come from the world: a figure on its side has down at its right, and wind from its feet
            s = Make(Rope(heavy)); s.Set("gravity", 1); s.Turned(90, 0, 0); s.Settle(); Near("gravity in a figure lying on its side", Tip(s)[0] - 200, 100 * MathF.Sin(bal), 0.02f);
            s = Make(Rope(Plain + ",'wind':20", 1, Right)); s.Set("wind", 1); s.Turned(90, 0, 0); s.Settle(); Near("wind in a figure lying on its side", Angle(s), -Balance(20 / Deg), 0.01f);
            // two turns about different points before one Update are the same as their sum
            s = Make(Rope(lively, 3)); free = Make(Rope(lively, 3)); s.Settle(); free.Settle(); s.Turned(20, 0, 0); s.Turned(-20, 100, 0); var m = World(new[] { 0f, 0f }, 20, 0, 0); var c2 = World(new[] { 100f, 0f }, 20, 0, 0); free.Moved(c2[0] - 100, c2[1]); Run(s, 1); Run(free, 1); Run(s, 40); Run(free, 40); Near("turns about two points add up to a move", Apart(s, free), 0, 0.02f);

            // a full turn ends as it began, without a jump on the way; hang below a half falls back, above a half goes round
            foreach (string hang in new[] { "0", "0.3", "0.5", "0.75", "1" }) foreach (int dir in new[] { 1, -1 })
            {
                s = Make(Rope("'freq':1.5,'hang':" + hang, 4)); s.Settle(); float step = 0, before = 0;
                Run(s, 720, i => { float a = Angle(s, 3) + dir * i * 0.5f; if (i > 0) step = Math.Max(step, Math.Abs(Turn(a - before))); before = a; s.Turned(dir * 0.5f, 200, 100); });
                Ok($"no snap in a full turn, hang {hang}", step < 12, $"{step} degrees in a step"); Run(s, 1500); Near($"a full turn hangs as before, hang {hang}", Angle(s, 3), 0, 0.02f);
            }
            s = Make(Rope("'hang':0.6", 2)); s.Settle(); Run(s, 175, i => s.Turned(1, 200, 100)); Run(s, 600); float lowest = 999, highest = -999; Run(s, 600, i => { s.Turned(i / 5 % 2 == 0 ? 2 : -2, 200, 100); lowest = Math.Min(lowest, Angle(s)); highest = Math.Max(highest, Angle(s)); }); Ok("swaying upside down does not throw the hair over", highest - lowest < 25, $"{lowest} to {highest}");
            // jumps
            foreach (float big in new[] { 91f, 180f, -120f, 400f })
            {
                s = Make(Rope("'hang':1,'stretch':1", 3)); s.Settle(); s.Turned(big, 5000, -3000); s.Moved(30, 0); float near = Turn(big); s.Update(Skel.Step); s.Update(0); Near($"a turn of {big} at once is a jump", Angle(s, 2), 0, 0.01f); Near("that does not stretch", Long(s), 1, 1e-4f);
                free = Make(Rope("'hang':0,'stretch':1", 3)); free.Settle(); free.Turned(big, 5000, -3000); free.Moved(30, 0); float felt = 0; Run(free, 60, i => felt = Math.Max(felt, Math.Abs(Angle(free, 2)) + Math.Abs(Long(free, 2) - 1))); Near("nor swing a chain that does not hang", felt, 0, 0.1f);
                Run(s, 900); Near("after it the hair falls to the world's down", MathF.Cos((Angle(s, 2) + near) / Deg), 1, 1e-4f);
            }

            // modes
            foreach (var mode in new[] { SkelPhysics.Hold, SkelPhysics.Off })
            {
                s = Make(Rope(lively, 4)); Ok("physics runs by default", s.Physics == SkelPhysics.Run); s.Settle(); Run(s, 60, i => s.Moved(5, 4)); s.Physics = mode; Run(s, 2); float held = Angle(s, 3), len = Long(s, 3), drift = 0;
                Run(s, 200, i => { s.Moved(9 * MathF.Sin(i), -8); s.Set("a.rot", Math.Min(100, i)); s.Set("c.rot", Math.Min(100, i) / 10f); s.Set("wind", 3); if (i > 130) drift = Math.Max(drift, Math.Abs(Turn(Angle(s, 3) - held - 110)) + Math.Abs(Long(s, 3) - len)); });
                Near($"{mode} keeps the shape and follows the clip", drift, 0, 0.02f); if (mode == SkelPhysics.Off) { Near("Off is stiff", held, 0, 1e-3f); Near("Off has no stretch", len, 1, 1e-6f); } else Ok("Hold holds a swung shape", Math.Abs(held) > 3 && Math.Abs(len - 1) > 0.01f, $"{held} {len}");
                s.Set("wind", 0); Run(s, 120, i => s.Moved(-20, 0)); s.Physics = SkelPhysics.Run; float prev = Angle(s, 3), kick = 0, speed = 0, v0 = 0; Run(s, 60, i => { s.Moved(-20, 0); float v = Turn(Angle(s, 3) - prev); kick = Math.Max(kick, Math.Abs(v - v0)); speed = Math.Max(speed, Math.Abs(v)); v0 = v; prev += v; }); Ok($"no jolt from {mode} back to Run", kick < 1 && speed > 0.2f, $"{kick} degrees in a step");
                free = Make(Rope(lively, 4)); free.Set("a.rot", 100); free.Set("c.rot", 10); foreach (var q in new[] { s, free }) q.Set("gravity", 1); free.Settle(); s.Physics = mode; s.Settle(); s.Physics = SkelPhysics.Run; if (mode == SkelPhysics.Hold) Near("Settle works while held", Apart(s, free), 0, 1e-3f);
            }
            // a held figure that turns keeps its hair like a statue, and let go it does not whip round
            s = Make(Rope("'hang':1", 2)); s.Settle(); s.Physics = SkelPhysics.Hold; Run(s, 170, i => s.Turned(1, 200, 100)); Near("a held figure turns as one piece", Angle(s, 1), 0, 1e-3f); s.Physics = SkelPhysics.Run; float start = Angle(s, 1); Run(s, 2); Near("let go upside down, it starts from there", Angle(s, 1), start, 1.5f); Run(s, 900); Near("and falls down", Angle(s, 1), -170, 0.1f);

            // ResetPhysics: where a long wait would end, at once, at the same clip time, wherever the figure went
            string clip = ",'clips':{'i':{'length':2,'tracks':{'a.rot':{'base':15,'wave':[[10,1,0.1]]},'wind':{'base':1,'wave':[[0.5,1,0]]}}}}";
            s = Make(Rope(lively, 5, "[[200,100],[260,180],[230,300]]")); s.Set("a.rot", 25); s.Set("wind", 1.5f); s.Set("gravity", 1); s.Turned(35, 10, 20); free = Make(Rope(lively, 5, "[[200,100],[260,180],[230,300]]")); free.Set("a.rot", 25); free.Set("wind", 1.5f); free.Set("gravity", 1); free.Turned(35, 10, 20); free.Settle(0, 30);
            Run(s, 50, i => s.Moved(9, -7)); s.Moved(90, 400); s.ResetPhysics(); Near("ResetPhysics is at rest", Apart(s, free), 0, 0.02f); Run(s, 100); Near("and stays there", Apart(s, free), 0, 0.02f);
            s = Make(Rope(lively, 3, "[[200,100],[200,200]]", clip)); s.Play("i"); s.Settle(); Run(s, 77); s.Update(0.003f); float at = s.Time; s.ResetPhysics(); Near("ResetPhysics keeps the time", s.Time, at, 0); s.Physics = SkelPhysics.Off; s.ResetPhysics(); s.Update(0); Near("ResetPhysics when off", Angle(s, 2), Angle(s, 0), 1e-3f);
            s = Make(Rope(lively, 3)); s.ResetPhysics(); s.Update(1 / 60f); Near("ResetPhysics before anything else", Angle(s, 2), 0, 1e-3f);

            // every spring the file and the channels allow stays finite and in bounds under violent shaking, and comes to rest
            int bad = 0, restless = 0, rested = 0, n2 = 0; string worst = ""; uint seed = 11; float Rnd(float lo, float hi) { seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5; return lo + (hi - lo) * (seed & 0xFFFFFF) / 16777216f; }
            foreach (string f in new[] { "0.06", "1.2", "12" }) foreach (string soft in new[] { "0.06", "2" }) foreach (string damp in new[] { "0", "0.4", "3" }) foreach (string swing in new[] { "1", "20" }) foreach (int links in new[] { 1, 7, 24 }) foreach (int set in new[] { 0, 1, 2 })
            {
                string spring = $"'freq':{f},'soft':{soft},'damping':{damp},'swing':{swing},'stretch':1,'wind':90,'gravity':90,'hang':0.5"; s = Make(Rope(spring, links)); s.Settle(0, 0.1f); n2++; bool fine = true;
                if (set > 0) { float v = set == 1 ? 1 : 50; s.Set("c.freq", v); s.Set("c.swing", v); s.Set("c.damping", v - 1); s.Set("c.wind", v); }
                void Look() { foreach (var b in s.Rig.Bones) { var w = s.World[b.Index]; if (!float.IsFinite(w.A + w.B + w.C + w.D + w.Tx + w.Ty)) fine = false; } for (int k = 0; k < links; k++) if (!(Long(s, k) > 0.699f && Long(s, k) < 1.501f)) fine = false; }
                Run(s, 120, i => { s.Set("a.x", Rnd(-300, 300)); s.Set("a.y", Rnd(-300, 300)); s.Set("a.rot", Rnd(-180, 180)); s.Set("wind", Rnd(-5, 5)); s.Set("gravity", Rnd(-5, 5)); s.Moved(Rnd(-200, 200), Rnd(-200, 200)); s.Turned(Rnd(-80, 80), Rnd(-999, 999), Rnd(-999, 999)); Look(); });
                if (!fine) { bad++; worst = spring + $" {links} links, set {set}"; }
                if (damp != "0.4" || set == 2 || f == "0.06" || soft == "0.06" || swing == "20" && links > 1) continue; // rings on, takes minutes, or swings so hard that each link passes on more than it got, down to rounding
                foreach (var k in new[] { "a.x", "a.y", "a.rot", "wind", "gravity" }) s.Set(k, 1); s.Set("c.damping", 0.5f); rested++;
                Run(s, 4000); float a0 = Angle(s, links - 1); Run(s, 1); if (Math.Abs(Angle(s, links - 1) - a0) > 1e-3f) { restless++; worst = "restless: " + spring + $" {links} links, set {set}"; }
            }
            Ok($"stable over {n2} springs", bad == 0 && restless == 0 && rested == 16, $"{bad} out of bounds, {restless} never rest, e.g. {worst}");
            // stiff and heavily damped, and stiff in a strong field: one step cannot follow either without the clamp
            s = Make(Rope("'freq':12,'damping':3,'soft':2,'hang':0", 3)); s.Settle(); s.Set("a.rot", 10); Run(s, 240); Near("a heavily damped stiff spring arrives", Angle(s, 2), 10, 0.01f);
            s = Make(Rope("'freq':12,'damping':0.1,'soft':2,'hang':0,'gravity':90")); s.Set("gravity", 20); s.Set("a.rot", 10); s.Settle(); float l0 = Angle(s); Run(s, 1); Near("a stiff spring rests in strong gravity", Angle(s), l0, 1e-3f); Near("where the two balance", Angle(s), 10f / (1 + 20 * MathF.PI / 2), 0.02f);

            // loops close and the frame rate does not matter, with everything on
            string all = ",'clips':{'i':{'length':3,'tracks':{'a.rot':{'wave':[[12,1,0]]},'a.y':{'wave':[[20,2,0.2]]},'wind':{'noise':{'amp':1,'cycles':[1,4],'seed':3}},'gravity':{'wave':[[0.8,1,0.3]]},'c.mix':{'base':-0.3,'wave':[[0.3,1,0]]},'c.freq':{'wave':[[0.5,1,0.1]]},'c.damping':{'wave':[[0.2,2,0]]},'c.swing':{'wave':[[0.7,1,0.6]]},'c.wind':{'wave':[[0.9,1,0.5]]}}}}";
            string body2 = Rope(lively + ",'limit':600", 4, "[[200,100],[260,180],[230,300]]", all); s = Make(body2); s.Play("i"); s.Settle(); free = Make(body2); free.Play("i"); free.Settle(); for (int i = 0; i < 90; i++) s.Update(1 / 30f); Near("loop closes with every channel", Apart(s, free), 0, 0.05f);
            Skel At2(int fps) { var q = Make(body2); q.Play("i"); q.Settle(); float was = 0; for (int i = 1; i <= 2 * fps; i++) { float t = (float)i / fps, a = 60 * (1 - MathF.Cos(2 * t)); q.Turned(a - was, 150, 350); was = a; q.Update(1f / fps); } return q; }
            Near("same at 50 and 144 fps with everything on", Apart(At2(50), At2(144)), 0, 0.5f); Near("same at 60 and 120 fps", Apart(At2(60), At2(120)), 0, 0.5f);

            // nothing is allocated per frame
            s = Make(body2); s.Play("i"); s.Settle(); s.Update(0.02f); s.Turned(1, 0, 0); s.Update(0.02f); s.ResetPhysics(); long mem = GC.GetAllocatedBytesForCurrentThread(); for (int i = 0; i < 100; i++) { s.Moved(3, 1); s.Turned(i == 50 ? 120 : 7, 100, 100); s.Update(0.02f); s.ResetPhysics(); } Near("no garbage", GC.GetAllocatedBytesForCurrentThread() - mem, 0, 0);

            // messages
            string Wrong(string target) => Rope(Plain, 2, "[[200,100],[200,200]]", ",'clips':{'i':{'length':1,'tracks':{'" + target + "':1}}}");
            Error("unknown chain channel", Wrong("c.frequency"), "clips.i.tracks.c.frequency", "chain channels: rot, mix, freq, damping, swing, wind"); Error("links only turn", Wrong("c_1.mix"), "clips.i.tracks.c_1.mix", "chain bones only have .rot");
            Error("gravity is taken", J("'bones':{'gravity':{'at':[0,0]}}"), "bones.gravity", "built-in gravity channel"); Error("stretch range", Rope("'stretch':2"), "chains.c.spring.stretch", "1"); Error("limit range", Rope("'limit':-1"), "chains.c.spring.limit", "0"); Error("gravity range", Rope("'gravity':120"), "chains.c.spring.gravity", "90");
        }
    }
}
