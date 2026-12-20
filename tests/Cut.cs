// Cutting layers while they play.
using System;
using System.Collections.Generic;
using System.Linq;
using Woora.Cli;

namespace Woora.Tests
{
    static partial class Tests
    {
        static void CutTests()
        {
            string J(string s) => s.Replace('\'', '"'); void Equal(string what, int got, int want) => Ok(what, got == want, $"got {got}, want {want}");
            // hair of 100 x 300 that hangs from a head on a chain, dark at its border of 4, and a shade that is clipped into it. Empty for 20 pixels below
            Picture Cloth3(int w, int h, int edge, int full) { var p = new Picture(w, h); for (int y = 0; y < full; y++) for (int x = 0; x < w; x++) { int i = 4 * (y * w + x); bool line = x < edge || x >= w - edge || y < edge || y >= full - edge; p.Px[i] = (byte)(line ? 0 : 200); p.Px[i + 1] = (byte)(line ? 0 : 100); p.Px[i + 3] = 255; } return p; }
            var pictures = new Dictionary<string, Picture> { ["hair.png"] = Cloth3(100, 320, 4, 300), ["shade.png"] = Cloth3(60, 280, 0, 280), ["plate.png"] = Cloth3(100, 100, 0, 100), ["cap.png"] = Cloth3(40, 40, 0, 40) };
            string Doc(string cut = "'cut':{'ink':[151,150],'width':4},", string mesh = "", string more = "", string bind = "{'base':'b','chains':['c'],'fade':40}") => J("{'woora':1,'canvas':[400,600],'bones':{'b':{'at':[200,100]},'x':{'at':[200,500]}},'chains':{'c':{'parent':'b','path':[[200,110],[200,390]],'bones':4}},'layers':[" +
                "{'name':'hair'," + cut + mesh + "'bind':" + bind + ",'at':[150,100]},{'name':'shade','bind':{'base':'b','chains':['c'],'fade':40},'at':[170,110],'clip':'hair'},{'name':'plate','bind':'b','at':[20,20],'cut':{'root':[30,116]}}]" + more + ",'clips':{'sway':{'length':2,'tracks':{'wind':{'wave':[[20,1,0]]},'b.rot':{'wave':[[8,1,0]]}}}}}");
            AlphaImage Image(string n) => pictures[n].Alpha();
            Rig Read(string doc) { var r = Rig.Load(doc, Image); if (!r.Ok) throw new Exception(string.Join("\n", r.Issues)); return r; } Skel New(string doc) => new Skel(Read(doc));
            Layer Of(Skel q, string n) => q.Rig.Layers.Find(l => l.Name == n);
            double Size(Layer l, float[] p, bool loose = false) { double a = 0; for (int t = 0; t < l.Tris.Length; t += 3) if (l.Tris[t] >= l.Count - l.Loose == loose) { int i = 2 * l.Tris[t], j = 2 * l.Tris[t + 1], k = 2 * l.Tris[t + 2]; a += Math.Abs((p[j] - p[i]) * (double)(p[k + 1] - p[i + 1]) - (p[j + 1] - p[i + 1]) * (double)(p[k] - p[i])) / 2; } return a; }
            (float lo, float hi) Rows(Layer l, float[] p, bool loose = false) { var y = Enumerable.Range(0, l.Count).Where(i => i >= l.Count - l.Loose == loose).Select(i => p[2 * i + 1]).ToArray(); return (y.Min(), y.Max()); }

            // ---- through ----
            string bare = Doc("'cut':{},"); var s = New(bare); var whole = s.Rig; var was = Of(s, "hair"); int version = s.MeshVersion; double full = Size(was, s.Vertices(was));
            Equal("one piece comes off, and the shade on it along", s.Cut("hair", 100, 250, 300, 250), 1); var hair = Of(s, "hair"); var p = s.Vertices(hair); Ok("the players are told", s.MeshVersion > version && s.Rig != whole && s.Cuts == 1 && s.Pieces == 1);
            Near("what stays ends at the cut", Rows(hair, p).hi, 250, 0.01f); Near("what comes off starts there", Rows(hair, p, true).lo, 250, 0.01f); Near("nothing is lost", (float)(Size(hair, p) + Size(hair, p, true)), (float)full, 1);
            var shade = Of(s, "shade"); Near("the shade is cut along", Rows(shade, s.Vertices(shade)).hi, 250, 0.01f); Ok("the rig of others is as it was", whole.Layers[0] == was && was.Loose == 0 && new Skel(whole).Vertices(was).SequenceEqual(New(bare).Vertices(was)));
            float bottom = Rows(hair, p, true).hi; s.Update(0.1f); p = s.Vertices(hair); Ok("it falls", Rows(hair, p, true).hi > bottom + 2 && Math.Abs(Rows(hair, p).hi - 250) < 0.5f); var top = s.Vertices(Of(s, "shade")); Ok("with its shade", Rows(Of(s, "shade"), top, true).hi > 392);
            for (int i = 0; i < 400; i++) s.Update(1 / 60f); p = s.Vertices(hair); var low = Rows(hair, p, true); Ok("lies down along its length", low.hi - low.lo < 130, $"{low}"); var rest = p.ToArray(); s.Update(0.1f); Ok("and lies still", s.Vertices(hair).Skip(2 * (hair.Count - hair.Loose)).SequenceEqual(rest.Skip(2 * (hair.Count - hair.Loose))));
            var raster = new Raster(s.Rig, n => pictures[n]); var all = new View { W = 400, H = 600, Scale = 1 }; int Lowest(Picture q) { for (int y = q.H - 1; y >= 0; y--) for (int x = 0; x < q.W; x++) if (q.Px[4 * (y * q.W + x) + 3] > 127) return y; return -1; }
            int end = Lowest(raster.Draw(s, all, null)); Ok("on the lower edge, as far as it can be seen", end >= 595, $"{end}");
            s.Sweep(); Ok("swept", s.Pieces == 0 && Of(s, "hair").Loose == 0 && s.Cuts == 1); Near("the rest stays cut", Rows(Of(s, "hair"), s.Vertices(Of(s, "hair"))).hi, 250, 0.5f); Ok("undone", s.Uncut() && s.Rig == whole && s.Cuts == 0); Ok("only once", !s.Uncut());

            // ---- what misses, what ends inside, what meets ----
            s = New(bare); was = Of(s, "hair"); Equal("a stroke beside it", s.Cut("hair", 10, 250, 100, 250), 0); Ok("is no cut", s.Cuts == 0 && s.Rig.Layers[0].Count == was.Count);
            Equal("a stroke that ends inside", s.Cut("hair", 100, 250, 203, 251), 0); Ok("is a slit", s.Cuts == 1 && Of(s, "hair").Loose == 0); hair = Of(s, "hair"); p = s.Vertices(hair); Near("that loses nothing", (float)Size(hair, p), (float)full, 1);
            Equal("one from the other side that meets it", s.Cut("hair", 300, 250, 203, 251), 1); Near("cuts through", Rows(Of(s, "hair"), s.Vertices(Of(s, "hair"))).hi, 251, 0.6f); s.Uncut(); Ok("back to the slit", Of(s, "hair").Loose == 0 && s.Cuts == 1); s.Mend("hair"); Ok("mended", Of(s, "hair") == was && s.Cuts == 0);
            s = New(bare); Equal("a closed stroke cuts a hole", s.Cut("hair", 170, 200, 230, 200, 230, 260, 170, 260, 170, 200), 1); hair = Of(s, "hair"); p = s.Vertices(hair); Near("of its size", (float)Size(hair, p, true), 3600, 2); Near("and the rest stays", (float)Size(hair, p), (float)full - 3600, 2);
            s = New(bare); Equal("a zigzag", s.Cut("hair", 100, 200, 160, 300, 180, 200, 200, 300, 220, 200, 240, 300, 300, 200), 1); Equal("again further up", s.Cut("hair", 100, 180, 300, 180), 1); Equal("pieces add up", s.Pieces, 2);
            s = New(bare); Equal("a stroke that crosses itself", s.Cut("hair", 100, 200, 300, 300, 300, 200, 100, 300), 3); // left, right and below
            s = New(bare); was = Of(s, "hair"); var rnd = new Random(7); double sum = 0; int cuts = 0; for (int i = 0; i < 40; i++) { s.Cut("hair", Enumerable.Range(0, 2 * rnd.Next(2, 9)).Select(k => (float)(k % 2 == 0 ? 130 + rnd.NextDouble() * 140 : 80 + rnd.NextDouble() * 340)).ToArray()); hair = Of(s, "hair"); p = s.Vertices(hair); sum = Size(hair, p) + Size(hair, p, true); cuts = s.Cuts; }
            Near("any forty strokes lose no more than crumbs", (float)sum, (float)full, 200); Ok("all numbers are good", p.All(x => !float.IsNaN(x)) && hair.Tris.All(t => t >= 0 && t < hair.Count)); while (s.Uncut()) cuts--; Ok("all undone", cuts == 0 && Of(s, "hair") == was);

            // ---- which part stays ----
            s = New(bare); s.Cut("hair", 100, 130, 300, 130); Ok("the root stays, however short", Rows(Of(s, "hair"), s.Vertices(Of(s, "hair"))).hi < 131); s.Cut("plate", 0, 110, 200, 110); var plate = Of(s, "plate"); Ok("or the place that the rig names", Rows(plate, s.Vertices(plate)).lo > 109);
            s = New(Doc("", "", "", "'b'")); s.Cut("hair", 100, 250, 300, 250); Near("on one bone the larger part", Rows(Of(s, "hair"), s.Vertices(Of(s, "hair"))).lo, 250, 0.01f);

            // ---- moving ----
            s = New(bare); var q0 = new Skel(whole); was = Of(q0, "hair"); s.Cut("hair", 100, 250, 300, 250); s.Play("sway"); q0.Play("sway"); float apart = 0; hair = Of(s, "hair");
            for (int i = 0; i < 120; i++) { s.Update(1 / 60f); q0.Update(1 / 60f); var a = s.Vertices(hair); var b = q0.Vertices(was); for (int k = 0; k < hair.Count - hair.Loose; k++) for (int j = 0; j < was.Count; j++) if (hair.Rest[2 * k] == was.Rest[2 * j] && hair.Rest[2 * k + 1] == was.Rest[2 * j + 1]) apart = Math.Max(apart, Math.Abs(a[2 * k] - b[2 * j]) + Math.Abs(a[2 * k + 1] - b[2 * j + 1])); }
            Near("what stays moves as before", apart, 0, 1e-3f); s.Cut("hair", 100, 200, 300, 220); hair = Of(s, "hair"); p = s.Vertices(hair); int n = hair.Count - hair.Loose; Ok("the stroke goes through the bent picture", Enumerable.Range(0, n).All(i => p[2 * i + 1] < 220 + 1) && Enumerable.Range(0, n).Any(i => Math.Abs(p[2 * i + 1] - (200 + 0.1f * (p[2 * i] - 100))) < 1));
            for (int i = 0; i < 30; i++) s.Update(1 / 60f); long bytes = GC.GetAllocatedBytesForCurrentThread(); for (int i = 0; i < 200; i++) { s.Update(1 / 60f); s.Vertices(hair); } Ok("playing allocates nothing", GC.GetAllocatedBytesForCurrentThread() == bytes);

            // ---- what bends the layer bends the cut too: at a vertex that a cut has made, between its neighbours ----
            string bends = ",'warps':{'lift':{'from':[[150,200],[250,200]],'to':[[150,180],[250,190]],'follow':['hair']}},'shapes':{'wide':{'layers':['hair'],'points':[[150,250,-20,0],[250,250,20,0],[200,110,0,0]]}},'controls':{'k':{'range':[-1,1],'drive':{'x.x':1}}},'forms':{'f':{'by':'k','layers':['hair'],'points':{'p':[200,300],'q':[200,110]},'keys':[{'at':1,'move':{'p':[15,10]}}]}}";
            s = New(Doc("'cut':{},", "", bends)); s.Cut("hair", 100, 251, 300, 263); s.Set("lift", 1); s.Set("wide", 1); s.Set("k", 1); s.Update(0); var ref_ = New(Doc("'cut':{},", "", bends)); ref_.Set("lift", 1); ref_.Set("wide", 1); ref_.Set("k", 1); ref_.Update(0);
            hair = Of(s, "hair"); p = s.Vertices(hair); var r0 = Of(ref_, "hair"); var w0 = ref_.Vertices(r0); float worst = 0;
            for (int i = 0; i < hair.Count - hair.Loose; i++) { float x = hair.Rest[2 * i], y = hair.Rest[2 * i + 1], gap = 99; for (int t = 0; t < r0.Tris.Length; t += 3) { int a = r0.Tris[t], b = r0.Tris[t + 1], c = r0.Tris[t + 2]; float ax = r0.Rest[2 * a], ay = r0.Rest[2 * a + 1], bx = r0.Rest[2 * b] - ax, by = r0.Rest[2 * b + 1] - ay, cx = r0.Rest[2 * c] - ax, cy = r0.Rest[2 * c + 1] - ay, d = bx * cy - by * cx, v = ((x - ax) * cy - (y - ay) * cx) / d, w = (bx * (y - ay) - by * (x - ax)) / d; if (v < -1e-3f || w < -1e-3f || v + w > 1.001f) continue; gap = Math.Min(gap, Math.Abs((1 - v - w) * w0[2 * a] + v * w0[2 * b] + w * w0[2 * c] - p[2 * i]) + Math.Abs((1 - v - w) * w0[2 * a + 1] + v * w0[2 * b + 1] + w * w0[2 * c + 1] - p[2 * i + 1])); } worst = Math.Max(worst, gap); }
            Near("warps, shapes and forms bend it as before", worst, 0, 0.3f);

            // ---- the line along the cut ----
            s = New(Doc()); s.Cut("hair", 100, 250, 300, 250); raster = new Raster(s.Rig, f => pictures[f]) { Only = new HashSet<string> { "hair" } }; s.Sweep(); var pic = raster.Draw(s, all, null); int Dark(int x) { int k = 0; for (int y = 240; y < 256; y++) { int o = 4 * (y * 400 + x); if (pic.Px[o + 3] > 127 && pic.Px[o] < 60) k++; } return k; }
            Equal("4 wide", Dark(200), 4); Equal("near the border too", Dark(160), 4); Ok("not beyond the picture", Enumerable.Range(0, 400).Where(x => x < 149 || x > 250).All(x => Dark(x) == 0)); s = New(bare); s.Cut("hair", 100, 250, 300, 250); s.Sweep(); pic = raster.Draw(s, all, null); Equal("none without ink", Dark(200), 0);

            // ---- the same from an atlas ----
            var rig = Read(Doc()); var atlas = Atlas.Load(Atlas.Pack(rig, f => pictures[f].Px).ToJson()); var packed = atlas.LoadRig(Doc()); Ok("an atlas knows where the picture is to be seen", packed.Ok && packed.Layers[0].Solid.SequenceEqual(rig.Layers[0].Solid) && packed.Layers[1].Solid == null && !packed.Issues.Any());
            var one = new Skel(rig); var two = new Skel(packed); foreach (var k in new[] { one, two }) { k.Cut("hair", 100, 240, 300, 260); k.Update(0.2f); } Ok("and gives the same cut", one.Vertices(Of(one, "hair")).SequenceEqual(two.Vertices(Of(two, "hair"))) && Of(one, "hair").Uv.SequenceEqual(Of(two, "hair").Uv));

            // ---- going on with another rig ----
            s = New(Doc()); s.Cut("hair", 100, 250, 300, 250); s.Update(0.1f); p = s.Vertices(Of(s, "hair")).ToArray(); var more = s.Rig.With(J("{'wooraOutfit':1,'name':'cap','bones':{'z':{'parent':'b','at':[200,90]}},'layers':[{'name':'cap','bind':'z','at':[180,60],'front':'shade'}]}"), Image); Ok("an outfit fits a figure that was cut", more.Ok, string.Join("\n", more.Issues));
            s.Swap(more); Ok("it stays cut, and the piece falls on", s.Pieces == 1 && s.Vertices(Of(s, "hair")).Zip(p, (a, b) => Math.Abs(a - b)).Max() < 1e-3f); s.Update(0.1f); Ok("and can be undone", s.Uncut() && s.Rig == more); s.Cut("cap", 100, 80, 300, 80); s.Swap(more.Without("cap")); Ok("a piece goes with its outfit", s.Pieces == 0 && s.Rig.Layers.Count == 3);

            // ---- how long it is ----
            s = New(bare); var far = s.Reach(new[] { "hair", "shade" }, 100, 152, 200, 248); Ok("how far it reaches", float.IsNaN(far[0]) && Math.Abs(far[1] - 400) < 2 && Math.Abs(far[2] - 400) < 2 && Math.Abs(far[3] - 400) < 2, string.Join(" ", far)); Ok("it is there", s.Covers("hair", 200, 300) && !s.Covers("hair", 200, 410) && !s.Covers("hair", 100, 300));
            s.Cut("hair", 100, 250, 300, 250); s.Update(0.05f); far = s.Reach(new[] { "hair" }, 160, 240); Ok("after a cut", Math.Abs(far[0] - 250) < 2 && Math.Abs(far[1] - 250) < 2, string.Join(" ", far)); Ok("and not there", !s.Covers("hair", 200, 300)); Throws("no such layer", () => s.Reach(new[] { "hiar" }, 1), "hair");

            // ---- mistakes ----
            s = New(bare); Throws("no such layer", () => s.Cut("hiar", 0, 0, 1, 1), "hair"); Throws("one place", () => s.Cut("hair", 0, 0), "two places"); Throws("no number", () => s.Cut("hair", 0, 0, float.NaN, 1), "finite");
            Ok("width without ink", Rig.Load(Doc("'cut':{'width':3},"), Image).Issues.Any(i => i.Message.Contains("needs ink"))); Ok("not an object", Rig.Load(Doc("'cut':true,"), Image).Issues.Any(i => i.Level == "error"));
        }
    }
}
