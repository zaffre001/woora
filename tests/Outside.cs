// "clip": { "outside": "layer" }: seen only where that layer is not.
using System;
using System.Linq;
using Woora.Cli;

namespace Woora.Tests
{
    static partial class Tests
    {
        static void OutsideTests()
        {
            string J(string s) => s.Replace('\'', '"');
            // everything is at (100,100) and 100 x 100. The mask is solid on its left part (x < 40), 0.2 in the middle and clear from 70 on
            var mask = Flat(100, 100, 0, 200, 0, 255); for (int y = 0; y < 100; y++) for (int x = 40; x < 100; x++) mask.Px[4 * (y * 100 + x) + 3] = (byte)(x < 70 ? 51 : 0);
            var hair = Flat(200, 100, 200, 100, 50, 255); var empty = Flat(100, 100, 0, 0, 0, 0);
            Picture Of(string n) => n == "hair.png" ? hair : n == "empty.png" ? empty : mask;
            Rig Read(string clip, string image = "mask", string more = "", string rest = "") => Rig.Load(J("{'woora':1,'canvas':[400,400],'bones':{'a':{'at':[100,100]},'m':{'at':[100,100]}},'layers':[{'name':'hat','image':'" + image + ".png','at':[100,100],'bind':'m'" + more + "},{'name':'hair','at':[100,100],'bind':'a'" + (clip == null ? "" : ",'clip':" + clip) + "}]" + rest + "}"), n => Of(n).Alpha());
            Skel Fig(string clip, string image = "mask", string more = "", string rest = "") { var r = Read(clip, image, more, rest); if (!r.Ok) throw new Exception(string.Join("\n", r.Issues)); return new Skel(r); }
            Picture Draw(Skel s, string hide = "hat", float scale = 1, float[] bg = null) => new Raster(s.Rig, Of) { Hide = hide == null ? null : new System.Collections.Generic.HashSet<string> { hide } }.Draw(s, new View { W = 400, H = 400, Scale = scale }, bg);
            int A(Picture p, int x, int y = 150) => p.Px[4 * (y * 400 + x) + 3]; void Is(string what, int got, int want) => Ok(what, Math.Abs(got - want) <= 1, $"got {got}, want {want}");
            const string Out = "{'outside':'hat'}";

            // the alpha is multiplied by 1 - that of the mask, and past the mesh of the mask all of the layer is there
            var s = Fig(Out); var p = Draw(s); Is("nothing under the mask", A(p, 120), 0); Is("the rest of a thin mask", A(p, 155), 204); Is("all of it where the mask is clear", A(p, 185), 255); Is("and past the mask", A(p, 250), 255); Is("the colour stays", p.Px[4 * (150 * 400 + 155)], 200);
            var plain = Draw(Fig(null)); var inside = Draw(Fig("'hat'")); bool sum = true, other = false;
            for (int i = 3; i < p.Px.Length; i += 4) { sum &= Math.Abs(p.Px[i] + inside.Px[i] - plain.Px[i]) <= 1; other |= p.Px[i] != inside.Px[i]; } Ok("inside and outside make the whole", sum && other);
            s.Set("hair.alpha", -0.5f); s.Update(0); Is("with an alpha of its own", A(Draw(s), 155), 102);
            p = Draw(Fig(Out), "hat", 1, new[] { 0f, 0, 0 }); Ok("over a background", Math.Abs(p.Px[4 * (150 * 400 + 155)] - 160) <= 1 && p.Px[4 * (150 * 400 + 120)] == 0); // 200 x 0.8
            var small = Draw(Fig(Out), "hat", 0.5f); Is("drawn small", small.Px[4 * (75 * 200 + 60) + 3], 0); Is("drawn small, past the mask", small.Px[4 * (75 * 200 + 125) + 3], 255);

            // the hole goes where the mask goes
            s = Fig(Out); s.Set("m.x", 100); s.Update(0.02f); p = Draw(s); Is("the mask moved away", A(p, 120), 255); Is("to here", A(p, 220), 0); Is("with its thin part", A(p, 255), 204);
            s.Set("m.x", 0); s.Set("m.rot", 90); s.Set("m.x", 100); s.Update(0.02f); p = Draw(s); Is("the mask turned: its solid part is on top", A(p, 150, 120), 0); Is("then the thin one", A(p, 150, 155), 204); Is("then nothing", A(p, 150, 185), 255);
            s = Fig(Out); s.Set("a.x", 60); s.Update(0.02f); p = Draw(s); Is("the layer moved and the hole stays", A(p, 165), 204); Is("the solid part is beside it", A(p, 130), 0); Is("the far end", A(p, 350), 255);

            // the shape of the mask counts, not whether it is seen
            foreach (var (what, t) in new[] { ("hidden", Fig(Out, "mask", ",'hidden':true")), ("not worn", Fig(Out, "mask", "", ",'skins':{'g':{'default':null,'options':{'on':['hat']}}}")), ("faded", Fig(Out)) })
            {
                if (what == "faded") t.Set("hat.alpha", -1); t.Update(0.02f); p = Draw(t, null); Is($"a mask that is {what} is not drawn, and cuts", A(p, 120), 0); Is($"a mask that is {what}, its thin part", A(p, 155), 204);
            }

            // a mask without a picture has only outside
            var bare = Read(Out, "empty"); Ok("an empty mask is no error", bare.Ok && bare.Issues.Count == 1 && bare.Issues[0].Message.Contains("fully transparent"), string.Join(" | ", bare.Issues)); Ok("an empty mask cuts nothing", Draw(new Skel(bare)).Px.SequenceEqual(plain.Px));
            Ok("inside an empty mask there is nothing", Draw(Fig("'hat'", "empty")).Px.All(b => b == 0));

            // what the rig says, also through the atlas, which keeps the two on one page
            var rig = Read(Out); Ok("the rig knows", rig.Layers[1].Clip == 0 && rig.Layers[1].Outside && !Read("'hat'").Layers[1].Outside && Read(null).Layers[1].Clip < 0);
            var a = Atlas.Pack(rig, n => Of(n).Px, 4096, 4); var again = Atlas.Load(a.ToJson()).LoadRig(J("{'woora':1,'canvas':[400,400],'bones':{'a':{'at':[100,100]},'m':{'at':[100,100]}},'layers':[{'name':'hat','image':'mask.png','at':[100,100],'bind':'m'},{'name':'hair','at':[100,100],'bind':'a','clip':" + Out + "}]}"));
            Ok("through the atlas", again.Ok && again.Layers[1].Outside && again.Layers[1].Clip == 0 && a.Images["hair.png"].Page == a.Images["mask.png"].Page, string.Join(" | ", again.Issues));

            // messages
            void Wrong(string what, string clip, string path, string says) => Error(what, Bones + J(",'layers':[{'name':'hat','at':[0,0],'bind':'a'},{'name':'hair','at':[0,0],'bind':'a','clip':" + clip + "}]"), "layers[1].clip" + path, says);
            Wrong("no such mask", "{'outside':'hta'}", ".outside", "no layer named \"hta\"did you mean \"hat\"?"); Wrong("itself", "{'outside':'hair'}", ".outside", "cannot clip itself"); Wrong("an unknown key", "{'outside':'hat','soft':2}", "", "unknown key \"soft\"");
            Wrong("misspelled", "{'outsid':'hat'}", "", "unknown key \"outsid\"known keys: outside"); Wrong("nothing in it", "{}", ".outside", "outside is required"); Wrong("not a name", "{'outside':3}", ".outside", "expected text, got a number"); Wrong("a list", "['hat']", "", "expected the name of a layer, or { \"outside\""); Wrong("the plain form keeps its place", "'hta'", "", "did you mean \"hat\"");
            // an opening puts inside what its fill cuts: the other way round it would show everywhere else
            string Mouth(string clip) => Bones + J(",'layers':[{'name':'in','at':[100,100],'bind':'a'},{'name':'tongue','at':[100,100],'bind':'a','clip':" + clip + "}],'controls':{'open':{'range':[0,1],'drive':{}}},'openings':{'m':{'by':'open','fill':{'in':{'upper':[[110,120],[190,120]],'lower':[[110,180],[190,180]]}},'inside':{'tongue':'lower'},'keys':[{'at':0,'upper':[[110,150],[190,150]]},{'at':1,'upper':[[110,120],[190,120]],'lower':[[110,180],[190,180]]}]}}");
            Ok("an opening takes a layer inside its fill", Load(Mouth("'in'")).Ok, string.Join(" | ", Load(Mouth("'in'")).Issues)); Error("and not one outside of it", Mouth("{'outside':'in'}"), "openings.m.inside.tongue", "must be clipped by a layer of fill");

            // in an outfit file: cut by a layer of the rig, which a path carries, and by one of its own
            {
                string Whole(string more = "", string image = "mask") => J("{'woora':1,'canvas':[400,400],'bones':{'a':{'at':[100,100]},'m':{'at':[100,100],'tip':[160,100]}},'paths':{'way':{'points':[[100,100],[300,100]],'bind':'a','bones':['m']}},'layers':[{'name':'hat','image':'" + image + ".png','at':[100,100],'bind':'m'}" + more + "]}");
                string Hair(string clip, string place) => "{'name':'wig','image':'hair.png','at':[100,100],'bind':'a'," + place + "'clip':{'outside':'" + clip + "'}}"; string File(string layers) => J("{'wooraOutfit':1,'name':'coat','layers':[" + layers + "]}"); const string Own = "{'name':'pin','image':'mask.png','at':[200,100],'bind':'a','front':'hat'}";
                Rig Put(string layers, string image = "mask") { var b = Rig.Load(Whole("", image), n => Of(n).Alpha()); if (!b.Ok) throw new Exception(string.Join("\n", b.Issues)); return b.With(File(layers), n => Of(n).Alpha()); }
                Picture See(Rig r, float slide, string hide) { var t = new Skel(r); t.Set("way.slide", slide); t.Settle(); return new Raster(r, n => Of(n.Substring(n.IndexOf(':') + 1))) { Hide = new System.Collections.Generic.HashSet<string> { hide } }.Draw(t, new View { W = 400, H = 400, Scale = 1 }, null); }
                var r0 = Put(Hair("hat", "'front':'hat',")); Ok("an outfit cut by the rig", r0.Ok && r0.Layers.Find(l => l.Name == "wig").Outside, string.Join(" | ", r0.Issues)); var one = Rig.Load(Whole("," + Hair("hat", "")), n => Of(n).Alpha());
                p = See(r0, 0, "hat"); Is("its hole", A(p, 120), 0); Is("its thin part", A(p, 155), 204); Is("beside it", A(p, 250), 255); p = See(r0, 0.5f, "hat"); Is("the path takes the hole along", A(p, 120), 255); Is("to its middle", A(p, 220), 0); Is("and the thin part", A(p, 255), 204);
                foreach (float at in new[] { 0, 0.3f, 0.5f }) Ok($"as in one file, at {at}", See(r0, at, "hat").Px.SequenceEqual(See(one, at, "hat").Px));
                var r1 = Put(Own + "," + Hair("pin", "'front':'pin',")); Ok("an outfit cut by itself", r1.Ok, string.Join(" | ", r1.Issues)); p = See(r1, 0, "pin"); Is("the hole of its own", A(p, 220), 0); Is("and its thin part", A(p, 255), 204);
                var bare0 = Put(Hair("hat", "'front':'hat',"), "empty"); Ok("cut by an empty layer of the rig", bare0.Ok && A(See(bare0, 0, "hat"), 120) == 255);
                var off = Put(Hair("hta", "'front':'hat',")); Ok("the error names the outfit", off.Issues.Any(i => i.Path == "coat: layers[0].clip.outside" && i.Hint == "did you mean \"hat\"?"), string.Join(" | ", off.Issues));

                // each file has an atlas of its own: what cuts may be on another page, and one of the outfit's own goes on the same one
                var rigPage = Atlas.Pack(Rig.Load(Whole(), n => Of(n).Alpha()), n => Of(n).Px); var basis = rigPage.LoadRig(Whole());
                foreach (var (what, layers, hole) in new[] { ("the rig", Hair("hat", "'front':'hat',"), "hat"), ("its own", Own + "," + Hair("pin", "'front':'pin',"), "pin") })
                {
                    var pics = Rig.Pictures(File(layers), n => Of(n).Alpha()); Ok($"packs when cut by {what}", pics.Ok, string.Join(" | ", pics.Issues)); if (!pics.Ok) continue; var page = Atlas.Load(Atlas.Pack(pics, n => Of(n).Px).ToJson()); var joined = page.LoadOutfit(basis, File(layers)); var all = rigPage.With("coat", page);
                    var wig = joined.Layers.Find(l => l.Name == "wig"); Ok($"through two atlases, cut by {what}", joined.Ok && wig.Outside && joined.Layers[wig.Clip].Name == hole && (all.Images[wig.Image].Page == all.Images[joined.Layers[wig.Clip].Image].Page) == (hole == "pin"), string.Join(" | ", joined.Issues)); Ok($"and looks the same, cut by {what}", See(joined, 0.5f, hole).Px.SequenceEqual(See(hole == "hat" ? r0 : r1, 0.5f, hole).Px));
                }
            }

            // warnings: behind the mask nothing is lost, but a mask that is taken off leaves its hole
            string Said(Action<Rig, Action<string, string, string>> check, Rig r) { string all = ""; check(r, (at, m, hint) => all += at + ": " + m + "\n"); return all; }
            string order = ",'clips':{'c':{'length':1,'order':[[0,{}],[0.5,{'hair':{'behind':'hat'}}]]}}"; Ok("behind its mask", Said(Program.CheckOrder, Read("'hat'", "mask", "", order)).Contains("covered by it") && Said(Program.CheckOrder, Read(Out, "mask", "", order)) == "", Said(Program.CheckOrder, Read(Out, "mask", "", order)));
            string skins = ",'skins':{'head':{'default':'hat','options':{'hat':['hat'],'none':[]}}}"; var said = Said(Program.CheckSkins, Read(Out, "mask", "", skins)); Ok("the mask taken off", said.Contains("layers.hair: the layer keeps the hole in the shape of \"hat\" while that layer is hidden: with head="), said);
        }
    }
}
