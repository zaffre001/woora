using System;
using System.Collections.Generic;
using System.Linq;
using Woora.Cli;

namespace Woora.Tests
{
    static partial class Tests
    {
        static string Cloth(params string[] layers) => Bones + ",\"layers\":[" + string.Join(",", layers.Select(l => l.Contains(">")
            ? $"{{\"name\":\"{l.Split('>')[0]}\",\"at\":[100,100],\"bind\":\"a\",\"clip\":\"{l.Split('>')[1]}\"}}" : $"{{\"name\":\"{l}\",\"at\":[100,100],\"bind\":\"a\"}}")) + "]";
        static string Seen(Skel s) => string.Join(" ", s.Rig.Layers.Where(s.Visible).Select(l => l.Name));
        static void Same(string what, string got, string want) => Ok(what, got == want, $"got \"{got}\", want \"{want}\"");
        static List<string> Doubts(Rig r) { var l = new List<string>(); Program.CheckSkins(r, (at, m, hint) => l.Add($"{at}: {m}")); return l; }
        static void Throws(string what, Action a, string says) { string got = "nothing thrown"; try { a(); } catch (ArgumentException e) { got = e.Message; } Ok(what, got.Contains(says), "got: " + got); }

        static void SkinTests()
        {
            // face is in no option; trim is shared by two; the hat hides bangs (in no option) and trim (shown by the outfit)
            string wardrobe = Cloth("face", "shirt", "coat", "trim", "bangs", "hat") + ",\"skins\":{\"outfit\":{\"options\":{\"school\":[\"shirt\",\"trim\"],\"winter\":[\"coat\",\"trim\"],\"gym\":{\"show\":[\"shirt\",\"trim\"]}}},"
                + "\"hat\":{\"default\":null,\"options\":{\"beret\":{\"show\":[\"hat\"],\"hide\":[\"bangs\",\"trim\"]}}}}";
            var s = Make(wardrobe); Same("default outfit", Seen(s), "face shirt trim bangs"); Same("default is the first option", s.Worn("outfit"), "school"); Ok("default null is nothing", s.Worn("hat") == null);
            int v = s.LookVersion; s.Wear("outfit", "winter"); Same("a shared layer stays", Seen(s), "face coat trim bangs"); Ok("look version goes up", s.LookVersion == v + 1); Same("worn", s.Worn("outfit"), "winter");
            s.Wear("outfit", "winter"); s.Wear("hat", "none"); Ok("wearing the same again is no change", s.LookVersion == v + 1);
            s.Wear("hat", "beret"); Same("hide beats show", Seen(s), "face coat hat"); s.Wear("outfit", "school"); Same("in either order", Seen(s), "face shirt hat"); Ok("two changes", s.LookVersion == v + 3);
            s.Wear("outfit", "gym"); Ok("another option with the same layers is no change of look", s.LookVersion == v + 3 && s.Worn("outfit") == "gym");
            s.Wear("hat", null); s.Wear("outfit", "none"); Same("taking off", Seen(s), "face bangs"); Ok("worn nothing", s.Worn("outfit") == null && s.Worn("hat") == null);
            s = Make(wardrobe.Replace("\"default\":null", "\"default\":\"beret\"").Replace("\"outfit\":{", "\"outfit\":{\"default\":\"winter\",")); Same("given defaults", Seen(s), "face coat hat"); Ok("starts at look 0", s.LookVersion == 0);
            s = Make(wardrobe.Replace("\"outfit\":{", "\"outfit\":{\"default\":\"none\",")); Same("default none", Seen(s), "face bangs");
            s = Make(Cloth("face")); Ok("no skins shows everything", s.Visible(s.Rig.Layers[0]) && s.LookVersion == 0);

            // visibility and the alpha channel are separate
            s = Make(wardrobe); var coat = s.Rig.Layers[2]; s.Set("coat.alpha", -0.25f); s.Update(0.02f); Near("not worn is invisible", s.Alpha(coat), 0, 0); s.Wear("outfit", "winter"); Near("worn keeps its own alpha", s.Alpha(coat), 0.75f, 1e-6f);
            s = Make(Cloth("face", "arm").Replace("\"name\":\"arm\"", "\"name\":\"arm\",\"hidden\":true")); var arm = s.Rig.Layers[1]; Near("another drawing starts hidden", s.Alpha(arm), 0, 0); s.Set("arm.alpha", 1); s.Update(0.02f); Near("its alpha shows it", s.Alpha(arm), 1, 0); s = Make(wardrobe); coat = s.Rig.Layers[2];
            long bytes = GC.GetAllocatedBytesForCurrentThread(); for (int i = 0; i < 100; i++) { s.Wear("outfit", (i & 1) == 0 ? "gym" : "winter"); s.Visible(coat); } Ok("changing clothes allocates nothing", GC.GetAllocatedBytesForCurrentThread() == bytes);

            // clothes never touch the motion: two figures stay equal to the last bit while one keeps changing
            string hang = wardrobe.Replace("\"layers\":[", "\"chains\":{\"c\":{\"parent\":\"a\",\"path\":[[150,150],[150,350]],\"bones\":4}},\"layers\":[{\"name\":\"tail\",\"at\":[100,100],\"bind\":{\"base\":\"a\",\"chains\":[\"c\"]}},").Replace("\"hat\":{\"default\"", "\"tail\":{\"options\":{\"on\":[\"tail\"]}},\"hat\":{\"default\"")
                + ",\"clips\":{\"i\":{\"length\":2,\"tracks\":{\"a.rot\":{\"wave\":[[9,1,0]]},\"wind\":1}}}";
            var still = Make(hang); var busy = Make(hang); still.Play("i"); busy.Play("i"); still.Settle(); busy.Settle(); bool same = true;
            for (int i = 0; i < 120; i++)
            {
                busy.Wear("tail", i / 7 % 2 == 0 ? null : "on"); busy.Wear("outfit", i % 2 == 0 ? "winter" : "school"); busy.Wear("hat", i % 3 == 0 ? "beret" : null); still.Update(1 / 60f); busy.Update(1 / 60f);
                for (int b = 0; b < still.World.Length; b++) same &= still.World[b].Equals(busy.World[b]);
                foreach (var l in still.Rig.Layers) same &= still.Vertices(l).SequenceEqual(busy.Vertices(l));
            }
            Ok("springs do not notice a change of clothes", same && busy.LookVersion > 100);

            // drawing: the picture really changes, and changes back
            s = Make(Cloth("shirt", "coat") + ",\"skins\":{\"outfit\":{\"options\":{\"school\":[\"shirt\"],\"winter\":[\"coat\"],\"both\":[\"shirt\",\"coat\"]}}}");
            var red = Solid(100, 100, 255); var blue = Solid(100, 100, 255); for (int i = 0; i < blue.Px.Length; i += 4) { blue.Px[i] = 0; blue.Px[i + 2] = 200; }
            var draw = new Raster(s.Rig, n => n == "coat.png" ? blue : red); string Colour() { var p = draw.Draw(s, new View { W = 400, H = 400, Scale = 1 }, null).Px; int o = 4 * (150 * 400 + 150); return $"{p[o]} {p[o + 1]} {p[o + 2]} {p[o + 3]}"; }
            Same("draws the first outfit", Colour(), "200 0 0 255"); s.Wear("outfit", "winter"); Same("draws the second", Colour(), "0 0 200 255"); s.Wear("outfit", "both"); Same("layer order decides, not option order", Colour(), "0 0 200 255"); s.Wear("outfit", null); Same("draws nothing", Colour(), "0 0 0 0"); s.Wear("outfit", "school"); Same("draws the first again", Colour(), "200 0 0 255");

            // messages
            string Skins(string body) => Cloth("shirt", "coat") + ",\"skins\":{" + body + "}";
            Error("unknown layer in an option", Skins("\"o\":{\"options\":{\"x\":[\"shirt\",\"caot\"]}}"), "skins.o.options.x[1]", "did you mean \"coat\"");
            Error("unknown layer in hide", Skins("\"o\":{\"options\":{\"x\":{\"hide\":[\"shrit\"]}}}"), "skins.o.options.x.hide[0]", "did you mean \"shirt\"");
            Error("not a layer name", Skins("\"o\":{\"options\":{\"x\":[3]}}"), "skins.o.options.x[0]", "expected text");
            Error("null layer name", Skins("\"o\":{\"options\":{\"x\":[null]}}"), "skins.o.options.x[0]", "required");
            Error("unknown default", Skins("\"o\":{\"default\":\"wintre\",\"options\":{\"winter\":[\"coat\"]}}"), "skins.o.default", "did you mean \"winter\"");
            Error("options missing", Skins("\"o\":{\"school\":[\"shirt\"]}"), "skins.o.options", "required");
            Error("options missing names the stray key", Skins("\"o\":{\"school\":[\"shirt\"]}"), "skins.o", "unknown key \"school\"");
            Error("options empty", Skins("\"o\":{\"options\":{}}"), "skins.o.options", "empty");
            Error("option of the wrong kind", Skins("\"o\":{\"options\":{\"x\":\"shirt\"}}"), "skins.o.options.x", "expected the layers to show");
            Error("shown and hidden", Skins("\"o\":{\"options\":{\"x\":{\"show\":[\"coat\",\"shirt\"],\"hide\":[\"shirt\"]}}}"), "skins.o.options.x.hide", "\"shirt\" is both shown and hidden");
            Error("misspelled key in an option", Skins("\"o\":{\"options\":{\"x\":{\"shows\":[\"coat\"]}}}"), "skins.o.options.x", "unknown key \"shows\"");
            Error("option named none", Skins("\"o\":{\"options\":{\"none\":[]}}"), "skins.o.options.none", "wearing nothing");
            Error("group with a dot", Skins("\"o.p\":{\"options\":{\"x\":[\"coat\"]}}"), "skins.o.p", "dot");
            Error("option twice", Skins("\"o\":{\"options\":{\"x\":[\"coat\"],\"x\":[\"shirt\"]}}"), "skins.o.options", "appears twice");
            Error("group twice", Skins("\"o\":{\"options\":{\"x\":[\"coat\"]}},\"o\":{\"options\":{\"x\":[\"coat\"]}}"), "skins", "appears twice");
            Ok("a group may share a bone's name", Load(Skins("\"a\":{\"options\":{\"b\":[\"coat\"]}}")).Ok);
            s = Make(wardrobe); Throws("wear an unknown group", () => s.Wear("outfti", "school"), "did you mean \"outfit\""); Throws("wear an unknown option", () => s.Wear("outfit", "wintr"), "did you mean \"winter\""); Throws("options are listed when none is close", () => s.Wear("hat", "sombrero"), "options: beret, none");
            Throws("worn of an unknown group", () => s.Worn("shoes"), "groups: outfit, hat"); Throws("wear without skins", () => Make(Cloth("face")).Wear("outfit", "x"), "no skins"); Same("a failed change changes nothing", Seen(s), "face shirt trim bangs");

            // rigging problems
            Ok("a sound wardrobe has no warnings", Doubts(Load(wardrobe.Replace(",\"gym\":{\"show\":[\"shirt\",\"trim\"]}", ""))).Count == 0, string.Join(" | ", Doubts(Load(wardrobe))));
            void Warns(string what, string body, string want) { var d = Doubts(Load(body)); Ok(what, d.Count == 1 && d[0].Contains(want), "got: " + string.Join(" | ", d)); }
            Warns("twins", wardrobe, "skins.outfit.options.gym: the option changes nothing: it looks the same as \"school\"");
            Warns("empty option", Skins("\"o\":{\"options\":{\"x\":[\"coat\"],\"bare\":[]}}"), "skins.o.options.bare: the option changes nothing");
            Warns("never visible", Skins("\"o\":{\"options\":{\"x\":{\"show\":[\"coat\"],\"hide\":[\"shirt\"]},\"y\":{\"hide\":[\"shirt\"]}}}"), "layers.shirt: the layer is never visible: every option of \"o\" hides it");
            string badge = Cloth("shirt", "coat", "badge>coat") + ",\"skins\":{\"o\":{\"options\":{\"winter\":[\"coat\"],\"school\":[\"shirt\"]}}}";
            Warns("clipped to a hidden layer", badge, "layers.badge: the layer is visible while \"coat\", which it clips to, is hidden: with o=school");
            Warns("clipped to a layer that starts hidden", badge.Replace("{\"options\"", "{\"default\":\"school\",\"options\""), "in the default outfit");
            Warns("a switch can be off", Cloth("coat", "badge>coat") + ",\"skins\":{\"o\":{\"options\":{\"on\":[\"coat\"]}}}", "with o=none");
            Ok("shown together", Doubts(Load(badge.Replace("[\"coat\"]", "[\"coat\",\"badge\"]"))).Count == 0);
            Warns("hidden by another group", badge.Replace("[\"coat\"]", "[\"coat\",\"badge\"]").Replace("\"skins\":{", "\"skins\":{\"cape\":{\"default\":null,\"options\":{\"long\":{\"hide\":[\"coat\"]}}},"), "with cape=long");

            // the pairwise reasoning gives the same answers as trying every combination
            uint seed = 7; int Rnd(int n) { seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5; return (int)(seed >> 8) % n; } int wrong = 0, found = 0; string example = "";
            for (int round = 0; round < 400; round++)
            {
                string Pick(int mask) => "[" + string.Join(",", Enumerable.Range(0, 4).Where(i => (mask >> i & 1) != 0).Select(i => $"\"L{i}\"")) + "]";
                string group(int g) => $"\"g{g}\":{{{(Rnd(2) == 0 ? "\"default\":null," : "")}\"options\":{{" + string.Join(",", Enumerable.Range(0, 1 + Rnd(3)).Select(k => { int show = Rnd(16) & Rnd(16), hide = Rnd(16) & Rnd(16) & ~show; return $"\"o{k}\":{{\"show\":{Pick(show)},\"hide\":{Pick(hide)}}}"; })) + "}}";
                string body = Cloth("L0", "L1>L0", "L2", "L3>L2") + ",\"skins\":{" + string.Join(",", Enumerable.Range(0, 3).Select(group)) + "}"; s = Make(body); var gs = s.Rig.SkinGroups; var doubts = Doubts(s.Rig);
                var choices = gs.Select(g => g.Options.Select(o => o.Name).Concat(g.Default < 0 || g.Options.Count == 1 ? new[] { "none" } : new string[0]).ToArray()).ToArray();
                IEnumerable<string[]> All(params string[][] c) => from a in c[0] from b in c[1] from d in c[2] select new[] { a, b, d };
                bool[] Look(string[] wear) { for (int g = 0; g < 3; g++) s.Wear("g" + g, wear[g]); return s.Rig.Layers.Select(s.Visible).ToArray(); }
                var looks = All(choices).Select(Look).ToList(); var said = new HashSet<string>(); // what a full search finds
                for (int l = 0; l < 4; l++) { if (!looks.Any(x => x[l])) said.Add($"layers.L{l} never"); else if (l % 2 == 1 && looks.Any(x => x[l] && !x[l - 1])) said.Add($"layers.L{l} clips"); }
                for (int g = 0; g < 3; g++) foreach (var o in gs[g].Options)
                    { var with = choices.ToArray(); with[g] = new[] { o.Name }; var without = choices.ToArray(); without[g] = new[] { "none" }; if (All(with).Select(Look).Zip(All(without).Select(Look), (a, b) => a.SequenceEqual(b)).All(x => x)) said.Add($"skins.g{g}.options.{o.Name} nothing"); }
                var got = new HashSet<string>(doubts.Where(d => !d.Contains("the same as \"")).Select(d => d.Substring(0, d.IndexOf(':')) + (d.Contains("never") ? " never" : d.Contains("clips") ? " clips" : " nothing")));
                bool ok = said.SetEquals(got); found += said.Count;
                foreach (var d in doubts.Where(d => d.Contains("clips"))) // the outfit it names really shows the problem
                {
                    s = new Skel(s.Rig); int l = d[8] - '0'; int w = d.IndexOf(": with "); if (w > 0) foreach (var p in d.Substring(w + 7).Split(',')) s.Wear(p.Split('=')[0], p.Split('=')[1]);
                    ok &= s.Visible(s.Rig.Layers[l]) && !s.Visible(s.Rig.Layers[l - 1]);
                    string[] start = gs.Select(g => g.Default < 0 ? "none" : g.Options[g.Default].Name).ToArray(); int Far(string[] wear) => wear.Where((o, i) => o != start[i]).Count();
                    ok &= (w > 0 ? d.Substring(w + 7).Split(',').Length : 0) == All(choices).Where(c => { var x = Look(c); return x[l] && !x[l - 1]; }).Min(Far); // and is the nearest such one
                }
                if (!ok) { wrong++; example = body + "\n said " + string.Join(", ", said) + "\n got " + string.Join(" | ", doubts); }
            }
            Ok("pairwise checks agree with a full search", wrong == 0 && found > 200, $"{wrong} of 400 differ, {found} problems\n{example}");
        }
    }
}
