// What keys change in a layer by itself: place, size, turn, slant and colours.
using System;
using System.Linq;
using Woora.Cli;

namespace Woora.Tests
{
    static partial class Tests
    {
        static void MotionTests()
        {
            string J(string s) => s.Replace('\'', '"');
            // the picture is 100 x 100 at (100,100), so its middle is (150,150)
            string Body(string tracks = "", string layer = "", string more = "") => Bones + J(",'layers':[{'name':'L','image':'x.png','at':[100,100],'bind':'a','mesh':10" + layer + "},{'name':'M','image':'x.png','at':[100,100],'bind':'a'}]" + more + ",'clips':{'c':{'length':2,'loop':false,'tracks':{" + tracks + "}}}");
            (float x, float y) Goes(Skel s, float x, float y) { var l = s.Rig.Layers[0]; var r = l.Rest; int i = Enumerable.Range(0, l.Count).OrderBy(k => Math.Abs(r[2 * k] - x) + Math.Abs(r[2 * k + 1] - y)).First(); var v = s.Vertices(l); // moves are even, so two more vertices tell the rest
                int j = Enumerable.Range(0, l.Count).First(k => Math.Abs(r[2 * k + 1] - r[2 * i + 1]) < 1e-3f && Math.Abs(r[2 * k] - r[2 * i]) > 5), q = Enumerable.Range(0, l.Count).First(k => Math.Abs(r[2 * k] - r[2 * i]) < 1e-3f && Math.Abs(r[2 * k + 1] - r[2 * i + 1]) > 5); float a = (x - r[2 * i]) / (r[2 * j] - r[2 * i]), b = (y - r[2 * i + 1]) / (r[2 * q + 1] - r[2 * i + 1]);
                return (v[2 * i] + a * (v[2 * j] - v[2 * i]) + b * (v[2 * q] - v[2 * i]), v[2 * i + 1] + a * (v[2 * j + 1] - v[2 * i + 1]) + b * (v[2 * q + 1] - v[2 * i + 1])); }
            void Is(string what, (float x, float y) p, float x, float y) => Ok(what, Math.Abs(p.x - x) <= 0.01f && Math.Abs(p.y - y) <= 0.01f, $"got {p.x}, {p.y}, want {x}, {y}");
            Skel With(string body, params (string n, float v)[] set) { var q = Make(body); foreach (var (n, v) in set) q.Set(n, v); q.Update(0.01f); return q; }

            Is("moved", Goes(With(Body(), ("L.moveX", 12), ("L.moveY", -5)), 130, 170), 142, 165); Is("larger, about the middle", Goes(With(Body(), ("L.scaleX", 1), ("L.scaleY", -0.5f)), 170, 170), 190, 160); Is("turned clockwise", Goes(With(Body(), ("L.spin", 90)), 170, 150), 150, 170);
            Is("slanted to the right at the top", Goes(With(Body(), ("L.skew", 45)), 150, 130), 170, 130); Is("scaled first, then turned", Goes(With(Body(), ("L.scaleX", 1), ("L.spin", 90)), 170, 150), 150, 190); Is("its own pivot", Goes(With(Body(layer: ",'pivot':[100,100]"), ("L.spin", 90)), 120, 100), 100, 120);
            var s = With(Body(), ("L.moveX", 10), ("a.rot", 90)); Is("then the bone", Goes(s, 100, 100), 100, 110); var m = With(Body(), ("L.moveX", 10)); Ok("other layers stay", m.Vertices(m.Rig.Layers[1]).SequenceEqual(m.Rig.Layers[1].Rest));
            s = With(Body(more: ",'controls':{'u':{'range':[0,1],'drive':{}}},'lattices':{'g':{'by':'u','box':[100,100,200,100],'size':[2,1],'layers':['L'],'keys':[{'at':1,'move':{'2,*':[0,20]}}]}}"), ("L.moveX", 100), ("u", 1)); var far = Goes(s, 200, 150); Ok("before the lattice", Math.Abs(far.x - 300) < 0.1f && Math.Abs(far.y - 170) < 0.5f, $"{far}");

            // colours
            void Color(string what, Skel q, params float[] want) { q.Colors(q.Rig.Layers[0], out float r, out float g, out float b, out float x, out float y, out float z); var got = new[] { r, g, b, x, y, z }; Ok(what, got.Zip(want, (p, w) => Math.Abs(p - w) < 0.003f).All(o => o), string.Join(" ", got)); }
            Color("as drawn", With(Body()), 1, 1, 1, 0, 0, 0); s = Make(Body()); s.Set("L.color", "#ff8000"); s.Set("L.glow", "#003300"); s.Update(0.01f); Color("set", s, 1, 0.502f, 0, 0, 0.2f, 0); s.Set("L.color", null); s.Set("L.glow", null); s.Update(0.01f); Color("released", s, 1, 1, 1, 0, 0, 0);
            string fade = "'L.color':{'keys':[[0,'#ffffff','linear'],[1,'#800000','linear'],[2,'#ffffff']]},'L.glow, M.glow':{'stagger':0.5,'keys':[[0,'#000000','step'],[0.4,'#ffffff','step'],[0.6,'#000000']]}";
            s = Make(Body(fade)); s.Play("c"); s.Settle(0.5f); Color("half way", s, 0.751f, 0.5f, 0.5f, 1, 1, 1); s.Settle(1); Color("a key", s, 0.502f, 0, 0, 0, 0, 0); s.Colors(s.Rig.Layers[1], out _, out _, out _, out float late, out _, out _); Ok("stagger", late == 1, $"{late}");
            s = With(Body(more: ",'controls':{'hot':{'range':[0,1],'drive':{'L.color':'#ff0000','L.glow':'#330000'}}}"), ("hot", 0.5f)); Color("a control", s, 1, 0.5f, 0.5f, 0.1f, 0, 0);
            s = Make(Body("'L.color':{'base':'#808080'},'M.color':'#ff0000','M.scaleX':{'keys':[[0,0],[1,1,'outBack']]},'L.glow':{'pulse':{'at':[1],'shape':[[0,'#000000'],[0.1,'#ffffff'],[0.2,'#000000']]}}")); s.Play("c"); s.Settle(1.1f); Color("base and pulse", s, 0.502f, 0.502f, 0.502f, 1, 1, 1);

            // the renderer: 200, 0, 0 at half alpha. Colours change, the alpha does not
            byte[] Px(params (string n, string c)[] set) { var r = Load(Body()); var q = new Skel(r); foreach (var (n, c) in set) q.Set(n, c); q.Set("M.alpha", -1); q.Update(0.01f); var p = new Raster(r, i => Img).Draw(q, new View { W = 400, H = 400, Scale = 1 }, null); return p.Px.Skip(4 * (150 * 400 + 150)).Take(4).ToArray(); }
            void Pixel(string what, byte[] got, params int[] want) => Ok(what, got.Zip(want, (g, w) => Math.Abs(g - w) <= 1).All(o => o), string.Join(" ", got)); Pixel("drawn", Px(), 200, 0, 0, 128); Pixel("multiplied", Px(("L.color", "#80ffff")), 100, 0, 0, 128); Pixel("lit", Px(("L.glow", "#003340")), 200, 51, 64, 128); Pixel("a white flash", Px(("L.glow", "#ffffff")), 255, 255, 255, 128); Pixel("all black", Px(("L.color", "#000000")), 0, 0, 0, 128);

            Error("not a colour", Body("'L.color':{'keys':[[0,'red'],[1,'#ffffff']]}"), "clips.c.tracks.L.color.keys[0]", "expected a colour"); Error("a number for a colour", Body("'L.color':0.5"), "clips.c.tracks.L.color", "#rrggbb"); Error("a wave of colours", Body("'L.color':{'wave':[[1,1,0]]}"), "clips.c.tracks.L.color.wave", "r, g, b");
            Error("colour and number in one track", Body("'L.color, L.alpha':'#ffffff'"), "clips.c.tracks.L.color, L.alpha", "cannot share"); Error("two tracks for one channel", Body("'L.color':'#ffffff','L.r':0"), "clips.c.tracks.L.r", "already has a track"); Error("a control that gives a number", Body(more: ",'controls':{'k':{'drive':{'L.color':1}}}"), "controls.k.drive.L.color", "is a colour");
            Error("an unknown key", Body("'L.color':{'kes':[]}"), "clips.c.tracks.L.color", "known keys"); Ok("told once", Load(Body("'L.color':{'keys':[[0,'red'],[1,'#ffffff']]}")).Issues.Count == 1);
            string Says2(Action a) { try { a(); return ""; } catch (ArgumentException e) { return e.Message; } } Ok("set says why", Says2(() => Make(Body()).Set("L.color", "red")).Contains("#rrggbb") && Says2(() => Make(Body()).Set("X.color", "#ffffff")).Contains("name a layer"));
        }
    }
}
