// Bends places of the picture with the lattices that they are in, from the innermost outwards.
using System;

namespace Woora
{
    public sealed partial class Skel
    {
        float[][] handles; bool[] bent; // for each lattice: how far its handles are moved now, with a rim of one more on each side, and whether any is

        void StartLattices() { var all = Rig.Lattices; handles = new float[all.Count][]; bent = new bool[all.Count]; foreach (var g in all) handles[g.Index] = new float[2 * (g.Cols + 3) * (g.Rows + 3)]; }

        /// <summary>After PickForms, for the same lattices.</summary>
        void BendLattices(bool late, bool simulate)
        {
            foreach (var g in Rig.Lattices)
            {
                if (g.Form.Late != late || simulate && late && g.Form.Spring == null) continue;
                var o = handles[g.Index]; Array.Clear(o, 0, o.Length); int across = g.Cols + 1, w = g.Cols + 3; bool any = false;
                for (int k = Corners * g.Form.Index, end = k + Corners; k < end; k++)
                {
                    float s = formShare[k]; if (s == 0) continue; var m = g.Use.Move[formNode[k]]; if (m == null) continue; any = true;
                    for (int i = 0; i < m.Length; i += 2) { int c = i / 2 % across, r = i / 2 / across, at = 2 * ((r + 1) * w + c + 1); o[at] += s * m[i]; o[at + 1] += s * m[i + 1]; }
                }
                bent[g.Index] = any; if (!any) continue;
                // the rim goes on as straight as the last two, so that what is turned or stretched evenly stays even up to the edge
                for (int r = 1; r <= g.Rows + 1; r++) { Rim(o, r * w, 1); Rim(o, r * w + w - 1, -1); }
                for (int c = 0; c < w; c++) { Rim(o, c, w); Rim(o, (g.Rows + 2) * w + c, -w); }
            }
        }
        static void Rim(float[] o, int at, int step) { for (int i = 0; i < 2; i++) o[2 * at + i] = 2 * o[2 * (at + step) + i] - o[2 * (at + 2 * step) + i]; }

        static bool Any(Lattice g, bool[] bent) { for (; g != null; g = g.In) if (bent[g.Index]) return true; return false; }

        /// <summary>Takes a place of the picture through g and everything that g is in, before the bones move it. Between the handles runs a smooth curve through them (Catmull-Rom), so neighbouring cells join without a crease. Beyond the edge everything moves as the nearest place on it.</summary>
        public void Bend(Lattice g, ref float x, ref float y)
        {
            for (; g != null; g = g.In)
            {
                if (!bent[g.Index]) continue; Cell(x, g.X, g.W, g.Cols, out int c, out float u); Cell(y, g.Y, g.H, g.Rows, out int r, out float v); var o = handles[g.Index]; int w = g.Cols + 3; float dx = 0, dy = 0;
                Spread(u, out float u0, out float u1, out float u2, out float u3); Spread(v, out float v0, out float v1, out float v2, out float v3);
                for (int j = 0; j < 4; j++)
                {
                    float s = j == 0 ? v0 : j == 1 ? v1 : j == 2 ? v2 : v3; if (s == 0) continue; int k = 2 * ((r + j) * w + c);
                    dx += s * (u0 * o[k] + u1 * o[k + 2] + u2 * o[k + 4] + u3 * o[k + 6]); dy += s * (u0 * o[k + 1] + u1 * o[k + 3] + u2 * o[k + 5] + u3 * o[k + 7]);
                }
                x += dx; y += dy;
            }
        }
        static void Cell(float at, float from, float size, int n, out int i, out float u) { float p = Math.Min(n, Math.Max(0, (at - from) / size * n)); i = Math.Min(n - 1, (int)p); u = p - i; }
        static void Spread(float u, out float a, out float b, out float c, out float d) { float q = u * u, t = q * u; a = 0.5f * (-t + 2 * q - u); b = 0.5f * (3 * t - 5 * q + 2); c = 0.5f * (-3 * t + 4 * q + u); d = 0.5f * (t - q); }

        /// <summary>Where handle i of a lattice is now in the picture, before the bones move it.</summary>
        public void LatticePoint(Lattice g, int i, out float x, out float y) { FormPoint(g.Form, i, out float dx, out float dy); x = g.Form.Points[i][0] + dx; y = g.Form.Points[i][1] + dy; Bend(g.In, ref x, ref y); }
    }
}
