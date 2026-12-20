// Command line side of tops that go into trousers.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Woora.Cli
{
    static partial class Program
    {
        /// <summary>Applies --tuck group=in,group=over</summary>
        static void TuckOption(Skel s)
        {
            foreach (var p in List("tuck") ?? new string[0])
            {
                var kv = p.Split('='); string how = kv.Length == 2 ? kv[1].Trim() : ""; if (how != "in" && how != "over") throw new Fail($"--tuck expects group=in or group=over, got \"{p}\"");
                try { s.Tuck(kv[0].Trim(), how == "in"); } catch (ArgumentException e) { throw new Fail("--tuck: " + e.Message); }
            }
        }

        static object InfoTuck(TuckIn t) => t == null ? null : new { layers = t.Layers.Select(i => rig.Layers[i].Name), stiff = t.Chains.Select(i => rig.Bones[i].Chain.Name) };
        static object InfoWaist(Waist w) => w == null ? null : new { line = w.Line, layers = w.Layers.Select(i => rig.Layers[i].Name) };

        static void CheckTucks(Action<string, string, string> add) => CheckTucks(rig, i => Pic(i), add);
        internal static void CheckTucks(Rig rig, Func<string, Picture> images, Action<string, string, string> add)
        {
            Raster draw = null; string Place(int g, int o, string key) => $"skins.{rig.SkinGroups[g].Name}.options.{rig.SkinGroups[g].Options[o].Name}.{key}"; string Names(IEnumerable<int> l) => string.Join(", ", l.Select(i => $"\"{rig.Layers[i].Name}\""));
            for (int g = 0; g < rig.SkinGroups.Count; g++) for (int o = 0; o < rig.SkinGroups[g].Options.Count; o++)
            {
                var k = rig.SkinGroups[g].Options[o];
                if (k.Tuck != null && !rig.Tucks.Exists(t => t.Top == k.Tuck)) add(Place(g, o, "tuck"), "there is nothing to go into: no option of another group has a waist", "give the trousers or the skirt a \"waist\"");
                if (k.Waist != null && !rig.Tucks.Exists(t => t.Waist == k.Waist)) add(Place(g, o, "waist"), "nothing goes into it: no option of another group has \"tuck\"", "name the layers of the top that go in under its \"tuck\"");
                if (k.Tuck == null) continue;
                var left = rig.Layers.Where(l => l.Clip >= 0 && !l.Outside && Array.IndexOf(k.Tuck.Layers, l.Clip) >= 0 && Array.IndexOf(k.Show, l.Index) >= 0 && Array.IndexOf(k.Tuck.Layers, l.Index) < 0).Select(l => l.Index).ToList();
                if (left.Count > 0) add(Place(g, o, "tuck"), $"{Names(left)} {(left.Count == 1 ? "lies" : "lie")} on what goes in but {(left.Count == 1 ? "stays" : "stay")} outside", "list everything that is on the cloth");
            }
            var said = new HashSet<(TuckIn, int)>();
            foreach (var t in rig.Tucks)
            {
                string at = Place(t.Group, t.Option, "tuck"), into = $"{rig.SkinGroups[t.Into].Name}={rig.SkinGroups[t.Into].Options[t.IntoOption].Name}";
                var s = new Skel(rig); foreach (var g in rig.SkinGroups) s.Wear(g.Name, null); s.Wear(rig.SkinGroups[t.Group].Name, rig.SkinGroups[t.Group].Options[t.Option].Name); s.Wear(rig.SkinGroups[t.Into].Name, rig.SkinGroups[t.Into].Options[t.IntoOption].Name);

                // the top changes sides with everything that lies between it and the waist
                var own = rig.SkinGroups[t.Group].Options[t.Option].Show.Concat(rig.SkinGroups[t.Into].Options[t.IntoOption].Show).ToList(); int lo = Math.Min(t.Top.Layers.Min(), t.Waist.Layers.Min()), hi = Math.Max(t.Top.Layers.Max(), t.Waist.Layers.Max());
                bool Meets(Layer a, Layer b) => a.X < b.X + b.W && b.X < a.X + a.W && a.Y < b.Y + b.H && b.Y < a.Y + a.H;
                var between = Enumerable.Range(lo, hi - lo + 1).Where(i => !own.Contains(i) && !rig.SkinGroups.Any(g => g.Options.Any(x => Shows(x, rig.Layers[i]))) && t.Top.Layers.Any(k => Meets(rig.Layers[i], rig.Layers[k]))).Where(i => said.Add((t.Top, i))).ToList();
                if (between.Count > 0) add(at, $"{Names(between)} {(between.Count == 1 ? "lies" : "lie")} between the top and \"{into}\" in the drawing order, so the top changes sides with {(between.Count == 1 ? "it" : "them")}", "put the layers of the top and of the waist next to each other in layers");

                // what goes in must be behind something
                draw ??= new Raster(rig, images); var v = new View { W = rig.Width, H = rig.Height, Scale = Math.Min(1, 800f / Math.Max(rig.Width, rig.Height)) };
                Picture Of(int[] layers) { draw.Only = new HashSet<string>(layers.Select(i => rig.Layers[i].Name)); return draw.Draw(s, v, null); }
                var top = Of(t.Top.Layers); var cover = Of(t.Waist.Layers); int bare = 0, n = 0; float bx = 0, by = 0; var line = t.Waist.Line;
                for (int x = 0; x < top.W; x++)
                {
                    float px = (x + 0.5f) / v.Scale; if (px < line[0][0] || px > line[line.Length - 1][0]) continue; int i = 1; while (px > line[i][0]) i++; float y = line[i - 1][1] + (line[i][1] - line[i - 1][1]) * (px - line[i - 1][0]) / (line[i][0] - line[i - 1][0]);
                    for (int q = (int)MathF.Ceiling((y + 1.5f) * v.Scale); q < top.H; q++) { if (q < 0) continue; int p = 4 * (q * top.W + x) + 3; if (top.Px[p] < 128) continue; n++; if (cover.Px[p] < 128) { bare++; bx += px; by += (q + 0.5f) / v.Scale; } }
                }
                if (bare > 20 && bare > 0.02f * n) add(Place(t.Into, t.IntoOption, "waist"), $"\"{rig.SkinGroups[t.Group].Options[t.Option].Name}\" still shows below the line when it is tucked in, near ({bx / bare:0}, {by / bare:0})", "put the line on the upper edge of the waistband, from its left end to its right end, and check that its layers have no hole there");
            }
        }
    }
}
