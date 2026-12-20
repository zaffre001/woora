// Taking hold of layers while they play.
using System;
using System.Collections.Generic;
using System.Linq;
using Woora.Cli;

namespace Woora.Tests
{
    static partial class Tests
    {
        static void GrabTests()
        {
            string J(string s) => s.Replace('\'', '"'); void Equal(string what, int got, int want) => Ok(what, got == want, $"got {got}, want {want}");
            AlphaImage Image(string n) => new Picture(n == "wide.png" ? 300 : n == "cap.png" ? 40 : 60, n == "cap.png" ? 40 : 300) is Picture p ? Filled(p) : default; AlphaImage Filled(Picture p) { for (int i = 3; i < p.Px.Length; i += 4) p.Px[i] = 255; return p.Alpha(); }
            // a lock that swings by itself at (170..230, 100..400), and a plate of 300 x 300 on a bone, with a spot on it
            string Doc(string more = "", string spring = "'gravity':0") => J("{'woora':1,'canvas':[800,800],'bones':{'b':{'at':[200,100]},'p':{'at':[600,400]}},'chains':{'c':{'parent':'b','path':[[200,110],[200,390]],'bones':6,'spring':{" + spring + "}},'d':{'parent':'b','path':[[350,110],[350,390]],'bones':6}},'layers':[" +
                "{'name':'lock','bind':{'base':'b','chains':['c'],'fade':20},'at':[170,100]},{'name':'shade','image':'lock.png','bind':{'base':'b','chains':['c'],'fade':20},'at':[170,100],'clip':'lock'},{'name':'other','image':'lock.png','bind':{'base':'b','chains':['d'],'fade':20},'at':[320,100]},{'name':'wide','bind':'p','at':[450,300],'mesh':20}]" + more + ",'clips':{'sway':{'length':2,'tracks':{'b.rot':{'wave':[[8,1,0]]},'b.x':{'wave':[[20,1,0.2]]}}}}}");
            Rig Read(string doc) { var r = Rig.Load(doc, Image); if (!r.Ok) throw new Exception(string.Join("\n", r.Issues)); return r; } Skel New(string more = "", string spring = "'gravity':0") => new Skel(Read(Doc(more, spring)));
            Layer Of(Skel q, string n) => q.Rig.Layers.Find(l => l.Name == n); float[] P(Skel q, string n) => q.Vertices(Of(q, n)).ToArray(); void Run(Skel q, float seconds) { for (int i = 0; i < (int)(seconds * 60 + 0.5f); i++) q.Update(1 / 60f); }
            float Most(float[] a, float[] b) => a.Zip(b, (x, y) => Math.Abs(x - y)).Max();
            // where a place of the picture is now
            (float x, float y) Now(Skel q, string n, float x, float y) { var l = Of(q, n); var r = l.Rest; var v = q.Vertices(l); for (int t = 0; t < l.Tris.Length; t += 3) { int a = 2 * l.Tris[t], b = 2 * l.Tris[t + 1], c = 2 * l.Tris[t + 2]; float bx = r[b] - r[a], by = r[b + 1] - r[a + 1], cx = r[c] - r[a], cy = r[c + 1] - r[a + 1], d = bx * cy - by * cx, u = ((x - r[a]) * cy - (y - r[a + 1]) * cx) / d, w = (bx * (y - r[a + 1]) - by * (x - r[a])) / d; if (u > -1e-3f && w > -1e-3f && u + w < 1.001f) return (v[a] + u * (v[b] - v[a]) + w * (v[c] - v[a]), v[a + 1] + u * (v[b + 1] - v[a + 1]) + w * (v[c + 1] - v[a + 1])); } return (float.NaN, float.NaN); }
            void At(string what, (float x, float y) got, float x, float y, float tol) => Ok(what, Math.Abs(got.x - x) <= tol && Math.Abs(got.y - y) <= tol, $"got {got}, want {x} {y}");
            bool Folded(Skel q, string n) { var l = Of(q, n); var v = q.Vertices(l); float S(float[] p, int t) { int a = 2 * l.Tris[t], b = 2 * l.Tris[t + 1], c = 2 * l.Tris[t + 2]; return (p[b] - p[a]) * (p[c + 1] - p[a + 1]) - (p[b + 1] - p[a + 1]) * (p[c] - p[a]); } for (int t = 0; t < l.Tris.Length; t += 3) if (S(v, t) * S(l.Rest, t) <= 0) return true; return false; }

            // ---- a lock on a chain ----
            var s = New(); Run(s, 0.2f); var was = P(s, "lock"); var plate = P(s, "wide"); Equal("nothing is there", s.Grab("lock", 300, 300), 0); int h = s.Grab("lock", 200, 380); Ok("it is held", h > 0 && s.Hands == 1); s.Update(1 / 60f); Near("holding it still moves nothing", Most(P(s, "lock"), was), 0, 0.1f);
            for (int i = 1; i <= 20; i++) { s.Drag(h, 200 + 6 * i, 380 - 3 * i); s.Update(1 / 60f); At("the place stays under the hand", Now(s, "lock", 200, 380), 200 + 6 * i, 380 - 3 * i, 1.5f); } Run(s, 0.5f); At("and when the hand rests", Now(s, "lock", 200, 380), 320, 320, 0.1f);
            var (mx, my) = Now(s, "lock", 200, 240); Ok("it bends in an arc", mx > 205 && mx < 290 && Math.Abs(my - 240) < 30, $"{mx} {my}"); At("from its root", Now(s, "lock", 200, 101), 200, 101, 1); Near("what is clipped into it comes along", Most(P(s, "shade"), P(s, "lock")), 0, 1e-3f); Ok("what is further away stays", Most(P(s, "wide"), plate) == 0);
            float Length(Skel q) { float l = 0; var a = Now(q, "lock", 200, 110); for (int y = 150; y <= 380; y += 10) { var b = Now(q, "lock", 200, y); l += MathF.Sqrt((a.x - b.x) * (a.x - b.x) + (a.y - b.y) * (a.y - b.y)); a = b; } return l; } Near("and keeps its length", Length(s), 270, 8); Ok("without folds", !Folded(s, "lock"));
            s.Drag(h, 400, 900); Run(s, 0.5f); Ok("out of reach it stretches a little and no more", Length(s) < 270 * 1.35f && !Folded(s, "lock"), $"{Length(s)}"); s.Drag(h, 205, 130); Run(s, 0.5f); Ok("pushed into itself all numbers stay good", P(s, "lock").All(x => Math.Abs(x) < 2000));
            s.Drag(h, 320, 320); Run(s, 0.5f); Ok("let go", s.Drop(h) && s.Hands == 0 && !s.Drop(h) && !s.Drag(h, 0, 0)); var jump = P(s, "lock"); s.Update(1 / 120f); Ok("it does not jump", Most(P(s, "lock"), jump) < 12, $"{Most(P(s, "lock"), jump)}"); Run(s, 8); Near("and swings back to where it was", Most(P(s, "lock"), was), 0, 0.1f);

            // ---- one hand beside another, a wide hand, a moving figure ----
            s = New(); s.Play("sway"); h = s.Grab(new[] { "lock" }, 200, 380); int g = s.Grab(new[] { "other" }, 350, 380); s.Drag(h, 100, 330); s.Drag(g, 450, 330); float off = 0; for (int i = 0; i < 180; i++) { s.Update(1 / 60f); if (i < 30) continue; var a = Now(s, "lock", 200, 380); var b = Now(s, "other", 350, 380); off = Math.Max(off, Math.Max(Math.Abs(a.x - 100) + Math.Abs(a.y - 330), Math.Abs(b.x - 450) + Math.Abs(b.y - 330))); } Near("two hands hold still while the figure sways", off, 0, 1);
            long bytes = GC.GetAllocatedBytesForCurrentThread(); for (int i = 0; i < 200; i++) { s.Drag(h, 100 + i % 7, 330); s.Update(1 / 60f); } Equal("holding allocates nothing", (int)(GC.GetAllocatedBytesForCurrentThread() - bytes), 0);
            s = New(); h = s.Grab("lock", 216, 380); Ok("a finger beside it takes it too", h > 0 || s.Grab("lock", 240, 300) > 0); s = New(); h = s.Grab("lock", 235, 300); Ok("a little way off", h > 0); s.Drag(h, 235, 300); var still = P(s, "lock"); Run(s, 0.3f); Near("without pulling it there", Most(P(s, "lock"), still), 0, 0.2f);

            // ---- what no chain carries ----
            s = New(); plate = P(s, "wide"); h = s.Grab("wide", 600, 450, 100); s.Drag(h, 620, 440); s.Update(1 / 60f); At("rubber follows the hand", Now(s, "wide", 600, 450), 620, 440, 0.1f); var v = P(s, "wide"); var rest = Of(s, "wide").Rest; Ok("only within the radius", Enumerable.Range(0, v.Length / 2).All(i => (rest[2 * i] - 600) * (rest[2 * i] - 600) + (rest[2 * i + 1] - 450) * (rest[2 * i + 1] - 450) < 10000 || v[2 * i] == plate[2 * i]));
            s.Drag(h, 790, 450); s.Update(1 / 60f); var far = Now(s, "wide", 600, 450); Ok("so far and no further", far.x > 630 && far.x < 650 && !Folded(s, "wide"), $"{far}"); s.Drop(h); Run(s, 3); Near("and it is as before", Most(P(s, "wide"), plate), 0, 0); s.Update(0.1f); Ok("for good", !s.Dented(Of(s, "wide")));
            s.Set("p.rot", 90); s.Update(0); h = s.Grab("wide", 600, 450, 100); s.Drag(h, 620, 450); s.Update(1 / 60f); var turned = Now(s, "wide", 650, 400); At("also where the bone is turned", turned, 620, 450, 0.5f); s.Drop(h, true); s.Set("p.rot", 0); s.Update(0); At("what is kept turns with it", Now(s, "wide", 650, 400), 650, 380, 0.5f);
            for (int i = 0; i < 12; i++) { var c = Now(s, "wide", 650, 400); h = s.Grab("wide", c.x, c.y, 100); if (h == 0) break; s.Drag(h, c.x, c.y - 60); s.Update(1 / 60f); s.Drop(h, true); s.Update(1 / 60f); } Ok("again and again it does not fold", !Folded(s, "wide"));

            // ---- what is kept ----
            foreach (string mass in new[] { "", ",'hair':{'m':{'chains':['c','d']}}" })
            {
                string n = mass == "" ? "" : " (in a mass)"; s = New(mass); Run(s, 1); was = P(s, "lock"); h = s.Grab("lock", 200, 380); s.Drag(h, 300, 340); Run(s, 1); s.Drop(h, true); v = P(s, "lock"); Equal("one bend" + n, s.Bends, 1); s.Update(1 / 120f); Ok("no jump" + n, Most(P(s, "lock"), v) < 3, $"{Most(P(s, "lock"), v)}"); Run(s, 8); At("it stays as it was left" + n, Now(s, "lock", 200, 380), 300, 340, 6);
                v = P(s, "lock"); s.ResetPhysics(); Near("that is its place of rest" + n, Most(P(s, "lock"), v), 0, 1); s.Set("b.x", 50); Run(s, 8); Near("and it goes with the figure" + n, Now(s, "lock", 200, 380).x, 350, 6); s.Set("b.x", 0); Run(s, 8);
                h = s.Grab("lock", Now(s, "lock", 200, 380).x, Now(s, "lock", 200, 380).y); s.Drag(h, 120, 350); Run(s, 1); s.Drop(h, true); Run(s, 8); At("bent again" + n, Now(s, "lock", 200, 380), 120, 350, 6); Ok("taken back" + n, s.Unbend() && s.Bends == 1); var b4 = P(s, "lock"); s.Update(1 / 120f); Ok("smoothly" + n, Most(P(s, "lock"), b4) < 8, $"{Most(P(s, "lock"), b4)}"); Run(s, 8); Near("to the one before" + n, Most(P(s, "lock"), v), 0, 0.5f);
                Ok("and all of it" + n, s.Unbend(true) && s.Bends == 0 && !s.Unbend()); Run(s, 8); Near("to how it was drawn" + n, Most(P(s, "lock"), was), 0, 0.2f);
            }
            s = New("", "'gravity':40"); s.Set("b.rot", 20); s.ResetPhysics(); h = s.Grab("lock", Now(s, "lock", 200, 380).x, Now(s, "lock", 200, 380).y); s.Drag(h, 260, 340); Run(s, 1); s.Drop(h, true); Run(s, 8); At("weight does not pull it out", Now(s, "lock", 200, 380), 260, 340, 8);

            // ---- with cuts and outfits ----
            s = New(); h = s.Grab("lock", 200, 380); s.Drag(h, 300, 340); Run(s, 0.5f); s.Drop(h, true); int p = s.Grab("wide", 600, 450, 100); s.Drag(p, 630, 450); s.Update(1 / 60f); Run(s, 3); v = P(s, "lock"); var w2 = P(s, "wide");
            var more = s.Rig.With(J("{'wooraOutfit':1,'name':'cap','bones':{'z':{'parent':'b','at':[200,90]}},'layers':[{'name':'cap','bind':'z','at':[180,60],'behind':'lock'}]}").Replace("'behind'", "\"behind\"").Replace("\"behind\":\"lock\"", "\"front\":\"shade\""), Image); Ok("an outfit", more.Ok, string.Join("\n", more.Issues)); s.Swap(more); Ok("bends and hands stay with another rig", Most(P(s, "lock"), v) < 0.01f && Most(P(s, "wide"), w2) < 0.01f && s.Hands == 1 && s.Drag(p, 640, 450)); s.Update(1 / 60f); Ok("and go on", s.Unbend() && s.Drop(p)); Run(s, 8); Near("back", Most(P(s, "wide"), plate), 0, 0);
            h = s.Grab("cap", 200, 80); s.Swap(more.Without("cap")); Ok("a hand on what is gone is empty", h > 0 && s.Hands == 0 && !s.Drag(h, 1, 1));
            s = New(); h = s.Grab("wide", 600, 450, 100); s.Drag(h, 640, 450); s.Update(1 / 60f); s.Drop(h, true); var hump = Now(s, "wide", 600, 450); s.Cut("wide", 400, 400, 800, 400); At("a cut leaves the bend", Now(s, "wide", 600, 450) is var q && !float.IsNaN(q.x) ? q : hump, hump.x, hump.y, 0.5f); Ok("and so does undoing it", s.Uncut() && s.Dented(Of(s, "wide")));
            s = New(); h = s.Grab("lock", 200, 380); s.Cut("lock", 100, 250, 260, 250); Ok("what is cut off slips out of the hand", s.Hands == 0); s.Update(0.1f); Equal("and cannot be taken again", s.Grab("lock", 200, 385), 0);

            // ---- whatever is in front, mistakes ----
            s = New(); Ok("whatever is there", s.Grab((string)null, 600, 450) > 0 && s.Grab((string)null, 420, 600) == 0); Throws("no such layer", () => s.Grab("lokc", 0, 0), "lock"); Throws("no number", () => s.Grab("lock", float.NaN, 0), "finite"); Throws("no radius", () => s.Grab("lock", 0, 0, -1), "finite"); h = s.Grab("lock", 200, 380); Throws("no place", () => s.Drag(h, float.PositiveInfinity, 0), "finite");
            s = New(); for (int i = 0; i < 70; i++) { h = s.Grab("other", 350, 380); if (h == 0) { Ok("hand " + i, false); break; } s.Drag(h, 351, 380); s.Update(1 / 60f); s.Drop(h, true); s.Unbend(); s.ResetPhysics(); } for (int i = 0; i < 70; i++) { h = s.Grab("wide", 460 + 4 * i, 320, 20); s.Drop(h, true); } Equal("64 bends at most", s.Bends, 64);
        }
    }
}
