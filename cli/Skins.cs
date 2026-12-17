// Command line side of outfits.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Skel2D.Cli
{
    static partial class Program
    {
        static readonly Skin Bare = new Skin { Name = "none" };

        /// <summary>What a group wears in normal use. Nothing counts when it is the default, or when it is the only other choice;
        /// a group that starts dressed and has several options is taken to always wear one of them.</summary>
        static List<Skin> Choices(SkinGroup g) { var c = new List<Skin>(g.Options); if (g.Default < 0 || c.Count == 1) c.Add(Bare); return c; }
        static Skin Usual(SkinGroup g) => g.Default < 0 ? Bare : g.Options[g.Default];
        static bool Shows(Skin o, Layer l) => Array.IndexOf(o.Show, l.Index) >= 0;
        static bool Hides(Skin o, Layer l) => Array.IndexOf(o.Hide, l.Index) >= 0;

        static object InfoSkins() => rig.SkinGroups.Select(g => new
        {
            name = g.Name, @default = Usual(g).Name,
            options = g.Options.Select(o => new { name = o.Name, show = o.Show.Select(i => rig.Layers[i].Name), hide = o.Hide.Select(i => rig.Layers[i].Name) })
        });

        /// <summary>Applies --wear group=option,group=none</summary>
        static void WearOption(Skel s)
        {
            var wear = List("wear"); if (wear == null) return;
            foreach (var p in wear) { var kv = p.Split('='); if (kv.Length != 2) throw new Fail($"--wear expects group=option, got \"{p}\""); s.Wear(kv[0].Trim(), kv[1].Trim()); }
        }

        static void CheckSkins(Action<string, string, string> add) => CheckSkins(rig, add);
        internal static void CheckSkins(Rig rig, Action<string, string, string> add)
        {
            var groups = rig.SkinGroups; var choices = groups.Select(Choices).ToList();
            bool OnlyWorn(Layer l) => groups.Any(g => g.Options.Any(o => Shows(o, l)));

            foreach (var l in rig.Layers)
            {
                // groups are chosen independently, so only a group that hides the layer whatever it wears can hide it for good
                int by = choices.FindIndex(c => c.All(o => Hides(o, l)));
                if (by >= 0) { add("layers." + l.Name, $"the layer is never visible: every option of \"{groups[by].Name}\" hides it", null); continue; }
                if (l.Clip < 0) continue; var m = rig.Layers[l.Clip]; if (!groups.Any(g => g.Options.Any(o => Shows(o, m) || Hides(o, m)))) continue;
                Func<Skin, bool> any = o => true, shows = OnlyWorn(l) ? o => Shows(o, l) : any;
                var alone = Outfit(groups, choices, o => !Hides(o, l), shows, o => Hides(o, m));
                if (OnlyWorn(m)) { var b = Outfit(groups, choices, o => !Hides(o, l) && !Shows(o, m), shows, any); if (alone == null || b != null && Changes(groups, b) < Changes(groups, alone)) alone = b; }
                if (alone == null) continue;
                string wear = string.Join(",", groups.Select((g, i) => (g, o: alone[i])).Where(p => p.o != Usual(p.g)).Select(p => $"{p.g.Name}={p.o.Name}"));
                add("layers." + l.Name, $"the layer is visible while \"{m.Name}\", which it clips to, is hidden: {(wear == "" ? "in the default outfit" : "with " + wear)}", "show and hide the two together");
            }

            for (int g = 0; g < groups.Count; g++)
                for (int k = 0; k < groups[g].Options.Count; k++)
                {
                    var o = groups[g].Options[k]; string at = $"skins.{groups[g].Name}.options.{o.Name}"; var others = choices.Where((_, i) => i != g).ToList();
                    // showing matters if the other groups can leave the layer out, hiding if it can be there without this option
                    bool real = o.Show.Any(i => others.All(c => c.Any(x => !Shows(x, rig.Layers[i]) && !Hides(x, rig.Layers[i]))))
                             || o.Hide.Any(i => others.All(c => c.Any(x => !Hides(x, rig.Layers[i]))) && (!OnlyWorn(rig.Layers[i]) || others.Any(c => c.Any(x => Shows(x, rig.Layers[i])))));
                    if (!real) { add(at, "the option changes nothing: it looks the same as wearing none", o.Show.Length + o.Hide.Length == 0 ? "name the layers it shows or hides" : "its layers look the same without it"); continue; }
                    var twin = groups[g].Options.Take(k).FirstOrDefault(x => new HashSet<int>(x.Show).SetEquals(o.Show) && new HashSet<int>(x.Hide).SetEquals(o.Hide));
                    if (twin != null) add(at, $"the option changes nothing: it looks the same as \"{twin.Name}\"", null);
                }
        }
        static int Changes(List<SkinGroup> groups, Skin[] outfit) => outfit.Where((o, i) => o != Usual(groups[i])).Count();

        /// <summary>The outfit nearest the default in which every choice fits and two needs are each met by some choice, or null.
        /// Trying every pair of choices for the two needs is enough: the rest only have to fit, so each can be picked alone.</summary>
        static Skin[] Outfit(List<SkinGroup> groups, List<List<Skin>> choices, Func<Skin, bool> fits, Func<Skin, bool> need1, Func<Skin, bool> need2)
        {
            int n = choices.Count; Skin[] best = null; var rest = new Skin[n];
            for (int i = 0; i < n; i++) { var u = Usual(groups[i]); rest[i] = fits(u) ? u : choices[i].Find(o => fits(o)); if (rest[i] == null) return null; }
            for (int i = 0; i < n; i++) foreach (var a in choices[i].Where(o => fits(o) && need1(o)))
                for (int j = 0; j < n; j++) foreach (var b in choices[j].Where(o => fits(o) && need2(o)))
                {
                    if (i == j && a != b) continue;
                    var t = (Skin[])rest.Clone(); t[i] = a; t[j] = b; if (best == null || Changes(groups, t) < Changes(groups, best)) best = t;
                }
            return best;
        }

        static int Looks(string path)
        {
            Load(path); if (rig.SkinGroups.Count == 0) throw new Fail("the rig has no skins, so there is nothing to compare; use view");
            var s = Posed(false); s.Settle(Num("t", 0, 0, 3600)); // one pose for every cell: clothes do not move it
            var all = rig.SkinGroups.Select(g => (group: g, options: Choices(g))).ToList(); int cols = Math.Min(6, all.Max(a => a.options.Count));
            var rows = new List<(SkinGroup group, List<Skin> options)>(); foreach (var (g, o) in all) for (int i = 0; i < o.Count; i += cols) rows.Add((g, o.Skip(i).Take(cols).ToList()));
            var v = Frame(300); int w = v.PxW, h = v.PxH; var sheet = new Picture(cols * (w + 6) - 6, rows.Count * (h + 24)); var pen = new Pen(sheet); pen.Fill(0x303030);
            for (int r = 0; r < rows.Count; r++)
            {
                var (g, options) = rows[r]; string before = s.Worn(g.Name);
                for (int i = 0; i < options.Count; i++)
                {
                    s.Wear(g.Name, options[i].Name); int x = i * (w + 6), y = r * (h + 24); pen.Paste(raster.Draw(s, v, Bg()), x, y + 20);
                    string label = $"{g.Name} = {options[i].Name}"; int size = Pen.Width(label, 2) <= w - 8 ? 2 : 1; label = label.Substring(0, Math.Min(label.Length, Math.Max(1, (w - 4) / 6)));
                    pen.Text(x + 4, y + (size == 2 ? 4 : 8), label, 0xFFFFFF, size);
                }
                s.Wear(g.Name, before);
            }
            Out(new { image = Save(sheet, "looks.png"), size = new[] { sheet.W, sheet.H }, rows = rows.Select(r => new { group = r.group.Name, options = r.options.Select(o => o.Name) }) }); return 0;
        }
    }
}
