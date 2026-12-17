// Command line side of paths.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Woora.Cli
{
    static partial class Program
    {
        static object InfoPaths() => rig.Paths.Select(p => new
        {
            name = p.Name, bones = string.Join(" ", p.Bones.Select(b => rig.Bones[b].Name)), length = MathF.Round(p.Length * 10) / 10, closed = p.Closed, rotate = p.Turn.ToString().ToLowerInvariant(),
            at = p.Places.Take(p.Bones.Length).Select(o => MathF.Round((float)(o.S / p.Line.Length) * 1000) / 1000).ToArray(), // share of the way at which each bone lies in the picture
            carriedBy = string.Join(" ", p.Needs.Select(b => rig.Bones[b].Name)), stretch = p.Stretch, mix = p.Mix, channels = string.Join(" ", Rig.PathChannels(p))
        }).ToList();

        /// <summary>What can be told from the picture. bound: the bones and chains that something is bound to.</summary>
        internal static void CheckPaths(Rig rig, HashSet<string> bound, Action<string, string, string> add)
        {
            foreach (var p in rig.Paths)
            {
                string at = "paths." + p.Name; var stirs = Stirs(rig, rig.Bones.Count + rig.Iks.Count + p.Index);
                if (!rig.Bones.Any(b => stirs[b.Index] && bound.Contains(b.Chain?.Name ?? b.Name))) add(at, "no layer, area or point goes along with the bones of this path", "bind a layer to " + (p.Bones.Length == 1 ? "it" : "them"));
                // far from the curve a bone is swung around by every bend, and beside a tight one the bones bunch up
                float Beside(PathPlace o) => (float)Math.Sqrt(o.Side * o.Side + o.Ahead * o.Ahead); var far = p.Places.Take(p.Bones.Length).Select((o, i) => (px: Beside(o), bone: rig.Bones[p.Bones[i]].Name)).OrderByDescending(x => x.px).First();
                float room = Math.Max(8, p.Bones.Length == 1 ? p.Length / 4 : Math.Abs((float)p.Places[p.Bones.Length - 1].Way) / (p.Bones.Length - 1) / 2);
                if (far.px > room) add(at, $"\"{far.bone}\" is {far.px:0}px from the curve in the picture, and it keeps that distance", "let the curve run through the pivots of the bones");
                if (p.Closed) continue;
                for (int i = 0; i < p.Bones.Length; i++) { double s = p.Places[i].S, past = Math.Max(-s, s - p.Line.Length); if (past > 2) { add(at, $"\"{rig.Bones[p.Bones[i]].Name}\" is {past:0}px past the {(s < 0 ? "start" : "end")} of the curve in the picture, where it only goes straight on", "let the curve begin and end outside of the bones"); break; } }
            }
        }

        /// <summary>What happens in the clips. add(path, message, hint)</summary>
        static void CheckPaths(Action<string, string, string> add, Skin[] fit)
        {
            if (rig.Paths.Count == 0) return; const float Most = 60;
            foreach (var c in rig.Clips.Values)
            {
                var s = Dressed(fit); s.Play(c.Name); s.Settle(); int n = Math.Max(24, (int)MathF.Ceiling(c.Length * 30)); var past = new (float px, float t)[rig.Paths.Count]; var bent = new (float by, int k, float t)[past.Length];
                for (int f = 0; f <= n; f++)
                {
                    if (f > 0) s.Update(c.Length / n); float t = c.Length * f / n;
                    foreach (var p in rig.Paths)
                    {
                        float d = s.PastEnd(p); if (d > past[p.Index].px) past[p.Index] = (d, t); if (p.Turn == PathTurn.Keep || p.Mix + s.Channels[p.MixChannel] <= 0) continue;
                        float Way(int k) { var m = s.World[p.Bones[k]]; return MathF.Atan2(m.B, m.A); }
                        for (int k = 1; k < p.Bones.Length; k++) { float by = Math.Abs(MathF.IEEERemainder(Way(k) - Way(k - 1), 2 * MathF.PI)) * 180 / MathF.PI; if (by > bent[p.Index].by) bent[p.Index] = (by, k, t); }
                    }
                }
                foreach (var p in rig.Paths)
                {
                    var (px, t) = past[p.Index]; if (px > 0.5f) add($"clips.{c.Name}", $"a bone runs off the end of the path \"{p.Name}\": {px:0.0}px past it at {t:0.00}s", "there it goes straight on. Slide less, or make the curve longer" + (p.Stretch == 0 && p.Needs.Length > 1 ? "; if the curve gets shorter, stretch lets the bones move together" : ""));
                    var (by, k, at) = bent[p.Index]; if (by > Most) add($"clips.{c.Name}", $"the path \"{p.Name}\" bends more sharply than its bones are short: {by:0} degrees between \"{rig.Bones[p.Bones[k - 1]].Name}\" and \"{rig.Bones[p.Bones[k]].Name}\" at {at:0.00}s", "use more and shorter bones, or a wider bend");
                }
            }
        }

        /// <summary>The curve with a bar across its start, its points as rings, and a dot for each bone on it. X and Y turn canvas pixels into picture pixels.</summary>
        static void OverlayPaths(Pen pen, Skel s, Func<float, float> X, Func<float, float> Y)
        {
            foreach (var p in rig.Paths)
            {
                if (!s.Active(p)) continue; // belongs to other clothes
                float mix = Math.Min(1, Math.Max(0, p.Mix + s.Channels[p.MixChannel])), ink = 0.35f + 0.65f * mix; const uint line = 0xE06000, dot = 0x2060FF; int n = Math.Min(400, 12 * p.Count); // pale when it is turned off
                var at = Enumerable.Range(0, n + 1).Select(i => { s.PathPoint(p, (float)i / n, out var x, out var y, out _); return new[] { X(x), Y(y) }; }).ToList();
                foreach (var (w, col) in new[] { (6f, 0xFFFFFFu), (3f, line) }) for (int i = 1; i <= n; i++) pen.Line(at[i - 1][0], at[i - 1][1], at[i][0], at[i][1], col, w, ink);
                s.PathPoint(p, 0, out _, out _, out var way); float u = -MathF.Sin(way * MathF.PI / 180), v = MathF.Cos(way * MathF.PI / 180); pen.Line(at[0][0] - 9 * u, at[0][1] - 9 * v, at[0][0] + 9 * u, at[0][1] + 9 * v, line, 3.5f, ink);
                for (int i = 0; i < p.Count; i++) { s.PathKnot(p, i, out var x, out var y); pen.Circle(X(x), Y(y), 6, line, ink); pen.Circle(X(x), Y(y), 3.5f, 0xFFFFFF, ink); }
                foreach (int b in p.Bones) { var q = rig.Bones[b]; float x = X(s.World[b].X(q.X, q.Y)), y = Y(s.World[b].Y(q.X, q.Y)); pen.Circle(x, y, 5.5f, 0xFFFFFF, ink); pen.Circle(x, y, 4, dot, ink); }
                pen.Text(at[0][0] + 12, at[0][1] - 18, p.Name + (mix == 1 ? "" : $" mix {mix:0.##}"), line, 2, 0xFFFFFF);
            }
        }
    }
}
