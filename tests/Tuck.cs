// Tops that go into trousers.
using System;
using System.Collections.Generic;
using System.Linq;
using Woora.Cli;

namespace Woora.Tests
{
    static partial class Tests
    {
        static void TuckTests()
        {
            string J(string s) => s.Replace('\'', '"');
            // a shirt of 200 x 240 with an outline of 6, wider than the trousers of 120 under it
            Picture Cloth2(int w, int h, int edge) { var p = new Picture(w, h); for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { int i = 4 * (y * w + x); bool line = x < edge || x >= w - edge; p.Px[i] = (byte)(line ? 0 : 200); p.Px[i + 1] = (byte)(line ? 0 : 200); p.Px[i + 3] = 255; } return p; }
            var pictures = new Dictionary<string, Picture> { ["shirt.png"] = Cloth2(200, 240, 6), ["print.png"] = Cloth2(80, 40, 0), ["pants.png"] = Cloth2(120, 150, 0), ["skirt.png"] = Cloth2(140, 150, 0), ["body.png"] = Cloth2(60, 300, 0), ["coat.png"] = Cloth2(210, 250, 0) };
            const string Top = "'top':{'default':null,'options':{'shirt':{'show':['shirt','print'],'tuck':['shirt','print']}}}", Bottom = "'bottom':{'default':null,'options':{'pants':{'show':['pants'],'waist':[[140,200],[260,200]]},'skirt':{'show':['skirt'],'waist':{'line':[[130,190],[270,190]],'layers':['skirt']}}}}";
            string Doc(string skins = Top + "," + Bottom, string layers = "'body pants skirt shirt print'", string more = "", string bind = "'b'") => J("{'woora':1,'canvas':[400,400],'bones':{'b':{'at':[200,390]}},'chains':{'hem':{'parent':'b','path':[[200,220],[200,290]],'bones':3}},'layers':[" + string.Join(",", layers.Trim('\'').Split(' ').Select(n =>
                "{'name':'" + n + "','bind':" + (n == "shirt" ? bind : "'b'") + ",'at':" + (n == "shirt" ? "[100,50]" : n == "print" ? "[160,100]" : n == "pants" ? "[140,200]" : n == "skirt" ? "[130,190]" : n == "coat" ? "[95,45]" : "[170,60]") + "}")) + "],'skins':{" + skins + "}" + more + "}");
            Rig Read(string doc) => Rig.Load(doc, n => pictures[n].Alpha());
            Skel New(string doc) { var r = Read(doc); if (!r.Ok) throw new Exception(string.Join("\n", r.Issues)); return new Skel(r); }
            Layer Of(Skel q, string n) => q.Rig.Layers.Find(l => l.Name == n);
            bool AsDrawn(Skel q, string n) { var l = Of(q, n); return q.Vertices(l).SequenceEqual(l.Rest); }

            // ---- what is put on later goes over ----
            var s = New(Doc()); s.Wear("top", "shirt"); Ok("a top alone is as drawn", AsDrawn(s, "shirt") && !s.Tucked("top"));
            s.Wear("bottom", "pants"); Ok("trousers after the shirt take it in", s.Tucked("top")); Same("at once behind them", Drawn(s), "body shirt print pants skirt"); Ok("and gathered", !AsDrawn(s, "shirt"));
            s = New(Doc()); s.Wear("bottom", "pants"); s.Wear("top", "shirt"); Ok("a shirt after the trousers goes over", !s.Tucked("top") && AsDrawn(s, "shirt")); Same("as the rig has it", Drawn(s), "body pants skirt shirt print"); Ok("which is no new order", s.OrderVersion == 0);
            s.Wear("bottom", "skirt"); Ok("a change of the bottom alone takes it in", s.Tucked("top")); Same("behind the skirt", Drawn(s), "body pants shirt print skirt");
            s.Wear("bottom", "skirt"); s.Wear("top", "shirt"); Ok("wearing the same again changes nothing", s.Tucked("top")); s.Wear("top", null); s.Wear("top", "shirt"); Ok("off and on again does", !s.Tucked("top"));
            s.Wear("bottom", null); Ok("nothing to go into", !s.Tucked("top") && AsDrawn(s, "shirt")); Same("the rig's order again", Drawn(s), "body pants skirt shirt print");

            // ---- the game decides ----
            s = New(Doc()); s.Wear("bottom", "pants"); s.Wear("top", "shirt"); int v = s.OrderVersion; s.Tuck("top", true); Ok("told to go in", s.Tucked("top") && s.OrderVersion == v + 1); s.Tuck("top", true); Ok("twice is once", s.OrderVersion == v + 1);
            s.Wear("bottom", "skirt"); s.Tuck("top", false); Ok("told to hang over", !s.Tucked("top")); s.Wear("bottom", "pants"); Ok("whatever is put on", !s.Tucked("top")); s.Tuck("top", null); Ok("until it is left to the clothes again", s.Tucked("top"));
            Throws("nothing to tuck", () => s.Tuck("bottom", true), "can be tucked in"); Throws("no such group", () => s.Tuck("tpo", true), "no skin group");

            // ---- at the start it is as the layers lie ----
            string Dressed2(string order) => Doc((Top + "," + Bottom).Replace("'default':null,", ""), order); s = New(Dressed2("'body pants skirt shirt print'")); Ok("drawn over", !s.Tucked("top"));
            s = New(Dressed2("'body shirt print pants skirt'")); Ok("drawn inside", s.Tucked("top") && s.OrderVersion == 0); s.Tuck("top", false); Same("taken out", Drawn(s), "body pants shirt print skirt");

            // ---- the shape ----
            s = New(Doc()); s.Wear("top", "shirt"); s.Wear("bottom", "pants"); var shirt = Of(s, "shirt"); var p = s.Vertices(shirt); float low = 0, left = 400, right = 0, up = 0;
            for (int i = 0; i < shirt.Count; i++) { if (shirt.Rest[2 * i + 1] <= 200 - 0.6f * 120) up += Math.Abs(p[2 * i] - shirt.Rest[2 * i]) + Math.Abs(p[2 * i + 1] - shirt.Rest[2 * i + 1]); low = Math.Max(low, p[2 * i + 1]); if (p[2 * i + 1] > 200) { left = Math.Min(left, p[2 * i]); right = Math.Max(right, p[2 * i]); } }
            Near("nothing moves far above the waist", up, 0, 0); Ok("the hem is pressed up", low < 216, $"{low}"); Ok("and brought in", left > 125 && right < 275, $"{left}..{right}"); Near("evenly", left + right, 400, 1);
            var rows = Enumerable.Range(0, shirt.Count).Where(i => Math.Abs(shirt.Rest[2 * i + 1] - 180) < 8).GroupBy(i => shirt.Rest[2 * i + 1]).ToList(); Ok("no fold", rows.All(r => { var x = r.OrderBy(i => shirt.Rest[2 * i]).Select(i => p[2 * i]).ToArray(); return x.Zip(x.Skip(1), (a, b) => b > a).All(b => b); }));

            // the outline is as wide as it was drawn, all the way down to the waist
            var raster = new Raster(s.Rig, n => pictures[n]) { Only = new HashSet<string> { "shirt" } }; float thin = 99, thick = 0, off = 0;
            Picture pic = raster.Draw(s, new View { W = 400, H = 400, Scale = 4 }, null);
            for (int y = 140; y <= 196; y += 4)
            {
                int[] Line2(int row) { int a = 0; while (a < 1600 && pic.Px[4 * (row * 1600 + a) + 3] < 128) a++; int b = a; while (b < 1600 && pic.Px[4 * (row * 1600 + b)] < 100) b++; return new[] { a, b }; }
                var here = Line2(4 * y); float slope = (Line2(4 * y + 8)[0] - Line2(4 * y - 8)[0]) / 16f, wide = (here[1] - here[0]) / 4f / MathF.Sqrt(1 + slope * slope); thin = Math.Min(thin, wide); thick = Math.Max(thick, wide); if (y == 196) off = here[0] / 4f - 140;
            }
            Ok("the outline keeps its width", thin > 4.8f && thick < 7.5f, $"{thin:0.0}..{thick:0.0}, drawn 6"); Near("and meets the end of the waist", off, 0, 4);

            // a print stays on its shirt: both follow one rule
            var print = Of(s, "print"); var q2 = s.Vertices(print); float apart = 0; for (int i = 0; i < print.Count; i++) { float x = print.Rest[2 * i], y = print.Rest[2 * i + 1]; int n = Enumerable.Range(0, shirt.Count).OrderBy(k => Math.Abs(shirt.Rest[2 * k] - x) + Math.Abs(shirt.Rest[2 * k + 1] - y)).First(); if (Math.Abs(shirt.Rest[2 * n] - x) + Math.Abs(shirt.Rest[2 * n + 1] - y) < 5) apart = Math.Max(apart, Math.Abs(q2[2 * i] - x - (p[2 * n] - shirt.Rest[2 * n]))); } Ok("the print goes along", apart < 4, $"{apart}");

            // ---- a hem that swings stands still inside ----
            s = New(Doc(bind: "{'base':'b','chains':['hem'],'fade':40}")); s.Wear("bottom", "pants"); s.Wear("top", "shirt"); s.Settle(); float Swing() { float m = 0; var bone = s.Rig.Bones.Find(b => b.Name == "hem_3"); for (int i = 0; i < 40; i++) { s.Moved(i < 20 ? 8 : -8, 0); s.Update(1 / 60f); m = Math.Max(m, MathF.Abs(MathF.Atan2(s.World[bone.Index].B, s.World[bone.Index].A))); } return m; }
            Ok("the hem swings outside", Swing() > 0.02f); s.Tuck("top", true); s.Update(0); Near("and not inside", Swing(), 0, 1e-4f); Ok("the bones say so", !s.Active(s.Rig.Bones.Find(b => b.Name == "hem_1"))); s.Tuck("top", false); s.Update(0); Ok("and swings again", Swing() > 0.02f);

            // ---- with clips that change the order ----
            s = New(Doc(more: ",'clips':{'c':{'length':2,'order':[[0,{}],[1,{'body':{'front':'print'}}]],'tracks':{}}}")); s.Wear("top", "shirt"); s.Wear("bottom", "pants"); s.Play("c"); s.Settle(0.5f); Same("first key", Drawn(s), "body shirt print pants skirt"); s.Settle(1.5f); Same("second key", Drawn(s), "shirt print pants skirt body");
            s.Update(0.1f); s.Settle(0.1f); s.Settle(1.1f); s.Settle(); var cloth = Of(s, "shirt"); long bytes = GC.GetAllocatedBytesForCurrentThread(); for (int i = 0; i < 300; i++) { s.Update(1 / 60f); s.Vertices(cloth); } Ok("playing allocates nothing", GC.GetAllocatedBytesForCurrentThread() == bytes);

            // ---- two waists: the last one put on has it ----
            const string Belt = ",'over':{'default':null,'options':{'skirt':{'show':['skirt'],'waist':[[130,190],[270,190]]}}}"; s = New(Doc(Top + ",'bottom':{'default':null,'options':{'pants':{'show':['pants'],'waist':[[140,200],[260,200]]}}}" + Belt)); s.Wear("top", "shirt"); s.Wear("bottom", "pants"); var one = (float[])s.Vertices(Of(s, "shirt")).Clone(); s.Wear("over", "skirt"); var two = s.Vertices(Of(s, "shirt")); Ok("the outer waist shapes it", !one.SequenceEqual(two)); Same("behind both", Drawn(s), "body shirt print pants skirt"); s.Wear("over", null); Ok("and gives it back", one.SequenceEqual(s.Vertices(Of(s, "shirt"))));

            // ---- an outfit file ----
            s = New(Doc()); s.Wear("top", "shirt"); s.Wear("bottom", "pants"); string extra = J("{'wooraOutfit':1,'name':'winter','layers':[{'name':'coat','front':'print','at':[95,45],'bind':'b'}],'skins':{'top':{'options':{'coat':{'show':['coat'],'tuck':['coat']}}}}}");
            var more2 = s.Rig.With(extra, n => pictures[n].Alpha()); Ok("outfit with a tuck", more2.Ok, string.Join(" | ", more2.Issues)); s.Swap(more2); Ok("still tucked in after a swap", s.Tucked("top") && !AsDrawn(s, "shirt")); s.Wear("top", "coat"); Ok("the new coat goes over", !s.Tucked("top")); s.Wear("bottom", "skirt"); Ok("and into the skirt", s.Tucked("top"));
            s.Tuck("top", false); s.Swap(s.Rig.Without("winter")); Ok("what the game said is kept", !s.Tucked("top"));

            // ---- the same from an atlas ----
var real = Read(Doc()); var packed = Atlas.Load(Atlas.Pack(real, n => pictures[n].Px).ToJson()).LoadRig(Doc()); Ok("the same from an atlas", packed.Ok && real.Layers.Zip(packed.Layers, (a, b) => a.Tucks.Count == b.Tucks.Count && a.Tucks.Zip(b.Tucks, (x, y) => x.At.SequenceEqual(y.At) && x.Dx.SequenceEqual(y.Dx) && x.Dy.SequenceEqual(y.Dy)).All(e => e)).All(e => e) && real.Layers.Sum(l => l.Tucks.Count) == 4);

            // ---- messages ----
            void Bad(string what, string doc, string path, string says) { var r = Read(doc); Ok(what, r.Issues.Any(i => i.Level == "error" && i.Path == path && (i.Message + i.Hint).Contains(says)), "got: " + string.Join(" | ", r.Issues)); }
            string T(string tuck) => Doc("'top':{'options':{'shirt':{'show':['shirt'],'tuck':" + tuck + "}}}," + Bottom); string W(string waist) => Doc(Top + ",'bottom':{'options':{'pants':{'show':['pants'],'waist':" + waist + "}}}"); const string A = "skins.top.options.shirt.tuck", B = "skins.bottom.options.pants.waist";
            Bad("a layer that is not shown", T("['print']"), A, "not shown by this option"); Bad("no layer", T("[]"), A, "names no layer"); Bad("unknown layer", T("['shrit']"), A + "[0]", "did you mean \"shirt\""); Bad("unknown key", T("{'layers':['shirt'],'puf':3}"), A, "unknown key"); Bad("layers missing", T("{'puff':3}"), A + ".layers", "required");
            Bad("one place", W("[[140,200]]"), B, "at least 2"); Bad("from right to left", W("[[260,200],[140,200]]"), B, "left to right"); Bad("no line", W("{'layers':['pants']}"), B + ".line", "required");

            // ---- check ----
            List<string> Say(string doc) { var l = new List<string>(); Program.CheckTucks(Read(doc), n => pictures[n], (at, m, hint) => l.Add($"{at}: {m}")); return l; }
            Same("nothing to say", string.Join(" | ", Say(Doc())), ""); Ok("nothing to go into", Say(Doc(Top)).Single().Contains("nothing to go into")); Ok("nothing goes in", Say(Doc(Bottom)).Count == 2);
            Ok("something between them", Say(Doc(layers: "'pants skirt body shirt print'")).Any(m => m.Contains("\"body\" lies between"))); Ok("a waist above the trousers", Say(Doc(Top + ",'bottom':{'default':null,'options':{'pants':{'show':['pants'],'waist':[[140,150],[260,150]]}}}")).Any(m => m.StartsWith(B) && m.Contains("still shows below")));
        }
    }
}
