// Command line side of areas and points.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Skel2D.Cli
{
    static partial class Program
    {
        /// <summary>Bones that carry an area or a point.</summary>
        static HashSet<int> Carriers(Rig r)
        {
            var s = new HashSet<int>(r.Points.Select(p => p.Bone));
            foreach (var a in r.Areas) for (int i = 0; i < a.Weight.Length; i++) if (a.Weight[i] > 0.001f) s.Add(a.BoneIx[i]); return s;
        }
        static object InfoAreas() => rig.Areas.Select(a => new { name = a.Name, shape = a.Round ? "ellipse" : "polygon", boundTo = string.Join(" ", Carriers(a)), box = Box(a.Rest), points = a.Count }).ToList();
        static object InfoPoints() => rig.Points.Select(p => new { name = p.Name, bone = rig.Bones[p.Bone].Name, at = new[] { p.X, p.Y }, angle = p.Angle }).ToList();
        static IEnumerable<string> Carriers(Area a) => Enumerable.Range(0, 4 * a.Count).Where(i => a.Weight[i] > 0.001f).Select(i => rig.Bones[a.BoneIx[i]]).Select(b => b.Chain?.Name ?? b.Name).Distinct();
        /// <summary>x, y, width, height</summary>
        static float[] Box(float[] p) { var x = p.Where((_, i) => i % 2 == 0).ToList(); var y = p.Where((_, i) => i % 2 == 1).ToList(); return new[] { x.Min(), y.Min(), x.Max() - x.Min(), y.Max() - y.Min() }; }

        /// <summary>--hit x,y: the area there, in canvas pixels.</summary>
        static string HitOption(Skel s)
        {
            var at = List("hit"); if (at.Length != 2 || !float.TryParse(at[0], out var x) || !float.TryParse(at[1], out var y)) throw new Fail("--hit must be x,y");
            return s.Hit(x, y);
        }

        /// <summary>add(path, message, hint)</summary>
        static void CheckAreas(Action<string, string, string> add) => CheckAreas(rig, add);
        internal static void CheckAreas(Rig rig, Action<string, string, string> add)
        {
            if (rig.Areas.Count == 0) return; var told = new bool[rig.Areas.Count];
            foreach (var a in rig.Areas)
            {
                var b = Box(a.Rest); if (b[0] >= rig.Width || b[1] >= rig.Height || b[0] + b[2] <= 0 || b[1] + b[3] <= 0) add("areas." + a.Name, $"the area is outside the canvas: x {b[0]:0}..{b[0] + b[2]:0}, y {b[1]:0}..{b[1] + b[3]:0}", "coordinates are pixels of the whole picture, not of one layer");
                if (Crossing(a.Rest, a.Count, out var x, out var y)) { told[a.Index] = true; add("areas." + a.Name, $"the outline crosses itself near ({x:0}, {y:0})", "list the points in order around the area"); }
                told[a.Index] |= !a.Bends; // moved as a whole it stays as it is
            }
            if (told.All(t => t)) return;
            void Look(Skel s, string when)
            {
                foreach (var a in rig.Areas) if (!told[a.Index] && Crossing(s.Area(a), a.Count, out var x, out var y)) { told[a.Index] = true; add("areas." + a.Name, $"the outline crosses itself {when}, near ({x:0}, {y:0})", "give each side of the joint an area of its own, or use a wider fade"); }
            }
            foreach (var fit in Fittings(rig)) // what an option brings bends areas too
            {
                string wear = Wearing(rig.SkinGroups, fit); if (wear != "") wear = ", with " + wear;
                foreach (var c in rig.Controls.Where(c => !c.Name.Contains('.'))) foreach (var v in new[] { c.Min, c.Max }) if (v != 0) { var s = Dressed(rig, fit); s.Set(c.Name, v); s.Settle(); Look(s, $"at {c.Name}={v:0.##}{wear}"); }
                foreach (var c in rig.Clips.Values) { var s = Dressed(rig, fit); s.Play(c.Name); s.Settle(); const int n = 24; for (int f = 0; f < n; f++) { if (f > 0) Run(s, c.Length / n); Look(s, $"in clip \"{c.Name}\" at {c.Length * f / n:0.##}s{wear}"); } }
            }
        }

        /// <summary>Whether an outline crosses itself, and where. The tiny loops that a fold leaves in the crook of a joint do not count.</summary>
        internal static bool Crossing(float[] p, int n, out float x, out float y)
        {
            double Part(int from, int to, double cx, double cy) { double s = 0, px = cx, py = cy; for (int k = from; k <= to; k++) { double qx = p[2 * k], qy = p[2 * k + 1]; s += (px - cx) * (qy - cy) - (qx - cx) * (py - cy); px = qx; py = qy; } return s / 2; } // of the loop that starts and ends at (cx, cy)
            double all = 0; for (int i = 0, j = n - 1; i < n; j = i++) all += (p[2 * j] - (double)p[0]) * (p[2 * i + 1] - (double)p[1]) - (p[2 * i] - (double)p[0]) * (p[2 * j + 1] - (double)p[1]); all /= 2;
            for (int i = 0; i < n; i++)
                for (int j = i + 2; j < n; j++)
                {
                    if (i == 0 && j == n - 1) continue; int a = 2 * i, b = 2 * (i + 1), c = 2 * j, d = 2 * ((j + 1) % n);
                    double ux = p[b] - (double)p[a], uy = p[b + 1] - (double)p[a + 1], vx = p[d] - (double)p[c], vy = p[d + 1] - (double)p[c + 1], wx = p[c] - (double)p[a], wy = p[c + 1] - (double)p[a + 1], det = ux * vy - uy * vx;
                    if (det == 0) continue; double s = (wx * vy - wy * vx) / det, t = (wx * uy - wy * ux) / det; if (s < 0 || s > 1 || t < 0 || t > 1) continue;
                    x = (float)(p[a] + s * ux); y = (float)(p[a + 1] + s * uy); double loop = Part(i + 1, j, x, y), rest = all - loop;
                    if (Math.Min(Math.Abs(loop), Math.Abs(rest)) > 0.01 * (Math.Abs(loop) + Math.Abs(rest))) return true;
                }
            x = y = 0; return false;
        }

        /// <summary>Outlines with their names, and an arrow for each point. X and Y turn canvas pixels into picture pixels.</summary>
        static void OverlayAreas(Pen pen, Skel s, Func<float, float> X, Func<float, float> Y)
        {
            foreach (var a in rig.Areas)
            {
                var p = s.Area(a); uint c = Hue[a.Index % Hue.Length];
                foreach (var (w, col) in new[] { (4.5f, 0xFFFFFFu), (2.2f, c) }) for (int i = 0, j = a.Count - 1; i < a.Count; j = i++) pen.Line(X(p[2 * j]), Y(p[2 * j + 1]), X(p[2 * i]), Y(p[2 * i + 1]), col, w);
            }
            foreach (var a in rig.Areas) { var b = Box(s.Area(a)); pen.Text(X(b[0] + b[2] / 2) - Pen.Width(a.Name, 2) / 2f, Y(b[1] + b[3] / 2) - 7, a.Name, Hue[a.Index % Hue.Length], 2, 0xFFFFFF); }
            foreach (var q in rig.Points)
            {
                s.Point(q, out var x, out var y, out var angle); float u = MathF.Cos(angle * MathF.PI / 180), v = MathF.Sin(angle * MathF.PI / 180); x = X(x); y = Y(y); const uint ink = 0xD6006C;
                foreach (var (w, col) in new[] { (6f, 0xFFFFFFu), (3f, ink) })
                {
                    pen.Circle(x, y, w + 1, col); float ex = x + 30 * u, ey = y + 30 * v; pen.Line(x, y, ex, ey, col, w);
                    pen.Line(ex, ey, ex - 9 * u - 6 * v, ey - 9 * v + 6 * u, col, w); pen.Line(ex, ey, ex - 9 * u + 6 * v, ey - 9 * v - 6 * u, col, w);
                }
                pen.Text(x - Pen.Width(q.Name, 2) / 2f, y + 11, q.Name, ink, 2, 0xFFFFFF);
            }
        }
    }
}
