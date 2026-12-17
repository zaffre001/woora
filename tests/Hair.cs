// Masses of hair, and the root key of a chain that swings by itself.
using System;
using System.Linq;

namespace Woora.Tests
{
    static partial class Tests
    {
        static void HairTests()
        {
            string J(string s) => s.Replace('\'', '"'); const float Deg = 180 / MathF.PI;
            // three locks of 120 px side by side, hanging from a head of 100 px
            string Lock(string name, int x, string spring = "", int links = 6, int slant = 0) => "'" + name + "':{'parent':'h','path':[[" + x + ",100],[" + (x + slant) + ",220]],'bones':" + links + (spring == "" ? "" : ",'spring':{" + spring + "}") + "}";
            string Three(string spring = "") => Lock("r", 170, spring) + "," + Lock("c", 200, spring) + "," + Lock("l", 230, spring);
            string Rigged(string mass, string chains = null, string rest = "") => J("'bones':{'b':{'at':[200,300]},'h':{'parent':'b','at':[200,150],'tip':[200,50]}},'chains':{" + (chains ?? Three()) + "},'hair':{" + mass + "}" + rest);
            string M(string more = "'feel':'long silky'", string chains = "'r','c','l'") => "'m':{'chains':[" + chains + "]" + (more == "" ? "" : "," + more) + "}";
            Skel At(string body) { var q = Make(body); q.Settle(); return q; }
            Bone Link(Skel s, string name) => s.Rig.Bones.Find(b => b.Name == name);
            float[] Tip(Skel s, string name) { var b = Link(s, name); s.BonePoint(b.Index, b.TipX, b.TipY, out var x, out var y); return new[] { x, y }; }
            float Angle(Skel s, string name) { var m = s.World[Link(s, name).Index]; return MathF.Atan2(m.B, m.A) * Deg; }
            float Turn(float d) => d - 360 * MathF.Round(d / 360);
            float Apart(Skel p, Skel q) { float w = 0; foreach (var b in p.Rig.Bones) { var x = Tip(p, b.Name); var y = Tip(q, b.Name); w = Math.Max(w, Math.Abs(x[0] - y[0]) + Math.Abs(x[1] - y[1])); } return w; }
            float Off(Skel s) { float w = 0; foreach (var b in s.Rig.Bones) { var t = Tip(s, b.Name); w = Math.Max(w, Math.Abs(t[0] - b.TipX) + Math.Abs(t[1] - b.TipY)); } return w; }
            void Run(Skel s, int steps, Action<int> each = null) { for (int i = 0; i < steps; i++) { each?.Invoke(i); s.Update(Skel.Step); } }
            bool Sound(Skel s) => s.World.All(m => !float.IsNaN(m.A + m.B + m.Tx + m.Ty) && Math.Abs(m.Tx) + Math.Abs(m.Ty) < 1e6f);
            // the largest change of any link between two steps, in degrees
            float Snap(Skel s, int steps, Action<int> each) { var was = s.Rig.Chains.SelectMany(c => Enumerable.Range(c.First, c.Count)).ToDictionary(i => i, i => float.NaN); float w = 0; Run(s, steps, i => { each(i); foreach (int k in was.Keys.ToList()) { float a = MathF.Atan2(s.World[k].B, s.World[k].A) * Deg; if (!float.IsNaN(was[k])) w = Math.Max(w, Math.Abs(Turn(a - was[k]))); was[k] = a; } }); return w; }

            // ---- at rest, and after any movement, it is the picture ----
            var s = At(Rigged(M())); Near("at rest", Off(s), 0, 1e-3f); Run(s, 60, i => { s.Moved(8, -3); s.Turned(0.3f, 200, 300); }); Ok("it swings", Off(s) > 10, $"{Off(s)}"); Run(s, 60, i => s.Turned(-0.3f, 200, 300)); Run(s, 1200); Near("and comes to rest as drawn", Off(s), 0, 0.02f);
            foreach (string way in new[] { "[[200,100],[300,100]]", "[[200,100],[200,0]]", "[[200,100],[120,40]]" }) { s = At(Rigged(M(chains: "'x'"), "'x':{'parent':'h','path':" + way + "}")); Near("at rest, drawn toward " + way, Off(s), 0, 1e-3f); }

            // ---- which way ----
            s = At(Rigged(M())); Run(s, 12, i => s.Moved(4, 0)); Ok("a push to the right leaves the tips on the left", Tip(s, "c_6")[0] < 190, $"{Tip(s, "c_6")[0]}"); Ok("at first only the upper part bends, the rest still hangs where it was", Angle(s, "c_1") > 3 * Math.Abs(Angle(s, "c_4")), $"{Angle(s, "c_1")} {Angle(s, "c_4")}");
            s = At(Rigged(M())); s.Set("wind", 1); s.Settle(); Ok("wind blows it to the right", Tip(s, "c_6")[0] > 203, $"{Tip(s, "c_6")[0]}"); s.Set("c.wind", -1); s.Set("r.wind", -1); s.Set("l.wind", -1); s.Settle(); Near("the channels take it off", Off(s), 0, 1e-3f);
            s = At(Rigged(M("'hang':0.5"))); s.Set("h.rot", 20); s.Settle(); Near("hang at the tip", Angle(s, "c_6"), 20 * (1 - 0.5f * MathF.Sin(MathF.PI / 2 * 5.5f / 6)), 0.05f); Near("and at the root", Angle(s, "c_1"), 20 * (1 - 0.5f * MathF.Sin(MathF.PI / 24)), 0.05f);
            s.Set("c_3.rot", 10); s.Set("c.rot", 5); s.Settle(); Near("links bend by themselves too", Angle(s, "c_6") - Angle(s, "r_6"), 15, 0.05f);

            // ---- a turn of the head leaves the rest where it pointed ----
            s = At(Rigged(M("'hang':0.5,'reach':80"))); s.Turned(20, 200, 100); s.Update(Skel.Step); Near("the lower links stay in the world", Angle(s, "c_5"), -20, 3); Ok("the root does not", Math.Abs(Angle(s, "c_1")) < 10, $"{Angle(s, "c_1")}");

            // ---- one body, or single locks ----
            float Spread(string more) { var q = At(Rigged(M("'open':0," + more))); float w = 0; Run(q, 180, i => { if (i < 10) q.Moved(12, 0); w = Math.Max(w, Math.Abs(Angle(q, "r_6") - Angle(q, "c_6"))); }); return w; }
            Near("together 1: all alike", Spread("'together':1"), 0, 0.01f); Ok("together 0: apart", Spread("'together':0") > 1.5f * Spread("'together':0.5") && Spread("'together':0.5") > 1, $"{Spread("'together':0")} {Spread("'together':0.5")}");
            float Wide(Skel q) => Tip(q, "l_6")[0] - Tip(q, "r_6")[0];
            s = At(Rigged(M("'open':2,'together':1"))); float most = 0, least = 999; Run(s, 120, i => { if (i < 12) s.Moved(0, 8); most = Math.Max(most, Wide(s)); least = Math.Min(least, Wide(s)); }); Ok("falling spreads it", most > 66, $"{most}"); Ok("but it hardly closes", most - 60 > 3 * (60 - least), $"{least} {most}");
            s = At(Rigged(M("'open':0,'together':1"))); most = 0; Run(s, 120, i => { if (i < 12) s.Moved(0, 8); most = Math.Max(most, Math.Abs(Wide(s) - 60)); }); Near("open 0: never", most, 0, 0.01f);

            // ---- words and numbers ----
            Mass Read(string more) { var r = Load(Rigged(M(more))); Ok("reads " + more, r.Ok, string.Join("; ", r.Issues)); return r.Hair[0]; }
            var a0 = Read(""); var b0 = Read("'feel':'stiff short'"); Ok("stiff and short: faster, less far", b0.Freq > 1.5f * a0.Freq && b0.Reach < a0.Reach && b0.Swing < a0.Swing); var c0 = Read("'feel':'short, stiff'"); Ok("the order of words does not matter", b0.Freq == c0.Freq && b0.Reach == c0.Reach && Read("'feel':'silky bouncy heavy stiff'").Damping == Read("'feel':'stiff heavy bouncy silky'").Damping && Read("'feel':'heavy stiff'").Hang == Read("'feel':'stiff heavy'").Hang);
            Ok("a number beats the words", Read("'feel':'stiff','freq':0.7").Freq == 0.7f); var big = Load(J("'bones':{'h':{'at':[200,1500],'tip':[200,500]}},'chains':{'x':{'parent':'h','path':[[200,100],[200,1300]]}},'hair':{'m':{'chains':['x']}}")).Hair[0]; Near("a larger picture does not change the tempo", big.Freq, a0.Freq, 1e-4f);
            foreach (string w in new[] { "long", "short", "heavy", "light", "silky", "stiff", "bouncy", "calm", "tight", "loose", "cloth" }) Read("'feel':'" + w + "'");

            // ---- what is wrong is said ----
            void Bad(string what, string body, string says, string level = "error") { var r = Load(body); Ok(what, r.Issues.Any(i => i.Level == level && (i.Message + " " + i.Hint).Contains(says)), string.Join("; ", r.Issues)); }
            Bad("an unknown word", Rigged(M("'feel':'silkky'")), "silky"); Bad("an unknown chain", Rigged(M(chains: "'r','q'")), "no chain named \"q\""); Bad("no chain", Rigged("'m':{}"), "at least one chain"); Bad("twice", Rigged(M(chains: "'r','r'")), "already in this mass"); Bad("in two", Rigged(M(chains: "'r'") + ",'n':{'chains':['c','r']}"), "already in \"m\"");
            Bad("two parents", Rigged(M(chains: "'r','z'"), Lock("r", 170) + ",'z':{'parent':'b','path':[[200,300],[200,380]]}"), "hangs from \"b\""); Bad("a key that does nothing", Rigged(M(), Three("'freq':2,'gravity':10")), "freq is not used", "warning"); Bad("an unknown key", Rigged(M("'fan':1")), "unknown key \"fan\""); Bad("a flat ellipse", Rigged(M("'avoid':[[200,100,0,5]]")), "positive");
            Ok("gravity and stretch are used", Load(Rigged(M(), Three("'stretch':0.2,'gravity':10"))).Issues.Count == 0);

            // ---- gravity and stretch, as in a chain ----
            s = At(Rigged(M(), Three("'stretch':0.4,'gravity':30"))); s.Set("gravity", 1); s.Settle(); float Long(Skel q) { var m = q.World[Link(q, "c_6").Index]; return MathF.Sqrt(m.C * m.C + m.D * m.D); }
            Near("weight lengthens what hangs", Long(s), 1 + 0.4f * 30 / Deg, 1e-3f); Near("and does not turn it", Angle(s, "c_6"), 0, 0.01f); s = At(Rigged(M(chains: "'x'"), Lock("x", 200, "'gravity':30", 6, 90))); float drawn = Tip(s, "x_6")[0]; s.Set("gravity", 1); s.Settle(); Ok("a slanted one is pulled down", Tip(s, "x_6")[0] < drawn - 10, $"{drawn} {Tip(s, "x_6")[0]}");
            s = At(Rigged(M(), Three("'stretch':0.5"))); Run(s, 6, i => s.Moved(0, -6)); Ok("a jerk up draws it out", Long(s) > 1.01f, $"{Long(s)}");

            // ---- the channels of its chains ----
            float Lag(float swing) { var q = At(Rigged(M())); foreach (string n in new[] { "r", "c", "l" }) q.Set(n + ".swing", swing); Run(q, 10, i => q.Moved(5, 0)); return 200 - Tip(q, "c_6")[0]; } Near("swing -1 is none", Lag(-1), 0, 0.01f); Ok("swing +1 is more", Lag(1) > 1.3f * Lag(0), $"{Lag(0)} {Lag(1)}");
            float Calm(float damping) { var q = At(Rigged(M("'together':1,'open':0,'damping':0.1"))); foreach (string n in new[] { "r", "c", "l" }) q.Set(n + ".damping", damping); float w = 0; Run(q, 400, i => { if (i < 10) q.Moved(8, 0); if (i > 60) w = Math.Max(w, Math.Abs(Angle(q, "c_6"))); }); return w; } Ok("damping", Calm(0.8f) < 0.3f * Calm(0), $"{Calm(0)} {Calm(0.8f)}");
            s = At(Rigged(M())); s.Set("c.mix", -1); Run(s, 12, i => s.Moved(6, 0)); Near("mix -1 is stiff", Angle(s, "c_6"), 0, 1e-3f); Ok("the others go on", Math.Abs(Angle(s, "r_6")) > 3);

            // ---- the same turn by the root bone looks the same in the world ----
            var bone = At(Rigged(M("'avoid':[[200,120,15,60]]"), Three("'gravity':20,'stretch':0.3"))); s = At(Rigged(M("'avoid':[[200,120,15,60]]"), Three("'gravity':20,'stretch':0.3"))); float deg = 0, gap = 0, far = 0; foreach (var q in new[] { bone, s }) { q.Set("gravity", 1); q.Settle(); }
            for (int i = 0; i < 400; i++)
            {
                float d = i < 200 ? 1.5f * MathF.Sin(i * 0.05f) : 0; deg += d; bone.Set("b.rot", deg); s.Turned(d, 200, 300); bone.Update(Skel.Step); s.Update(Skel.Step); float t = deg / Deg;
                foreach (string n in new[] { "r_3", "c_6", "l_6" }) { var x = Tip(bone, n); var y = Tip(s, n); float ux = y[0] - 200, uy = y[1] - 300; gap = Math.Max(gap, Math.Abs(x[0] - 200 - ux * MathF.Cos(t) + uy * MathF.Sin(t)) + Math.Abs(x[1] - 300 - ux * MathF.Sin(t) - uy * MathF.Cos(t))); far = Math.Max(far, Math.Abs(Angle(s, n))); }
            }
            Near("turning the figure is turning its root bone", gap, 0, 0.5f); Ok("and it does swing", far > 10, $"{far}");

            // ---- nothing snaps: full turns, jumps, holding ----
            foreach (string hang in new[] { "0", "0.4", "0.8", "1" }) { s = At(Rigged(M("'hang':" + hang))); float snap = Snap(s, 720, i => s.Turned(1, 200, 100)); Ok($"no snap in two full turns, hang {hang}", snap < 12, $"{snap}"); Run(s, 1800); Near($"and it hangs as before, hang {hang}", Off(s), 0, 0.05f); }
            s = At(Rigged(M())); Run(s, 20, i => s.Moved(5, 0)); float before = Angle(s, "c_6"); s.Moved(900, 0); float after = Snap(s, 2, i => { }); Ok("a jump is not felt", after < 3 && Math.Abs(Angle(s, "c_6") - before) < 8, $"{after} {before} {Angle(s, "c_6")}");
            s = At(Rigged(M("'hang':1"))); s.Turned(150, 900, -400); s.Update(Skel.Step); s.Update(0); Ok("after a turn at once it is where it was", Math.Abs(Angle(s, "c_6")) < 4, $"{Angle(s, "c_6")}"); Run(s, 1500); Near("and then hangs down in the world", Turn(Angle(s, "c_6") + 150), 150 * (1 - MathF.Sin(MathF.PI / 2 * 5.5f / 6)), 0.5f);
            foreach (var mode in new[] { SkelPhysics.Hold, SkelPhysics.Off })
            {
                s = At(Rigged(M())); Run(s, 10, i => s.Moved(8, 0)); float held = Angle(s, "c_6"); s.Physics = mode; Run(s, 2); Near($"{mode}", Angle(s, "c_6"), mode == SkelPhysics.Hold ? held : 0, mode == SkelPhysics.Hold ? 4 : 1e-3f); float kept = Angle(s, "c_6"); Run(s, 60, i => { s.Moved(9, 2); s.Set("h.rot", i * 0.5f); }); Near($"{mode} goes with the head", Angle(s, "c_6") - 29.5f, kept, 1.2f);
                float snap = Snap(s, 1, i => { }); s.Physics = SkelPhysics.Run; snap = Snap(s, 30, i => { }); Ok($"let go after {mode}, no snap", snap < 4 && Math.Abs(Turn(Angle(s, "c_6"))) < 40, $"{snap}"); s.Set("h.rot", 0); Run(s, 1500); Near($"and after {mode} it comes to rest", Off(s), 0, 0.05f);
            }
            s = At(Rigged(M())); Run(s, 20, i => s.Moved(6, 0)); s.ResetPhysics(); Near("reset", Off(s), 0, 1e-3f);

            // ---- clothes: what is put on starts at rest, what stays is not disturbed ----
            string Worn = ",'skins':{'wig':{'default':null,'options':{'on':{'with':['c','l']}}}}";
            s = At(Rigged(M(), null, Worn)); var plain = At(Rigged(M(), null, Worn)); Run(s, 30, i => { s.Moved(5, 0); plain.Moved(5, 0); plain.Update(Skel.Step); }); Near("off is stiff", Angle(s, "c_6"), 0, 1e-4f); s.Wear("wig", "on"); s.Update(0); Near("the one that stays does not notice", Tip(s, "r_6")[0], Tip(plain, "r_6")[0], 1e-3f); Run(s, 60); Ok("the new ones swing with it", Math.Abs(Angle(s, "c_6")) > 0.5f);
            s = At(Rigged(M(chains: "'c','l'"), null, Worn)); Run(s, 60, i => s.Moved(6, 0)); s.Wear("wig", "on"); float put = 0; Run(s, 30, i => { s.Moved(6, 0); put = Math.Max(put, Math.Abs(Angle(s, "c_6"))); }); Ok("put on while walking, it is not thrown", put < 15, $"{put}");
            s = At(Rigged(M(), null, ",'skins':{'hat':{'default':null,'options':{'on':{'with':['x']}}}}").Replace("\"bones\":{", "\"bones\":{\"x\":{\"parent\":\"b\",\"at\":[10,10]},")); plain = At(Rigged(M())); Run(s, 30, i => { s.Moved(5, 1); plain.Moved(5, 1); plain.Update(Skel.Step); }); s.Wear("hat", "on"); s.Update(0); plain.Update(0); Near("other clothes are not a movement", Tip(s, "l_6")[0], Tip(plain, "l_6")[0], 1e-3f); Run(s, 60); Run(plain, 60); Near("nor later", Tip(s, "l_6")[0], Tip(plain, "l_6")[0], 1e-3f);

            // ---- avoid: not over the face, and no jump at its edge ----
            string free = M("'feel':'light'", "'r'"), kept2 = M("'feel':'light','avoid':[[200,170,25,60]]", "'r'"); float In(string mass) { var q = At(Rigged(mass)); float w = 0; Run(q, 300, i => { if (i < 30) q.Moved(-9, 0); for (int k = 1; k <= 6; k++) { var t = Tip(q, "r_" + k); float y = Math.Abs(t[1] - 170) / 60; if (y < 1) w = Math.Max(w, t[0] - (200 - 25 * MathF.Sqrt(1 - y * y))); } }); return w; }
            Ok("without it, over the face", In(free) > 15, $"{In(free)}"); Ok("with it, hardly", In(kept2) < 5, $"{In(kept2)}"); s = At(Rigged(kept2)); Near("at rest nothing changes", Off(s), 0, 1e-3f); s = At(Rigged(kept2)); float edge = Snap(s, 900, i => s.Moved(9 * MathF.Sin(i * 0.05f), 5 * MathF.Sin(i * 0.031f))); Ok("no jump at the edge", edge < 8, $"{edge}");

            // ---- the same at any frame rate, and from any moment ----
            Skel Moving(int fps) { var q = At(Rigged(M())); for (int i = 0; i < 2 * fps; i++) { if (i < fps) { q.Moved(300f / fps, 0); q.Turned(12f / fps, 200, 300); } q.Update(1f / fps); } return q; }
            var fine = Moving(120); Near("again the same", Apart(fine, Moving(120)), 0, 0); foreach (int fps in new[] { 24, 30, 60, 240 }) Near($"{fps} frames a second", Apart(fine, Moving(fps)), 0, 1.5f);

            // ---- any numbers, shaken hard, stay in hand ----
            var rnd = new Random(3); int wild = 0; string N(float lo, float hi) => (lo + (hi - lo) * (rnd.Next(4) == 0 ? rnd.Next(2) : (float)rnd.NextDouble())).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
            for (int t = 0; t < 60; t++)
            {
                string more = $"'freq':{N(0.05f, 12)},'damping':{N(0, 3)},'swing':{N(0, 20)},'hang':{N(0, 1)},'together':{N(0, 1)},'open':{N(0, 4)},'reach':{N(1, 80)},'wind':{N(-90, 90)},'air':{N(0, 4)},'avoid':[[200,150,40,60]]"; s = At(Rigged(M(more), Three($"'gravity':{N(-90, 90)},'stretch':{N(0, 1)}")));
                for (int i = 0; i < 400; i++) { if (i % 90 == 0) s.Physics = (SkelPhysics)rnd.Next(3); if (i % 70 == 0) { s.Set("gravity", rnd.Next(-3, 4)); s.Set("wind", rnd.Next(4)); s.Set("c.freq", rnd.Next(-2, 4)); s.Set("r.damping", rnd.Next(-3, 4)); } s.Moved(rnd.Next(-80, 81), rnd.Next(-80, 81)); s.Turned(rnd.Next(-30, 31), rnd.Next(400), rnd.Next(400)); s.Update(1 / 60f); if (!Sound(s)) { wild++; break; } }
            }
            Near("no numbers blow it up", wild, 0, 0);

            // ---- the root key of a chain that swings by itself ----
            string Solo(string more) => J("'bones':{'h':{'at':[200,100],'tip':[200,0]}},'chains':{'x':{'parent':'h','path':[[200,100],[200,220]],'bones':6,'spring':{'hang':0.8" + more + "}}}"); Skel Bowed(string more) { var q = Make(Solo(more)); q.Set("h.rot", 30); q.Settle(); return q; }
            Near("root 0 is no root", Apart(Bowed(""), Bowed(",'root':0")), 0, 0); Near("without it the first link hangs like the last", Angle(Bowed(""), "x_1"), 6, 0.1f); Ok("with it, it goes with the head", Angle(Bowed(",'root':1"), "x_1") > 25, $"{Angle(Bowed(",'root':1"), "x_1")}"); Ok("half", Angle(Bowed(",'root':0.5"), "x_1") is float h && h > 13 && h < 20);
            string one = Solo("").Replace("6,", "1,"); Near("one bone is root and tip at once", Apart(Make(one), Make(Solo(",'root':1").Replace("6,", "1,"))), 0, 0); s = At(Solo(",'root':1")); Run(s, 60, i => s.Moved(7, 2)); Run(s, 1200); Near("it comes to rest as drawn", Off(s), 0, 0.02f);
        }
    }
}
