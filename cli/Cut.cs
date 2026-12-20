// Command line side of layers that a game cuts.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Woora.Cli
{
    static partial class Program
    {
        /// <summary>Applies --cut "hair:100,300,250,310" to a pose, more of them with a semicolon between, and --after 0.3: so long the pieces have been falling.</summary>
        static void CutOption(Skel s)
        {
            if (!opt.TryGetValue("cut", out var all)) all = "";
            foreach (var one in all.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                int at = one.LastIndexOf(':'); var p = at < 0 ? null : one.Substring(at + 1).Split(',').Select(x => float.TryParse(x.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : float.NaN).ToArray();
                if (p == null) throw new Fail($"--cut expects layer:x,y,x,y with places of the canvas, got \"{one}\"");
                try { s.Cut(one.Substring(0, at).Split(',').Select(x => x.Trim()).ToArray(), p); } catch (ArgumentException e) { throw new Fail("--cut: " + e.Message); }
            }
            WeldOption(s); GrabOption(s); if (opt.ContainsKey("after") && !opt.ContainsKey("cut") && !opt.ContainsKey("grab")) throw new Fail("--after is the time since a --cut or a --grab");
            for (float left = Num("after", 0, 0, 60); left > 1e-6f; left -= 1 / 60f) s.Update(Math.Min(left, 1 / 60f));
        }

        /// <summary>Applies --weld "cuff:hand", with a fade "cuff:hand:40", more of them with a semicolon between.</summary>
        static void WeldOption(Skel s)
        {
            if (!opt.TryGetValue("weld", out var all)) return;
            foreach (var one in all.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var p = one.Split(':'); float fade = 0; if (p.Length < 2 || p.Length > 3 || p.Length == 3 && !float.TryParse(p[2].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out fade)) throw new Fail($"--weld expects layer:onto or layer:onto:fade, got \"{one}\"");
                bool met; try { met = s.Weld(p[0].Trim(), p[1].Trim(), fade); } catch (ArgumentException e) { throw new Fail("--weld: " + e.Message); } if (!met) throw new Fail($"--weld: \"{p[0].Trim()}\" and \"{p[1].Trim()}\" do not meet in this pose");
            }
        }

        /// <summary>Applies --grab "hair:300,500,400,450": the hand takes the layer at the first place and goes to the last in a third of a second. More hands with a semicolon between. --drop back lets go then, --drop keep leaves it bent.</summary>
        static void GrabOption(Skel s)
        {
            opt.TryGetValue("drop", out var drop); if (!opt.TryGetValue("grab", out var all)) { if (drop != null) throw new Fail("--drop says how a --grab ends"); return; }
            if (drop != null && drop != "back" && drop != "keep") throw new Fail($"--drop is back or keep, got \"{drop}\""); var hands = new List<(int hand, float[] way)>();
            foreach (var one in all.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                int at = one.LastIndexOf(':'); var p = one.Substring(at + 1).Split(',').Select(x => float.TryParse(x.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) && !float.IsInfinity(v) ? v : float.NaN).ToArray();
                if (at < 0 || p.Length < 4 || p.Length % 2 != 0 || p.Any(float.IsNaN)) throw new Fail($"--grab expects layer:x,y,x,y with the places of the canvas where the hand takes it and where it goes, got \"{one}\"");
                try { int h = s.Grab(one.Substring(0, at).Split(',').Select(x => x.Trim()).ToArray(), p[0], p[1]); if (h == 0) throw new Fail($"--grab: {one.Substring(0, at)} is not at {p[0]},{p[1]} in this pose"); hands.Add((h, p)); } catch (ArgumentException e) { throw new Fail("--grab: " + e.Message); }
            }
            for (int i = 1; i <= 40; i++)
            {
                foreach (var (hand, p) in hands) { float u = Math.Min(1, i / 20f) * (p.Length / 2 - 1); int k = Math.Min(p.Length / 2 - 2, (int)u); u -= k; s.Drag(hand, p[2 * k] + u * (p[2 * k + 2] - p[2 * k]), p[2 * k + 1] + u * (p[2 * k + 3] - p[2 * k + 1])); }
                s.Update(1 / 60f);
            }
            if (drop != null) foreach (var (hand, _) in hands) s.Drop(hand, drop == "keep");
        }

        static object InfoCut(Layer l) => !l.Cuts ? null : new { root = l.CutRoot, ink = l.Ink, width = l.Ink == null ? (float?)null : l.InkWide };

        static void CheckCuts(Action<string, string, string> add)
        {
            for (int i = 0; i < rig.Layers.Count; i++)
            {
                var l = rig.Layers[i]; if (!l.Cuts || l.Count == 0) continue; string at = $"layers[{l.Name}].cut";
                if (l.Ink != null)
                {
                    var p = Pic(l.Image); int x = (int)MathF.Floor(l.Ink[0] - l.X), y = (int)MathF.Floor(l.Ink[1] - l.Y);
                    if (x < 0 || y < 0 || x >= p.W || y >= p.H || p.Px[4 * (y * p.W + x) + 3] < 250) add(at + ".ink", "the picture is not solid there, so the line along a cut would be seen through or not at all", "name a place in the middle of the outline, in canvas pixels");
                }
                if (l.CutRoot != null && (l.CutRoot[0] < l.X || l.CutRoot[1] < l.Y || l.CutRoot[0] > l.X + l.W || l.CutRoot[1] > l.Y + l.H)) add(at + ".root", "the place lies outside of the picture", "name a place of the layer that stays, such as where hair grows from");
            }
        }
    }
}
