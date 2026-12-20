// Command line side of outfits.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Woora.Cli
{
    static partial class Program
    {
        static readonly Skin Bare = new Skin { Name = "none" };

        /// <summary>What a group wears in normal use. Nothing counts when it is the default, or when it is the only other choice;
        /// a group that starts dressed and has several options is taken to always wear one of them.</summary>
        static List<Skin> Choices(SkinGroup g) { if (g is FaceGroup f) return (f.Options.Any(o => o.Name == Plain.Name) ? f.Options : f.Options.Prepend(Plain)).ToList(); var c = new List<Skin>(g.Options); if (g.Default < 0 || c.Count == 1) c.Add(Bare); return c; }
        static Skin Usual(SkinGroup g) => g.Default < 0 ? g is FaceGroup ? Plain : Bare : g.Options[g.Default];
        static bool Shows(Skin o, Layer l) => Array.IndexOf(o.Show, l.Index) >= 0;
        static bool Hides(Skin o, Layer l) => Array.IndexOf(o.Hide, l.Index) >= 0;

        static object InfoSkins() => rig.SkinGroups.Select(g => new
        {
            name = g.Name, @default = Usual(g).Name,
            options = g.Options.Select(o => new { name = o.Name, show = o.Show.Select(i => rig.Layers[i].Name), hide = o.Hide.Select(i => rig.Layers[i].Name), with = Brought(rig, o).Select(t => NameOf(rig, t)), tuck = InfoTuck(o.Tuck), waist = InfoWaist(o.Waist) })
        });

        /// <summary>Applies --wear group=option,group=none</summary>
        static void WearOption(Skel s)
        {
            Clothe(s); foreach (var p in List("set") ?? new string[0]) MustMove(s, p.Split('=')[0].Trim(), "--set");
        }
        static void Clothe(Skel s)
        {
            foreach (var p in List("wear") ?? new string[0]) { var kv = p.Split('='); if (kv.Length != 2) throw new Fail($"--wear expects group=option, got \"{p}\""); s.Wear(kv[0].Trim(), kv[1].Trim()); }
            TuckOption(s); FaceOption(s);
        }

        // ---- what an option brings: a number below the count of bones is a bone, helper or the first link of a chain, then come the limbs, then the paths ----

        static IEnumerable<int> Brought(Rig r, Skin o) => o.With.Concat(o.Limbs.Select(k => r.Bones.Count + k)).Concat(o.Paths.Select(k => r.Bones.Count + r.Iks.Count + k));
        /// <summary>The path that such a number stands for, or null.</summary>
        static BonePath PathOf(Rig r, int t) => t < r.Bones.Count + r.Iks.Count ? null : r.Paths[t - r.Bones.Count - r.Iks.Count];
        static bool Brings(Rig r, Skin o, int t) => PathOf(r, t) is BonePath p ? Array.IndexOf(o.Paths, p.Index) >= 0 : t < r.Bones.Count ? Array.IndexOf(o.With, t) >= 0 : Array.IndexOf(o.Limbs, t - r.Bones.Count) >= 0;
        static bool Brings(Rig r) => r.SkinGroups.Any(g => g.Options.Any(o => Brought(r, o).Any()));
        static string NameOf(Rig r, int t) => PathOf(r, t) is BonePath p ? p.Name : t >= r.Bones.Count ? r.Iks[t - r.Bones.Count].Name : r.Bones[t].Chain?.Name ?? r.Bones[t].Name;

        /// <summary>Everything some option brings that has to be on for this to move: itself and what it hangs from.</summary>
        static List<int> Above(Rig r, int t)
        {
            var l = new List<int>(); void Up(int b) { for (; b >= 0; b = r.Bones[b].Parent) Add(b); } void Add(int x) { if (!l.Contains(x) && r.SkinGroups.Any(g => g.Options.Any(o => Brings(r, o, x)))) l.Add(x); }
            if (PathOf(r, t) is BonePath p) { Add(t); foreach (int b in p.Bones) Up(b); } else if (t < r.Bones.Count) Up(t); else { Add(t); var k = r.Iks[t - r.Bones.Count]; Up(k.First); Up(k.Second); }
            return l;
        }

        /// <summary>Which bones move when this does: what hangs from it, the helpers that follow it and the limbs that reach for it.</summary>
        static bool[] Stirs(Rig r, int t)
        {
            var m = new bool[r.Bones.Count]; var path = PathOf(r, t); int limb = path != null ? -1 : t - m.Length;
            foreach (int i in r.Order) { var b = r.Bones[i]; m[i] = i == t || limb >= 0 && (i == r.Iks[limb].First || i == r.Iks[limb].Second) || b.Parent >= 0 && m[b.Parent] || b.Helper != null && b.Helper.Needs.Any(k => m[k]) || b.Ik != null && m[b.Ik.Target] || b.Path != null && (b.Path == path || b.Path.Needs.Any(k => m[k])); }
            return m;
        }

        static string Wearing(List<SkinGroup> groups, Skin[] outfit)
        {
            string Of(bool face) => string.Join(",", groups.Select((g, i) => (g, o: outfit[i])).Where(p => p.g is FaceGroup == face && p.o != Usual(p.g)).Select(p => $"{p.g.Name}={p.o.Name}"));
            string wear = Of(false), on = Of(true); return on == "" ? wear : (wear == "" ? "" : wear + " and ") + "the face " + on;
        }

        /// <summary>Moving what is off shows nothing, and leaves the reader guessing why.</summary>
        static void MustMove(Skel s, string name, string option)
        {
            int dot = name.IndexOf('.'); if (dot >= 0) { if (name.EndsWith(".alpha")) return; name = name.Substring(0, dot); }
            int t = rig.Bones.FindIndex(b => b.Name == name || b.Chain?.Name == name), k = rig.Iks.FindIndex(x => x.Name == name), way = rig.Paths.FindIndex(x => x.Name == name);
            if (way >= 0 ? s.Active(rig.Paths[way]) : k >= 0 ? s.Active(rig.Iks[k]) : t < 0 || s.Active(rig.Bones[t])) return;
            if (way < 0 && k < 0 && rig.Bones[t].Chain is Chain inside) { var tuck = rig.Tucks.Find(q => Array.IndexOf(q.Top.Chains, inside.First) >= 0 && s.Tucked(rig.SkinGroups[q.Group].Name)); if (tuck != null) throw new Fail($"{option}: \"{name}\" does not move while it is tucked in; it does with --tuck {rig.SkinGroups[tuck.Group].Name}=over"); }
            var need = Above(rig, way >= 0 ? rig.Bones.Count + rig.Iks.Count + way : k >= 0 ? rig.Bones.Count + k : t).Select(a => (Func<Skin, bool>)(o => Brings(rig, o, a))).ToArray();
            var fit = Outfit(rig.SkinGroups, rig.SkinGroups.Select(g => g.Options.Append(Bare).ToList()).ToList(), o => true, need); string wear = fit == null ? "" : Wearing(rig.SkinGroups, fit);
            throw new Fail($"{option}: \"{name}\" does not move in this outfit" + (fit == null ? "" : wear == "" ? "; it does in the default outfit" : $"; it does with --wear {wear}"));
        }

        /// <summary>Outfits that between them wear every option that brings something, as a choice for each group. The first is the default one.</summary>
        static List<Skin[]> Fittings() => Fittings(rig);
        static List<Skin[]> Fittings(Rig rig)
        {
            var bring = rig.SkinGroups.Select(g => g.Options.Where(o => o != Usual(g) && Brought(rig, o).Any()).ToList()).ToList(); var all = new List<Skin[]>();
            for (int i = 0; i == 0 || bring.Any(b => b.Count >= i); i++) all.Add(rig.SkinGroups.Select((g, k) => i > 0 && bring[k].Count >= i ? bring[k][i - 1] : Usual(g)).ToArray());
            return all;
        }
        static Skel Dressed(Skin[] fit) => Dressed(rig, fit);
        static Skel Dressed(Rig rig, Skin[] fit) { var s = new Skel(rig); for (int g = 0; g < fit.Length; g++) s.Wear(rig.SkinGroups[g].Name, fit[g].Name); return s; }

        /// <summary>Reports a problem of one fitting, unless an earlier one had it too. The numbers and times in the message may differ.</summary>
        static Action<string, string, string> In(Skin[] fit, HashSet<string> said, Action<string, string, string> add) => (at, m, hint) =>
        {
            string wear = Wearing(rig.SkinGroups, fit); bool first = said.Add(at + " " + m.Split(new[] { " folds or tears ", ": " }, StringSplitOptions.None)[0]);
            if (wear == "") add(at, m, hint); else if (first) add(at, $"{m}, with {wear}", hint);
        };

        static void CheckSkins(Action<string, string, string> add) => CheckSkins(rig, add);
        internal static void CheckSkins(Rig rig, Action<string, string, string> add)
        {
            var groups = rig.FaceGroups.Count == 0 ? rig.SkinGroups : rig.SkinGroups.Concat(rig.FaceGroups).ToList(); var choices = groups.Select(Choices).ToList(); int clothes = rig.SkinGroups.Count; // faces show and hide layers as clothes do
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
                string wear = Wearing(groups, alone);
                if (l.Outside) { add("layers." + l.Name, $"the layer keeps the hole in the shape of \"{m.Name}\" while that layer is hidden: {(wear == "" ? "in the default outfit" : "with " + wear)}", "show and hide the two together, and a copy without the clip instead"); continue; }
                add("layers." + l.Name, $"the layer is visible while \"{m.Name}\", which it clips to, is hidden: {(wear == "" ? "in the default outfit" : "with " + wear)}", "show and hide the two together");
            }

            CheckBrought(rig, choices.Take(clothes).ToList(), l => rig.SkinGroups.Any(g => g.Options.Any(o => Shows(o, l))), add, out var matters);
            for (int g = 0; g < groups.Count; g++)
                for (int k = 0; k < groups[g].Options.Count; k++)
                {
                    var o = groups[g].Options[k]; bool face = g >= clothes; string at = $"{(face ? "faces" : "skins")}.{groups[g].Name}.options.{o.Name}"; var others = choices.Where((_, i) => i != g).ToList();
                    // showing matters if the other groups can leave the layer out, hiding if it can be there without this option
                    bool real = o.Show.Any(i => others.All(c => c.Any(x => !Shows(x, rig.Layers[i]) && !Hides(x, rig.Layers[i]))))
                             || o.Hide.Any(i => others.All(c => c.Any(x => !Hides(x, rig.Layers[i]))) && (!OnlyWorn(rig.Layers[i]) || others.Any(c => c.Any(x => Shows(x, rig.Layers[i])))))
                             || (face ? o is Face f && f.Holds.Length > 0 : matters(g, o));
                    if (!real && face) { add(at, "the expression changes nothing: it looks the same as the picture as drawn", "name the layers it shows or hides, or the controls it sets"); continue; }
                    if (!real) { add(at, "the option changes nothing: it looks the same as wearing none", Brought(rig, o).Any() ? "no layer that can be seen with it is bound to what it brings" : o.Show.Length + o.Hide.Length == 0 ? "name the layers it shows or hides" : "its layers look the same without it"); continue; }
                    var twin = groups[g].Options.Take(k).FirstOrDefault(x => new HashSet<int>(x.Show).SetEquals(o.Show) && new HashSet<int>(x.Hide).SetEquals(o.Hide) && new HashSet<int>(Brought(rig, x)).SetEquals(Brought(rig, o)) && SameHolds(x, o) && x.Tuck == null == (o.Tuck == null) && x.Waist == null == (o.Waist == null));
                    if (twin != null) add(at, $"the {(face ? "expression" : "option")} changes nothing: it looks the same as \"{twin.Name}\"", null);
                }
        }
        static int Changes(List<SkinGroup> groups, Skin[] outfit) => outfit.Where((o, i) => o != Usual(groups[i])).Count();

        /// <summary>Layers that can be seen while what moves them is off, and whether an option matters by what it brings.</summary>
        static void CheckBrought(Rig rig, List<List<Skin>> choices, Func<Layer, bool> onlyWorn, Action<string, string, string> add, out Func<int, Skin, bool> matters)
        {
            matters = (g, o) => false; if (!Brings(rig)) return; var groups = rig.SkinGroups;
            var shares = rig.Layers.Select(l => { var d = new Dictionary<int, float>(); for (int i = 0; i < 4 * l.Count; i++) if (l.Weight[i] > 0.001f) { d.TryGetValue(l.BoneIx[i], out var w); d[l.BoneIx[i]] = w + l.Weight[i] / l.Count; } return d; }).ToList();
            var above = Enumerable.Range(0, rig.Bones.Count + rig.Iks.Count + rig.Paths.Count).Select(t => Above(rig, t)).ToList();

            foreach (var l in rig.Layers)
            {
                var off = new Dictionary<string, List<int>>(); bool worn = onlyWorn(l);
                foreach (int t in shares[l.Index].Keys.SelectMany(b => above[b]).Distinct())
                {
                    var f = Outfit(groups, choices, o => !Hides(o, l) && !Brings(rig, o, t), o => !worn || Shows(o, l)); if (f == null) continue;
                    string wear = Wearing(groups, f); if (!off.TryGetValue(wear, out var list)) off[wear] = list = new List<int>(); list.Add(t);
                }
                foreach (var f in off)
                {
                    // a layer that is always there, or that belongs to another group, may well have a part that moves only in some clothes, like a foot in high heels
                    bool apart = !groups.Any(g => g.Options.Any(o => Shows(o, l)) && g.Options.Any(o => f.Value.Any(t => Brings(rig, o, t))));
                    if (apart && shares[l.Index].Where(p => above[p.Key].Intersect(f.Value).Any()).Sum(p => p.Value) < 0.5f) continue;
                    string what = string.Join(", ", f.Value.Select(t => $"\"{NameOf(rig, t)}\"")); bool one = f.Value.Count == 1;
                    add("layers." + l.Name, $"the layer is visible while {what}, which {(one ? "moves" : "move")} it, {(one ? "is" : "are")} off: {(f.Key == "" ? "in the default outfit" : "with " + f.Key)}",
                        worn && !apart ? $"list {what} under \"with\" in every option that shows the layer" : "show the layer only in the options that bring " + (one ? "it" : "them"));
                }
            }

            matters = (g, o) =>
            {
                var rest = groups.Where((_, i) => i != g).ToList(); var others = choices.Where((_, i) => i != g).ToList();
                foreach (int t in Brought(rig, o))
                {
                    var stirs = Stirs(rig, t);
                    foreach (var l in rig.Layers)
                    {
                        if (Hides(o, l)) continue;
                        foreach (int b in shares[l.Index].Keys)
                        {
                            if (!stirs[b]) continue;
                            // the rest of what it takes comes from the other groups, which must not bring the same thing themselves.
                            // what hangs from it goes along even when it is off; what follows it has to be on
                            bool hangs = false; for (int p = b; p >= 0; p = rig.Bones[p].Parent) hangs |= p == t;
                            var needs = (hangs ? above[t] : above[t].Union(above[b])).Where(a => !Brings(rig, o, a)).Select(a => (Func<Skin, bool>)(x => Brings(rig, x, a))).ToList();
                            if (onlyWorn(l) && !Shows(o, l)) needs.Add(x => Shows(x, l));
                            if (Outfit(rest, others, x => !Hides(x, l) && !Brings(rig, x, t), needs.ToArray()) != null) return true;
                        }
                    }
                    // the game may ask for areas and points in any clothes
                    if (Carriers(rig).Any(b => stirs[b]) && Outfit(rest, others, x => !Brings(rig, x, t), above[t].Where(a => !Brings(rig, o, a)).Select(a => (Func<Skin, bool>)(x => Brings(rig, x, a))).ToArray()) != null) return true;
                }
                return false;
            };
        }

        /// <summary>The outfit nearest the default in which every choice fits and each need is met by some choice, or null.
        /// Trying every choice for every need is enough: the rest only have to fit, so each can be picked alone.</summary>
        static Skin[] Outfit(List<SkinGroup> groups, List<List<Skin>> choices, Func<Skin, bool> fits, params Func<Skin, bool>[] needs)
        {
            int n = choices.Count; Skin[] best = null; var rest = new Skin[n];
            for (int i = 0; i < n; i++) { var u = Usual(groups[i]); rest[i] = fits(u) ? u : choices[i].Find(o => fits(o)); if (rest[i] == null) return null; }
            var set = new Skin[n];
            void Meet(int k)
            {
                if (k == needs.Length) { var t = rest.Select((o, i) => set[i] ?? o).ToArray(); if (best == null || Changes(groups, t) < Changes(groups, best)) best = t; return; }
                for (int i = 0; i < n; i++) foreach (var a in choices[i])
                {
                    if (set[i] != null && set[i] != a || !fits(a) || !needs[k](a)) continue;
                    var was = set[i]; set[i] = a; Meet(k + 1); set[i] = was;
                }
            }
            Meet(0); return best;
        }

        static bool Wears(Skel s, Tuck t) => s.Worn(rig.SkinGroups[t.Group].Name) == rig.SkinGroups[t.Group].Options[t.Option].Name && s.Worn(rig.SkinGroups[t.Into].Name) == rig.SkinGroups[t.Into].Options[t.IntoOption].Name;

        static int Looks(string path)
        {
            Load(path); if (rig.SkinGroups.Count + rig.FaceGroups.Count == 0) throw new Fail("the rig has no skins, so there is nothing to compare; use view");
            var s = Posed(false); float at = Num("t", 0, 0, 3600); s.Settle(at); // one pose for every cell: clothes do not move it, unless they bring something that moves
            var all = rig.SkinGroups.Concat(rig.FaceGroups).Select(g => (group: g, options: Choices(g))).ToList(); int cols = Math.Min(6, all.Max(a => a.options.Count));
            var rows = new List<(SkinGroup group, List<Skin> options)>(); foreach (var (g, o) in all) for (int i = 0; i < o.Count; i += cols) rows.Add((g, o.Skip(i).Take(cols).ToList()));
            // every cell shows one change, so a top stays in or out whatever is put on after it, and both have a row of their own
            var tops = rig.Tucks.Select(t => rig.SkinGroups[t.Group].Name).Distinct().Where(g => rig.Tucks.Exists(t => rig.SkinGroups[t.Group].Name == g && Wears(s, t))).ToList(); foreach (var g in tops) s.Tuck(g, s.Tucked(g)); if (tops.Count > 0) cols = Math.Max(cols, 2);
            var v = Frame(300); int w = v.PxW, h = v.PxH; var sheet = new Picture(cols * (w + 6) - 6, (rows.Count + tops.Count) * (h + 24)); var pen = new Pen(sheet); pen.Fill(0x303030);
            for (int r = 0; r < rows.Count; r++)
            {
                var (g, options) = rows[r]; bool face = g is FaceGroup; string before = face ? null : s.Worn(g.Name);
                for (int i = 0; i < options.Count; i++)
                {
                    if (face) s.Face(options[i].Name, g.Name, 0); else s.Wear(g.Name, options[i].Name); if (face || Brings(rig)) s.Settle(at); int x = i * (w + 6), y = r * (h + 24); pen.Paste(raster.Draw(s, v, Bg()), x, y + 20);
                    string label = $"{g.Name} = {options[i].Name}"; int size = Pen.Width(label, 2) <= w - 8 ? 2 : 1; label = label.Substring(0, Math.Min(label.Length, Math.Max(1, (w - 4) / 6)));
                    pen.Text(x + 4, y + (size == 2 ? 4 : 8), label, 0xFFFFFF, size);
                }
                if (face) { s.Face(null, g.Name, 0); FaceOption(s); s.Settle(at); } else s.Wear(g.Name, before);
            }
            for (int r = 0; r < tops.Count; r++)
            {
                bool was = s.Tucked(tops[r]);
                for (int i = 0; i < 2; i++) { s.Tuck(tops[r], i == 1); s.Settle(at); int x = i * (w + 6), y = (rows.Count + r) * (h + 24); pen.Paste(raster.Draw(s, v, Bg()), x, y + 20); pen.Text(x + 4, y + 4, $"{tops[r]} {(i == 1 ? "in" : "over")}", 0xFFFFFF, 2); }
                s.Tuck(tops[r], was); s.Settle(at);
            }
            Out(new { image = Save(sheet, "looks.png"), size = new[] { sheet.W, sheet.H }, rows = rows.Select(r => new { group = r.group.Name, options = r.options.Select(o => o.Name) }), tucks = tops }); return 0;
        }
    }
}
