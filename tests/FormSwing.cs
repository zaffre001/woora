// Forms that read how far a chain swings, and forms whose place on the grid is on a spring.
using System;
using System.Linq;
using Woora.Cli;

namespace Woora.Tests
{
    static partial class Tests
    {
        static void FormSwingTests()
        {
            string J(string s) => s.Replace('\'', '"');
            // a rope on bone a, and a picture on bone z, which never moves. The form takes its point p as many px to the right as its value says
            const string Keys = "'points':{'p':[130,130]},'radius':40,'keys':[{'at':40,'move':{'p':[40,0]}},{'at':-40,'move':{'p':[-40,0]}}]", Swing = "'by':{'swing':'c'},", Lag = "'spring':{'freq':2,'damping':0.1},", Plain = "'freq':2,'damping':0.5,'soft':1";
            const string Controls = "'turn':{'range':[-60,60],'drive':{}},'nod':{'range':[-10,10],'drive':{}}";
            string Doll(string form, string spring = Plain, int links = 1, string more = "", string with = "", string path = "[[200,100],[200,200]]") => J("'bones':{'a':{'at':[200,100]},'z':{'at':[100,202]}" + with + "},'chains':{'c':{'parent':'a','path':" + path + ",'bones':" + links + ",'spring':{" + spring + "}}},'layers':[{'name':'L','at':[101,101],'bind':'z','mesh':6}],'controls':{" + Controls + "},'forms':{'f':{'layers':['L']," + form + "}}" + more);
            float[] Goes(Skel s) { s.FormPoint(s.Rig.Forms[0], 0, out float x, out float y); return new[] { x, y }; } float Went(Skel s) => Goes(s)[0];
            float Turned(Skel s, int i = 0) { var b = s.Rig.Bones[s.Rig.Chains[0].First + i]; var m = s.World[b.Index]; return MathF.Atan2(m.B, m.A) * 180 / MathF.PI; }
            void Run(Skel s, int steps, Action<int> each = null) { for (int i = 0; i < steps; i++) { each?.Invoke(i); s.Update(Skel.Step); } }
            float Off(Skel p, Skel q) => p.Rig.Layers.Zip(q.Rig.Layers, (a, b) => p.Vertices(a).Zip(q.Vertices(b), (u, v) => Math.Abs(u - v)).Max()).Max();

            // ---- how far a chain swings ----
            var s = Make(Doll(Swing + Keys, Plain + ",'hang':1", 3)); s.Settle(); var L = s.Rig.Layers[0]; Ok("a chain that hangs as drawn leaves the picture", s.Vertices(L).SequenceEqual(L.Rest));
            s.Set("a.rot", 10); s.Settle(); Near("hanging straight on a tilted parent is a swing", Went(s), -10, 1e-3f); int at = Enumerable.Range(0, L.Count).OrderBy(i => Math.Abs(L.Rest[2 * i] - 130) + Math.Abs(L.Rest[2 * i + 1] - 130)).First(); Near("and the picture follows", s.Vertices(L)[2 * at] - L.Rest[2 * at], -10, 0.01f);
            s = Make(Doll(Swing + Keys, Plain + ",'hang':0", 3)); s.Set("a.rot", 10); s.Set("c.rot", 12); s.Set("c_2.rot", 7); s.Settle(); Near("what .rot bends is no swing", Went(s), 0, 1e-3f);
            s = Make(Doll(Swing + Keys, Plain + ",'hang':0.3", 4)); s.Settle(); float worst = 0, far = 0;
            Run(s, 300, i => { s.Set("a.x", 40 * MathF.Sin(i * 0.1f)); var p = At(s, "c_1", 200, 100); var t = At(s, "c_4", 200, 200); float line = MathF.Atan2(p[0] - t[0], t[1] - p[1]) * 180 / MathF.PI; worst = Math.Max(worst, Math.Abs(line - s.SwingOf(s.Rig.Chains[0]))); far = Math.Max(far, Math.Abs(line)); });
            Ok("a straight chain: the turn of the line from root to tip", worst < 0.01f && far > 10, $"{worst} of {far}");
            s = Make(Doll(Swing + Keys, Plain + ",'hang':1", 1)); s.Set("a.rot", 170); s.Settle(); Near("nearly over", s.SwingOf(s.Rig.Chains[0]), -170, 0.01f); s.Set("a.rot", 190); s.Settle(); Near("the short way round", s.SwingOf(s.Rig.Chains[0]), 170, 0.01f); Near("past the last key its look stays", Went(s), 40, 0);

            // mix, Off and Hold
            s.Set("a.rot", 20); s.Settle(); s.Set("c.mix", -0.5f); s.Update(0); Near("half mixed is half the swing", Went(s), -10, 1e-3f); s.Set("c.mix", -1); s.Update(0); Near("mixed out", Went(s), 0, 0); s.Set("c.mix", 0); s.Physics = SkelPhysics.Off; s.Update(0); Near("Off", Went(s), 0, 0); Run(s, 5); Near("and stays", Went(s), 0, 0);
            s.Physics = SkelPhysics.Run; s.Settle(); Run(s, 20, i => s.Moved(4, 0)); s.Physics = SkelPhysics.Hold; Run(s, 2); float held = Went(s); worst = 0; Run(s, 100, i => { s.Moved(-5, 3); s.Set("a.rot", 20 - i / 10f); worst = Math.Max(worst, Math.Abs(Went(s) - held)); }); Ok("Hold keeps the look", worst < 0.11f && Math.Abs(held + 20) > 2, $"{worst} around {held}");

            // drawn between the steps as the chain itself is
            s = Make(Doll(Swing + Keys)); s.Settle(); worst = 0; float t0 = 0; foreach (float dt in Enumerable.Range(0, 200).Select(i => i % 3 == 0 ? 0.001f : i % 3 == 1 ? 0.013f : 0.02f)) { t0 += dt; s.Set("a.x", 30 * MathF.Sin(9 * t0)); s.Update(dt); worst = Math.Max(worst, Math.Abs(Went(s) - Turned(s))); } Near("together with the chain at any frame time", worst, 0, 1e-3f);

            // with a control as the second one
            string grid = "'by':[{'swing':'c'},'nod'],'points':{'p':[130,130]},'radius':40,'keys':[{'at':[40,0],'move':{'p':[40,0]}},{'at':[0,10],'move':{'p':[0,10]}},{'at':[40,10],'move':{'p':[20,30]}}]";
            s = Make(Doll(grid, Plain + ",'hang':1")); s.Set("a.rot", -20); s.Set("nod", 5); s.Settle(); var g = Goes(s); Near("middle of the cell, x", g[0], (40 + 20) / 4f, 1e-3f); Near("middle of the cell, y", g[1], (10 + 30) / 4f, 1e-3f); Ok("names", s.Rig.Forms[0].By.SequenceEqual(new[] { "swing c", "nod" }));

            // in other clothes the chain is off
            string skins = ",'skins':{'o':{'default':null,'options':{'on':{'with':['c']}}}}"; s = Make(Doll(Swing + Keys, Plain + ",'hang':1", 2, skins)); s.Set("a.rot", 30); s.Settle(); Ok("a chain that is off does not swing", s.Vertices(s.Rig.Layers[0]).SequenceEqual(s.Rig.Layers[0].Rest));
            s.Wear("o", "on"); s.Update(0); Near("put on it hangs at once", Went(s), -30, 0.01f); s.Wear("o", null); s.Update(0); Near("and off again", Went(s), 0, 0);

            // ---- a spring ----
            string late = "'by':'turn'," + Lag + Keys; float z = 0.1f, ring = MathF.Sqrt(1 - z * z), peak = 0, peakAt = 0;
            s = Make(Doll(late)); s.Settle(); Ok("a spring at rest leaves the picture", s.Vertices(s.Rig.Layers[0]).SequenceEqual(s.Rig.Layers[0].Rest)); s.Set("turn", 10); s.Update(0); Near("nothing moves before time passes", Went(s), 0, 0);
            for (int i = 1; i <= 60; i++) { s.Update(Skel.Step); s.Update(0); if (Went(s) > peak) { peak = Went(s); peakAt = i * Skel.Step; } } Near("overshoot", peak / 10 - 1, MathF.Exp(-MathF.PI * z / ring), 0.04f); Near("half a period later", peakAt, 1 / (4 * ring), 0.02f); Run(s, 2000); Near("it arrives", Went(s), 10, 1e-3f);
            s.Set("turn", 40); Run(s, 30); Ok("overshoot holds the last key", Went(s) == 40, $"{Went(s)}"); s.Settle(); Near("Settle", Went(s), 40, 0); s.Set("turn", -13); s.ResetPhysics(); Near("ResetPhysics", Went(s), -13, 0); s.Moved(9000, 0); s.Turned(170, 0, 0); Run(s, 50); Near("a teleport is none of its business", Went(s), -13, 0);
            var bare = Make(Doll("'by':'turn'," + Keys)); s = Make(Doll(late)); foreach (var q in new[] { s, bare }) { q.Set("turn", 7); q.Update(0); } Near("before the first step it is where it should be", Off(s, bare), 0, 0);

            // Off follows at once, Hold keeps what it is behind, and neither jolts
            s = Make(Doll(late)); s.Settle(); s.Set("turn", 20); Run(s, 10); s.Physics = SkelPhysics.Off; s.Update(0); Near("Off has no spring", Went(s), 20, 0); s.Set("turn", 8); s.Update(0); Near("not at all", Went(s), 8, 0); Run(s, 3); s.Physics = SkelPhysics.Run; Run(s, 3); Near("and Run starts from there", Went(s), 8, 1e-3f);
            s = Make(Doll(late)); s.Settle(); s.Set("turn", 20); Run(s, 12); s.Physics = SkelPhysics.Hold; Run(s, 2); held = Went(s); Ok("held on the way", held > 5 && held < 19, $"{held}"); Run(s, 100); Near("Hold stays", Went(s), held, 1e-4f); s.Set("turn", 15); Run(s, 2); Near("Hold goes along with its value", Went(s), held - 5, 1e-4f); s.Set("turn", 20); Run(s, 2);
            s.Physics = SkelPhysics.Run; float was = Went(s), kick = 0, v0 = 0; Run(s, 60, i => { float v = Went(s) - was; kick = Math.Max(kick, Math.Abs(v - v0)); v0 = v; was += v; }); Ok("no jolt from Hold back to Run", kick < 0.2f && Math.Abs(was - held) > 1, $"{kick}"); s.Physics = SkelPhysics.Hold; s.Settle(); Near("Settle works while held", Went(s), 20, 1e-3f);

            // clothes: what they change is there at once, and nothing else notices
            string dressed = "'by':'b.x'," + Lag + Keys, coat = ",'skins':{'o':{'default':null,'options':{'on':{'with':['b']}}}}", bone = ",'b':{'parent':'a','at':[150,150]}"; s = Make(Doll(dressed, Plain, 1, coat, bone)); s.Set("b.x", 12); s.Settle(); Near("off it has no channels", Went(s), 0, 0); s.Wear("o", "on"); s.Update(0); Near("clothes are not a movement", Went(s), 12, 0); Run(s, 60); Near("and leave no swing behind", Went(s), 12, 1e-4f);
            s = Make(Doll(late, Plain, 1, coat, bone)); var same = Make(Doll(late, Plain, 1, coat, bone)); foreach (var q in new[] { s, same }) { q.Settle(); q.Set("turn", 20); Run(q, 9); } s.Wear("o", "on"); worst = 0; for (int i = 0; i < 60; i++) { s.Update(Skel.Step); same.Update(Skel.Step); worst = Math.Max(worst, Off(s, same)); } Near("a spring under way goes on", worst, 0, 0);

            // a bone goes along, with the chain that hangs from it
            s = Make(J("'bones':{'a':{'at':[200,100]},'b':{'parent':'a','at':[130,130]}},'chains':{'h':{'parent':'b','path':[[130,130],[130,200]],'bones':2,'spring':{'freq':2}}},'controls':{" + Controls + "},'forms':{'f':{'by':'turn','bones':['b']," + Lag + Keys + "}}")); s.Settle(); s.Set("turn", 30); worst = 0; far = 0;
            Run(s, 60, i => { worst = Math.Max(worst, Math.Abs(At(s, "b", 130, 130)[0] - 130 - Went(s)) + Math.Abs(At(s, "h_1", 130, 130)[0] - 130 - Went(s))); far = Math.Max(far, 130 + Went(s) - At(s, "h_2", 130, 200)[0]); }); Ok("a bone on the spring, and hair behind it", worst < 1e-3f && far > 5, $"{worst} {far}");

            // ---- both: loops close, the frame rate does not matter, nothing is allocated, everything allowed is stable ----
            string clip = ",'clips':{'i':{'length':3,'tracks':{'a.rot':{'wave':[[12,1,0]]},'a.x':{'wave':[[20,2,0.2]]},'wind':{'noise':{'amp':1,'cycles':[1,4],'seed':3}},'nod':{'wave':[[8,1,0.4]]},'c.mix':{'base':-0.2,'wave':[[0.2,1,0]]}}}}", both = Doll(grid.Replace("'radius'", "'spring':{'freq':1.5,'damping':0.3},'radius'"), "'freq':1.5,'damping':0.2,'stretch':0.5,'wind':15", 3, clip);
            s = Make(both); s.Play("i"); s.Settle(); var start = Goes(s); float lo = 0, hi = 0; for (int i = 0; i < 90; i++) { s.Update(1 / 30f); lo = Math.Min(lo, Went(s)); hi = Math.Max(hi, Went(s)); } g = Goes(s); Ok("the loop closes", Math.Abs(g[0] - start[0]) + Math.Abs(g[1] - start[1]) < 0.01f && hi - lo > 3, $"{g[0] - start[0]}, {g[1] - start[1]} of {hi - lo}");
            Skel At2(int fps) { var q = Make(both); q.Play("i"); q.Settle(); for (int i = 0; i < 2 * fps; i++) { q.Moved(120f / fps, 0); q.Update(1f / fps); } return q; } Near("same at 50 and 144 fps", Off(At2(50), At2(144)), 0, 0.05f); Near("same at 60 and 120 fps", Off(At2(60), At2(120)), 0, 0.05f); Near("same every time", Off(At2(60), At2(60)), 0, 0);
            s.Update(0.02f); s.ResetPhysics(); long before = GC.GetAllocatedBytesForCurrentThread(); for (int i = 0; i < 100; i++) { s.Moved(3, 1); s.Update(0.02f); s.Vertices(s.Rig.Layers[0]); s.ResetPhysics(); } Near("no allocation", GC.GetAllocatedBytesForCurrentThread() - before, 0, 0);
            int wild = 0; foreach (string f in new[] { "0.25", "3", "12" }) foreach (string d in new[] { "0", "0.5", "3" }) { s = Make(Doll("'by':'turn','spring':{'freq':" + f + ",'damping':" + d + "},'points':{'p':[130,130]},'radius':40,'keys':[{'at':1000000,'move':{'p':[1000000,0]}},{'at':-1000000,'move':{'p':[-1000000,0]}}]")); s.Settle(); worst = 0; Run(s, 3000, i => { s.Set("turn", i / 5 * 7919 % 121 - 60); worst = Math.Max(worst, Math.Abs(Went(s))); }); if (!(worst < (d == "0" ? 3000 : 400))) wild++; } Near("stable for every spring", wild, 0, 0);

            // ---- the command line ----
            s = Make(Doll(grid)); Ok("the looks that no control shows", Program.Corners(s.Rig).Select(c => string.Join(" ", c)).SequenceEqual(new[] { "(swing c, 40)", "(swing c, 40) (nod, 10)" }), string.Join(" | ", Program.Corners(s.Rig).Select(c => string.Join(" ", c)))); s.HoldSwing(s.Rig.Chains[0], 40); s.Settle(); Near("a look can be shown", Went(s), 40, 0);

            // ---- messages ----
            void Bad(string what, string form, string path, string says) => Error(what, Doll(form), path, says);
            Ok("nothing to say about a good one", Load(Doll(Swing + Lag + Keys)).Issues.Count == 0 && Load(Doll(Swing + "'spring':{}," + Keys)).Issues.Count == 0, string.Join(" | ", Load(Doll(Swing + Lag + Keys)).Issues));
            Bad("misspelled chain", "'by':{'swing':'cc'}," + Keys, "forms.f.by.swing", "did you mean \"c\""); Bad("no chain", "'by':[{'swing':7},'nod']," + grid.Substring(grid.IndexOf("'points'")), "forms.f.by[0].swing", "expected text"); Bad("nothing to read", "'by':{}," + Keys, "forms.f.by.swing", "swing is required"); Bad("misspelled swing", "'by':{'swign':'c'}," + Keys, "forms.f.by", "unknown key \"swign\"");
            Bad("a chain's name alone", "'by':'c'," + Keys, "forms.f.by", "{ \"swing\": \"c\" }"); Bad("the same swing twice", "'by':[{'swing':'c'},{'swing':'c'}]," + grid.Substring(grid.IndexOf("'points'")), "forms.f.by[1]", "twice"); Bad("bones after the pose", "'bones':['a']," + Swing + Keys, "forms.f.bones", "cannot move bones");
            Bad("spring as a number", "'by':'turn','spring':3," + Keys, "forms.f.spring", "{ freq, damping }"); Bad("unknown part of the spring", "'by':'turn','spring':{'frq':3}," + Keys, "forms.f.spring", "unknown key \"frq\""); Bad("freq out of range", "'by':'turn','spring':{'freq':0}," + Keys, "forms.f.spring.freq", "0.25..12"); Bad("damping out of range", "'by':'turn','spring':{'damping':4}," + Keys, "forms.f.spring.damping", "0..3");
            void Odd(string what, string form, string path, string says) { var r = Load(Doll(form)); Ok(what, r.Ok && r.Issues.Count == 1 && r.Issues[0].Path == path && (r.Issues[0].Message + r.Issues[0].Hint).Contains(says), "got: " + string.Join(" | ", r.Issues)); }
            Odd("the channel is not the swing", "'by':'c.swing'," + Keys, "forms.f.by", "{ \"swing\": \"c\" }"); Odd("more than half a turn", Swing + Keys.Replace("'at':40", "'at':200"), "forms.f.keys[0].at", "-180 to 180");
        }
    }
}
