// Outfit files: added to a rig, and taken off again, while the figure moves.
using System;
using System.Collections.Generic;
using System.Linq;
using Woora.Cli;

namespace Woora.Tests
{
    static partial class Tests
    {
        static void OutfitTests()
        {
            string J(string s) => s.Replace('\'', '"');
            const string Bones0 = "'bones':{'body':{'at':[200,300]},'head':{'parent':'body','at':[200,200],'volume':{'center':[200,150],'radius':[60,60,50]}},'upper':{'parent':'body','at':[240,220],'tip':[300,220]},'lower':{'parent':'upper','at':[300,220],'tip':[350,220]},'goal':{'at':[330,260]}}",
                Chains0 = "'chains':{'lockA':{'parent':'head','path':[[170,150],[170,260]],'bones':4},'lockB':{'parent':'head','path':[[230,150],[230,260]],'bones':4},'tail':{'parent':'body','path':[[200,300],[260,380]],'bones':3,'spring':{'stretch':0.4,'gravity':10}}", More0 = "'hair':{'locks':{'chains':['lockA','lockB'],'together':0.5}},'ik':{'reach':{'bones':['upper','lower'],'target':'goal'}},",
                Helpers0 = "'helpers':{'bag':{'parent':'body','at':[230,250],'spring':{'freq':2,'sag':8,'damping':0.2}}", Controls0 = "'controls':{'lean':{'range':[-20,20],'drive':{'body.rot':1}},'smileAmount':{'range':[0,1],'drive':{'smile.moveY':-3}}",
                Forms0 = "'forms':{'puff':{'by':'body.y','bones':['head'],'layers':['torso'],'points':{'chest':[200,250],'neck':[200,200]},'keys':[{'at':-10,'move':{'chest':[-12,0]}},{'at':10,'move':{'chest':[12,0],'neck':[0,6]}}],'spring':{'freq':2,'damping':0.3}}", Layers0 = "{'name':'back','at':[120,120],'bind':{'base':'head','chains':['lockA','lockB']}},{'name':'torso','at':[150,200],'bind':{'limb':['upper','lower'],'base':'body'}},{'name':'bagL','at':[190,240],'bind':'bag'},{'name':'face','at':[150,100],'bind':'head'},{'name':'smile','at':[150,120],'bind':'head','clip':'face'},{'name':'shirt','at':[150,210],'bind':'body'}",
                Skins0 = "'outfit':{'default':'plain','options':{'plain':['shirt'],'bare':{}}}", Faces0 = "'mouth':{'default':'neutral','fade':0.2,'options':{'happy':{'show':['smile'],'set':{'smileAmount':1}}}}",
                Clips0 = "'walk':{'length':1,'events':{'step':[0.2,0.7]},'tracks':{'body.x':{'wave':[[30,1,0]]},'body.y':{'wave':[[12,2,0]]},'body.rot':{'wave':[[8,1,0.3]]},'head.turn':{'wave':[[10,1,0]]},'goal.y':{'wave':[[20,1,0]]},'wind':0.4}},'wave':{'length':0.6,'loop':false,'tracks':{'head.rot':{'keys':[[0,0],[0.3,20],[0.6,5]]}}},'swap':{'length':1,'order':[[0,{}],[0.5,{'torso':{'front':'face'}}]]}";
            // what the outfit brings: a cape with a chain and a mass of its own, a soft charm, a patch on the torso, a hat, a control, a clip with events, options for the group of the rig, and a group and a face
            const string Cape = "{'name':'cape','image':'l.png',PLACE1'at':[150,220],'bind':{'base':'body','chains':['hemA','hemB']}}", Patch = "{'name':'patch','image':'l.png',PLACE2'at':[160,220],'bind':'body','clip':'torso'}", Hat = "{'name':'hat','image':'l.png',PLACE3'at':[150,60],'bind':'head'}", Charm = "{'name':'charm','image':'l.png',PLACE4'at':[190,160],'bind':'gem'}",
                Chains1 = "'hemA':{'parent':'body','path':[[170,220],[160,330]],'bones':4},'hemB':{'parent':'body','path':[[230,220],[240,330]],'bones':4}", Hair1 = "'capeMass':{'chains':['hemA','hemB'],'feel':'cloth'}", Helpers1 = "'gem':{'parent':'head','at':[200,200],'spring':{'freq':3,'sag':5}}", Controls1 = "'tip':{'range':[-30,30],'drive':{'hat.spin':1,'hat.moveY':-1}}",
                Forms1 = "'flap':{'by':'body.rot','layers':['patch'],'points':{'mid':[200,260]},'keys':[{'at':-8,'move':{'mid':[-9,0]}},{'at':8,'move':{'mid':[9,0]}}],'spring':{'freq':2}}", Skin1 = "'gown':{'show':['cape','patch'],'with':['hemA','hemB'],'hide':['bagL']}", Group1 = "'top':{'default':'hat','options':{'hat':['hat'],'gem':{'show':['charm'],'with':['gem']}}}", Face1 = "'wink':{'set':{'tip':4}}", Clip1 = "'tada':{'length':0.5,'events':{'ding':[0.1,0.4]},'tracks':{'tip':{'wave':[[10,2,0]]},'cape.moveX':5}}";
            string Whole(string layers, string skins = "", string faces = "", string chains = "", string hair = "", string helpers = "", string controls = "", string forms = "", string clips = "", string groups = "") => J("{'woora':1,'canvas':[400,400]," + Bones0 + "," + Chains0 + chains + "}," + More0.Replace("'together':0.5}}", "'together':0.5}" + hair + "}") + Helpers0 + helpers + "}," + Controls0 + controls + "}," + Forms0 + forms + "},'layers':[" + layers + "],'skins':{" + Skins0.Replace("'bare':{}", "'bare':{}" + skins) + groups + "},'faces':{" + Faces0.Replace("'smileAmount':1}}", "'smileAmount':1}}" + faces) + "},'clips':{" + Clips0 + clips + "}}");
            string P(string layer, string place = "") { for (int i = 1; i <= 4; i++) layer = layer.Replace("PLACE" + i, place); return layer; }
            string gown = J("{'wooraOutfit':1,'name':'gown','images':'g','notes':'x','layers':[" + P(Cape, "'behind':'back',") + "," + P(Patch, "'front':'torso',") + "," + P(Hat, "'front':'smile',") + "," + P(Charm, "'front':'hat',") + "],'chains':{" + Chains1 + "},'hair':{" + Hair1 + "},'helpers':{" + Helpers1 + "},'controls':{" + Controls1 + "},'forms':{" + Forms1 + "},'skins':{'outfit':{'options':{" + Skin1 + "}}," + Group1 + "},'faces':{'mouth':{'options':{" + Face1 + "}}},'clips':{" + Clip1 + "}}");
            var part = Layers0.Split(new[] { ",{'name'" }, StringSplitOptions.None).Select((s, i) => i == 0 ? s : "{'name'" + s).ToArray(); // back torso bagL face smile shirt
            string one = Whole(string.Join(",", P(Cape), part[0], part[1], P(Patch), part[2], part[3], part[4], P(Hat), P(Charm), part[5]), "," + Skin1, "," + Face1, "," + Chains1, "," + Hair1, "," + Helpers1, "," + Controls1, "," + Forms1, "," + Clip1, "," + Group1).Replace(J("{'torso':{'front':'face'}}"), J("{'torso':{'front':'face'},'patch':{'front':'torso'}}")); // in one file the clip has to say that the patch goes along
            Rig Read(string json) { var r = Rig.Load(json, n => Img.Alpha()); if (!r.Ok) throw new Exception(string.Join("\n", r.Issues)); return r; }
            Rig Put(Rig r, string json) { var q = r.With(json, n => Img.Alpha()); if (!q.Ok) throw new Exception(string.Join("\n", q.Issues)); return q; }
            var rig = Read(Whole(Layers0)); var both = Put(rig, gown); var single = Read(one);
            string[] old = rig.Layers.Select(l => l.Name).ToArray(); string Names0(Rig r) => string.Join(" ", r.Layers.Select(l => l.Name));
            string Drawn(Skel s, Func<Layer, bool> which = null) { var l = new List<string>(); foreach (int i in s.DrawOrder) if ((which == null || which(s.Rig.Layers[i])) && s.Alpha(s.Rig.Layers[i]) > 0) l.Add(s.Rig.Layers[i].Name); return string.Join(" ", l); }
            // the furthest that any corner of a layer of the rig is from where it is in the other figure
            float Far(Skel a, Skel b, IEnumerable<string> names) { float w = 0; foreach (var n in names) { var p = a.Vertices(a.Rig.Layers.Find(l => l.Name == n)); var q = b.Vertices(b.Rig.Layers.Find(l => l.Name == n)); if (p.Length != q.Length) return 1e9f; for (int i = 0; i < p.Length; i++) { float d = Math.Abs(p[i] - q[i]); w = d <= w ? w : float.IsNaN(d) ? 1e9f : d; } } return w; }

            // ---- the rig that it would be in one file ----
            Ok("layers stand where the file puts them", Names0(both) == Names0(single), Names0(both)); Ok("the outfits are known", both.Outfits.SequenceEqual(new[] { "gown" }) && rig.Outfits.Count == 0);
            Ok("a layer says where it comes from", both.Layers.All(l => l.Outfit == (old.Contains(l.Name) ? null : "gown")) && both.Layers.Find(l => l.Name == "cape").Image == "gown:l.png" && both.Layers.Find(l => l.Name == "face").Image == rig.Layers.Find(l => l.Name == "face").Image);
            Ok("the rig itself is as it was", Names0(rig) == string.Join(" ", old) && !rig.Clips.ContainsKey("tada"));
            foreach (var (option, top, mouth) in new[] { ("gown", "hat", "neutral"), ("gown", "gem", "wink"), ("bare", "gem", "happy") })
            {
                var a = new Skel(both); var b = new Skel(single); float w = 0; bool same = true;
                foreach (var s in new[] { a, b }) { s.Play("walk"); s.Play("tada", 0.2f, 2); s.Wear("outfit", option); s.Wear("top", top); s.Face(mouth); s.Settle(); }
                for (int i = 0; i < 90; i++) { if (i == 30) { a.Play("swap", 0.3f, 1); b.Play("swap", 0.3f, 1); } a.Update(1 / 47f); b.Update(1 / 47f); w = Math.Max(w, Far(a, b, both.Layers.Select(l => l.Name))); same &= Drawn(a) == Drawn(b); }
                Near($"moves as one file would, wearing {option} and {top}", w, 0, 1e-3f); Ok("and is drawn in the same order", same, Drawn(a) + " / " + Drawn(b));
            }

            // ---- on and off while everything moves ----
            foreach (float step in new[] { 1 / 60f, 1 / 47f, 1 / 144f })
            {
                Skel Go() { var s = new Skel(rig); s.Play("walk"); s.Settle(); s.Face("happy", null, 0.5f); s.Set("lean", 5); s.Wear("outfit", "bare"); s.Wear("outfit", "plain"); s.Play("wave", 0.2f, 3); s.Play("swap", 0.2f, 1); return s; }
                var plain = Go(); var s1 = Go(); float w = 0, swap = 0; bool looks = true;
                for (int i = 0; i < 400; i++)
                {
                    if (i == 37) { s1.Swap(Put(rig, gown)); swap = Math.Max(swap, Far(s1, plain, old)); } // the moment itself, before any Update
                    if (i == 120) s1.Wear("top", "gem"); if (i == 160) s1.Wear("top", "hat"); if (i == 200) { plain.Wear("outfit", "bare"); s1.Wear("outfit", "bare"); } if (i == 220) { plain.Moved(40, 10); s1.Moved(40, 10); }
                    if (i == 250) { s1.Swap(s1.Rig.Without("gown")); swap = Math.Max(swap, Far(s1, plain, old)); }
                    plain.Update(step); s1.Update(step); w = Math.Max(w, Far(s1, plain, old)); looks &= Drawn(plain) == Drawn(s1, l => l.Outfit == null);
                }
                Near($"the old layers do not see it come and go, steps of {step:0.000}", w, 0, 1e-3f); Near("nor at the moment itself", swap, 0, 1e-3f); Ok("and are drawn as before", looks); Ok("what it brought is gone", Names0(s1.Rig) == string.Join(" ", old) && s1.Rig.Bones.Count == rig.Bones.Count);
            }
            {
                // its own springs: at rest when they come, and then as they were when another outfit comes or goes
                var s = new Skel(rig); s.Play("walk"); s.Settle(0.3f); s.Update(0.013f); s.Swap(both); s.Wear("outfit", "gown"); s.Wear("top", "gem"); s.Update(0); var cape = new[] { "cape", "charm", "patch" }; var first = cape.Select(n => (float[])s.Vertices(s.Rig.Layers.Find(l => l.Name == n)).Clone()).ToArray(); s.Update(1 / 120f);
                float fling = 0; for (int k = 0; k < 3; k++) { var v = s.Vertices(s.Rig.Layers.Find(l => l.Name == cape[k])); for (int i = 0; i < v.Length; i++) fling = Math.Max(fling, Math.Abs(v[i] - first[k][i])); } Ok("new springs start at rest", fling < 12 && fling > 0, $"{fling}");
                string hood = J("{'wooraOutfit':1,'name':'hood','images':'h','chains':{'ear':{'parent':'head','path':[[200,100],[200,40]]}},'layers':[{'name':'ears','image':'l.png','front':'smile','at':[150,20],'bind':{'base':'head','chains':['ear']}}],'skins':{'outfit':{'options':{'party':['ears']}},'top':{'default':'ears','options':{'ears':{'show':['ears'],'with':['ear']}}}},'clips':{'perk':{'length':1,'tracks':{'ear.rot':10}}}}");
                var stay = new Skel(both); s = new Skel(both); foreach (var q in new[] { s, stay }) { q.Play("walk"); q.Wear("outfit", "gown"); q.Wear("top", "gem"); q.Settle(); q.Face("wink", null, 0.3f); q.Play("tada", 0.1f, 2); } float w = 0, at = 0; var names = both.Layers.Select(l => l.Name).ToArray();
                for (int i = 0; i < 200; i++)
                {
                    if (i == 33) { s.Swap(Put(s.Rig, hood)); at = Math.Max(at, Far(s, stay, names)); Ok("a later file lies in front", Names0(s.Rig).Contains("hat charm ears"), Names0(s.Rig)); Ok("a group of another outfit keeps its default", s.Worn("top") == "gem" && s.Rig.SkinGroups.Find(g => g.Name == "top").Options.Count == 3); }
                    if (i == 120) { s.Swap(s.Rig.Without("hood")); at = Math.Max(at, Far(s, stay, names)); }
                    s.Update(1 / 60f); stay.Update(1 / 60f); w = Math.Max(w, Far(s, stay, names));
                }
                Near("one outfit does not see another come and go", w, 0, 1e-3f); Near("nor at that moment", at, 0, 1e-3f);
                s.Swap(Put(s.Rig, hood)); s.Wear("top", "ears"); s.Update(0.1f); s.Swap(s.Rig.Without("gown")); s.Update(0.1f); Ok("the first can go before the second", s.Rig.Outfits.SequenceEqual(new[] { "hood" }) && s.Worn("top") == "ears" && Names0(s.Rig).Contains("smile ears"), string.Join(",", s.Rig.Issues));
            }

            // ---- paths: an outfit brings one with bones of its own, and the rig has one too ----
            {
                const string RigBones = "'bones':{'root':{'at':[200,300]},'a1':{'parent':'root','at':[60,200]},'a2':{'parent':'a1','at':[120,200],'tip':[180,200]}", RigPath = "'paths':{'way':{'closed':true,'points':[[60,200],[180,200],[180,320],[60,320]],'bind':'root','bones':['a1','a2']}",
                    Bones2 = "'t1':{'parent':'root','at':[220,200]},'t2':{'parent':'t1','at':[280,210]},'t3':{'parent':'t2','at':[340,200],'tip':[390,200]}", Path2 = "'trail':{'points':[[220,200],[280,210],[340,200],[390,200]],'bind':['root','root','a2','a2'],'bones':['t1','t2','t3'],'stretch':0.3}", Chain2 = "'tassel':{'parent':'t3','path':[[390,200],[390,280]],'bones':3}", Sash = "'name':'sash',PLACE'at':[250,150],'bind':'t2'}", Skin2 = "'belt':{'default':'sash','options':{'sash':{'show':['sash'],'with':['trail','t1','tassel']}}}", Clip2 = "'slither':{'length':2,'tracks':{'trail.slide':{'wave':[[0.2,1,0]]},'trail.spacing':{'wave':[[0.1,2,0]]}}}";
                string File(string bones, string path, string chains, string layer, string skins, string clip) => J("{'woora':1,'canvas':[400,400]," + RigBones + bones + "}," + RigPath + path + "},'chains':{'rope':{'parent':'a2','path':[[180,200],[180,280]],'bones':3}" + chains + "},'layers':[{'name':'one','at':[60,160],'bind':{'base':'a1','chains':['rope']}}" + layer + "]" + skins + ",'clips':{'round':{'length':2,'tracks':{'way.slide':{'keys':[[0,0],[2,1]]},'root.rot':{'wave':[[10,1,0]]}}}" + clip + "}}");
                string sash = J("{'wooraOutfit':1,'name':'sash','bones':{" + Bones2 + "},'paths':{" + Path2 + "},'chains':{" + Chain2 + "},'layers':[{" + Sash.Replace("PLACE", "'front':'one',") + "],'skins':{" + Skin2 + "},'clips':{" + Clip2 + "}}"), pin = J("{'wooraOutfit':1,'name':'pin','bones':{'p':{'parent':'root','at':[10,10]}},'paths':{'pinway':{'points':[[0,10],[20,10]],'bind':'root','bones':['p']}},'layers':[{'name':'pin','behind':'one','at':[0,0],'bind':'p'}]}");
                var basis = Read(File("", "", "", "", "", "")); var joined = Put(basis, sash); var whole = Read(File("," + Bones2, "," + Path2, "," + Chain2, ",{" + Sash.Replace("PLACE", ""), ",'skins':{" + Skin2 + "}", "," + Clip2)); var names = joined.Layers.Select(l => l.Name).ToArray();
                var a = new Skel(joined); var b = new Skel(whole); foreach (var q in new[] { a, b }) { q.Play("round"); q.Play("slither", 0, 1); q.Settle(); } float w = 0, went = 0; for (int i = 0; i < 200; i++) { a.Update(1 / 50f); b.Update(1 / 50f); w = Math.Max(w, Far(a, b, names)); went = Math.Max(went, MathF.Abs(a.World[joined.Bones.Find(x => x.Name == "t2").Index].Tx)); } Near("a path in an outfit moves as in one file", w, 0, 1e-3f); Ok("and it does move", went > 5, went + "");
                var bare = new Skel(basis); var s = new Skel(basis); foreach (var q in new[] { bare, s }) { q.Play("round"); q.Settle(); } Skel stay; float own = 0, at = 0; w = 0;
                for (int i = 0; i < 400; i++) // the clip goes round more than once, so the turns have whole rounds to keep
                {
                    if (i == 137) { s.Swap(joined); at = Math.Max(at, Far(s, bare, new[] { "one" })); Ok("its path is on", s.Active(s.Rig.Paths.Find(x => x.Name == "trail")) && s.Rig.Paths.Count == 2); s.Play("slither", 0.2f, 1); }
                    if (i == 200) s.Wear("belt", "none"); if (i == 220) { Ok("off with its clothes", !s.Active(s.Rig.Paths.Find(x => x.Name == "trail"))); s.Wear("belt", "sash"); }
                    if (i == 350) { s.Swap(s.Rig.Without("sash")); at = Math.Max(at, Far(s, bare, new[] { "one" })); }
                    s.Update(1 / 60f); bare.Update(1 / 60f); w = Math.Max(w, Far(s, bare, new[] { "one" }));
                }
                Near("the path of the rig does not see it", w, 0, 1e-3f); Near("nor at the moment itself", at, 0, 1e-3f);
                s = new Skel(joined); stay = new Skel(joined); foreach (var q in new[] { s, stay }) { q.Play("round"); q.Play("slither", 0, 1); q.Settle(); }
                for (int i = 0; i < 300; i++) { if (i == 77) s.Swap(Put(joined, pin)); if (i == 190) s.Swap(s.Rig.Without("pin")); s.Update(1 / 60f); stay.Update(1 / 60f); own = Math.Max(own, Far(s, stay, names)); } Near("a path of one outfit goes on while another comes and goes", own, 0, 1e-3f);
                var steal = basis.With(J("{'wooraOutfit':1,'name':'o','paths':{'x':{'points':[[0,0],[9,9]],'bind':'root','bones':['root']}}}"), n => Img.Alpha()); Ok("a path moves only its own bones", steal.Issues.Any(i => i.Path == "o: paths.x.bones[0]" && i.Message.Contains("not part of this outfit")), string.Join(" | ", steal.Issues));
                var halt = basis.With(J("{'wooraOutfit':1,'name':'o','skins':{'n':{'options':{'x':{'with':['way']}}}}}"), n => Img.Alpha()); Ok("nor stops one of the rig", halt.Issues.Any(i => i.Message.Contains("always moves")), string.Join(" | ", halt.Issues));
            }

            // ---- what is carried ----
            {
                var s = new Skel(both); s.Play("walk"); s.Play("wave", 0.5f, 1, true, "linear"); s.Strength(1, 0.5f); s.Wear("outfit", "gown"); s.Face("happy"); s.Set("tip", 7); s.Set("lean", 3); s.Set("torso.r", -0.25f); s.Update(0.2f); float time = s.Time; int look = s.LookVersion, order = s.OrderVersion;
                s.Swap(rig); Ok("back to the rig: clothes fall to the default", s.Worn("outfit") == "plain" && s.Visible(rig.Layers.Find(l => l.Name == "shirt")) && s.Visible(rig.Layers.Find(l => l.Name == "bagL"))); Ok("clips go on", s.Playing == "walk" && s.Time == time && s.PlayingOn(1) == "wave");
                Ok("the expression stays", s.FaceNow() == "happy"); Near("Set() stays", s.Channels[rig.Targets["torso.r"]], -0.25f, 0); Ok("a renderer sees that all is new", s.LookVersion > look && s.OrderVersion > order);
                s.Swap(both); Ok("what is gone does not come back", s.Worn("outfit") == "plain" && s.Worn("top") == "hat"); s.Set("tip", 0); s.Face("wink"); s.Play("tada", 0, 2); s.Update(0.05f); s.Swap(rig); Ok("an expression and a clip that are gone end", s.FaceNow() == "neutral" && s.PlayingOn(2) == null && s.Playing == "walk", s.FaceNow()); s.Update(0.5f); s.Play("walk", 0.1f, 2); s.Update(0.2f);
                Throws("its clips are gone", "no clip", () => s.Play("tada")); Throws("its options too", "no option", () => s.Wear("outfit", "gown")); s.Wear("outfit", "none"); s.Swap(both); Ok("wearing nothing stays so", s.Worn("outfit") == null);
            }

            // ---- events ----
            {
                List<string> Hear(Skel s, int at, int off, bool inside)
                {
                    var l = new List<string>(); bool done = false; s.Event += e => { l.Add(e.Name + "@" + e.Clip); if (inside && !done && l.Count == 3) { done = true; s.Swap(both); } }; s.Ended += (c, lane) => l.Add("end " + c); s.Play("walk"); s.Play("wave", 0, 1);
                    for (int i = 0; i < 300; i++) { if (i == at) s.Swap(both); if (i == off) s.Swap(rig); s.Update(1 / 60f); } return l;
                }
                var want = Hear(new Skel(rig), -1, -1, false); Ok("events are there at all", want.Count == 11, want.Count + "");
                foreach (int at in new[] { 0, 11, 12, 13, 36, 42, 60 }) { var got = Hear(new Skel(rig), at, at + 7, false); Ok($"none lost or doubled, swapped at frame {at}", got.SequenceEqual(want), string.Join(" ", got)); }
                var within = Hear(new Skel(rig), -1, 200, true); Ok("a listener may swap", within.SequenceEqual(want), string.Join(" ", within));
            }

            // ---- order keys of the rig take the layers of an outfit along ----
            {
                var s = new Skel(both); s.Wear("outfit", "gown"); s.Play("swap"); for (int i = 0; i < 6; i++) s.Update(0.1f); Ok("the patch goes with the torso", Drawn(s).Contains("face torso patch"), Drawn(s));
            }

            // ---- errors ----
            void Bad(string what, Rig r, string body, string path, string says) { var q = r.With(J("{'wooraOutfit':1,'name':'o'," + body + "}"), n => Img.Alpha()); Ok(what, !q.Ok && q.Issues.Any(i => i.Level == "error" && i.Path == path && (i.Message + i.Hint).Contains(says)), "got: " + string.Join(" | ", q.Issues)); }
            const string L1 = "'at':[0,0],'bind':'body'}]";
            Bad("a name that is there", rig, "'layers':[{'name':'torso','front':'face'," + L1, "o: layers[0]", "already a layer"); Bad("a bone that is there", rig, "'bones':{'body':{'at':[1,1]}}", "o: bones.body", "there already"); Bad("a clip that is there", rig, "'clips':{'walk':{'length':1,'tracks':{}}}", "o: clips.walk", "there already");
            Bad("an option that is there", rig, "'skins':{'outfit':{'options':{'plain':{}}}}", "o: skins.outfit.options.plain", "already"); Bad("the default of the rig", rig, "'skins':{'outfit':{'default':'x','options':{'x':{}}}}", "o: skins.outfit.default", "group of the rig"); Bad("neutral", rig, "'faces':{'mouth':{'options':{'neutral':{}}}}", "o: faces.mouth.options.neutral", "as drawn");
            Bad("no place", rig, "'layers':[{'name':'x'," + L1, "o: layers[0]", "behind or front"); Bad("two places", rig, "'layers':[{'name':'x','front':'face','behind':'face'," + L1, "o: layers[0]", "not both"); Bad("an unknown place", rig, "'layers':[{'name':'x','front':'fase'," + L1, "o: layers[0].front", "face");
            Bad("a place further down", rig, "'layers':[{'name':'x','front':'y','at':[0,0],'bind':'body'},{'name':'y','front':'face'," + L1, "o: layers[0].front", "further down"); Bad("an unknown bone", rig, "'layers':[{'name':'x','front':'face','at':[0,0],'bind':'bodi'}]", "o: layers[0].bind", "body"); Bad("a typing error", rig, "'layers':[{'name':'x','front':'face','att':1," + L1, "o: layers[0]", "att");
            Bad("no such section", rig, "'skinz':{}", "o", "skinz"); Bad("a canvas", rig, "'canvas':[1,1]", "o: canvas", "belongs to the rig"); Bad("a chain of the rig in a mass", rig, "'hair':{'m':{'chains':['tail']}}", "o: hair.m.chains[0]", "not part of this outfit"); Bad("a shape on a layer of the rig", rig, "'shapes':{'s':{'layers':['torso'],'move':[1,1],'center':[200,200],'radius':[50,50]}}", "o: shapes.s.layers[0]", "not part of this outfit");
            Bad("hiding by showing", rig, "'skins':{'n':{'options':{'x':['torso']}}}", "o: skins.n.options.x[0]", "always visible"); Bad("stopping by bringing", rig, "'skins':{'n':{'options':{'x':{'with':['tail']}}}}", "o: skins.n.options.x.with[0]", "always moves"); Bad("the same one twice", Put(rig, J("{'wooraOutfit':1,'name':'o'}")), "'notes':''", "o: name", "loaded already");
            void BadFile(string what, string json, string path, string says) { var q = rig.With(J(json), n => Img.Alpha()); Ok(what, !q.Ok && q.Issues.Any(i => i.Path == path && (i.Message + i.Hint).Contains(says)), "got: " + string.Join(" | ", q.Issues)); }
            BadFile("no name", "{'wooraOutfit':1}", "outfit: name", "required"); BadFile("a name with a dot", "{'wooraOutfit':1,'name':'a.b'}", "outfit: name", "dot"); BadFile("not JSON", "{", "outfit", "JSON"); BadFile("a rig", Whole(Layers0), "outfit: wooraOutfit", "whole rig"); BadFile("another version", "{'wooraOutfit':2,'name':'o'}", "o: wooraOutfit", "version");
            Ok("an outfit is not a rig", Rig.Load(gown, n => Img.Alpha()).Issues.Any(i => (i.Hint ?? "").Contains("outfit file"))); Throws("unloading what is not there", "there is none", () => rig.Without("gown")); Throws("or is misspelt", "gown", () => both.Without("gwon"));
            { var s = new Skel(rig); s.Play("walk"); s.Update(0.1f); string got = null; try { s.Swap(rig.With("{}", null)); } catch (InvalidOperationException e) { got = e.Message; } Ok("a bad rig is refused, and nothing has changed", got != null && s.Rig == rig && s.Playing == "walk"); }
            { var needs = Put(both, J("{'wooraOutfit':1,'name':'pin','layers':[{'name':'pin','image':'l.png','front':'cape','at':[150,220],'bind':'hemA_2'}]}")); var q = needs.Without("gown"); Ok("one that another needs", !q.Ok && q.Issues.Any(i => i.Path.StartsWith("pin: layers[0]")), string.Join(" | ", q.Issues)); }

            // ---- atlases ----
            {
                var r0 = new Random(5); Picture Noise() { var p = new Picture(100, 100); r0.NextBytes(p.Px); for (int y = 0; y < 100; y++) for (int x = 0; x < 100; x++) p.Px[4 * (y * 100 + x) + 3] = (byte)(x > 20 && x < 70 && y > 10 && y < 80 ? 255 : 0); return p; }
                var pics = new Dictionary<string, Picture>(); Picture Pic(string n) => pics.TryGetValue(n, out var p) ? p : pics[n] = Noise(); string text = Whole(Layers0);
                var loose = Rig.Load(text, n => Pic(n).Alpha()); var a = Atlas.Pack(loose, n => Pic(n).Px); var own = Rig.Pictures(gown, n => Pic("gown:" + n).Alpha()); Ok("an outfit is packed without its rig", own.Ok, string.Join(" | ", own.Issues)); var b = Atlas.Pack(own, n => Pic("gown:" + n).Px);
                a = Atlas.Load(a.ToJson()); b = Atlas.Load(b.ToJson()); var packed = b.LoadOutfit(a.LoadRig(text), gown); var full = Rig.Load(text, n => Pic(n).Alpha()).With(gown, n => Pic("gown:" + n).Alpha()); Ok("read from its atlas", packed.Ok, string.Join(" | ", packed.Issues));
                var all = a.With("gown", b); Ok("one page after the other", all.Pages.Count == a.Pages.Count + b.Pages.Count); int torso = packed.Layers.FindIndex(l => l.Name == "torso"), patch = packed.Layers.FindIndex(l => l.Name == "patch");
                Ok("a picture and its mask are on two pages", all.Images[packed.Layers[torso].Image].Page < a.Pages.Count && all.Images[packed.Layers[patch].Image].Page >= a.Pages.Count); Ok("the same meshes as from pictures", packed.Layers.Zip(full.Layers, (x, y) => x.Name == y.Name && x.Rest.SequenceEqual(y.Rest) && x.Tris.SequenceEqual(y.Tris)).All(x => x));
            }
        }
    }
}
