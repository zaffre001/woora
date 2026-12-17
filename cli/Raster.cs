// Draws a Skel to a picture without a GPU or a window.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Woora.Cli
{
    /// <summary>The part of the canvas to draw and how large.</summary>
    public struct View
    {
        public float X, Y, W, H, Scale;
        public float Turn; // the figure is drawn turned by this, radians clockwise about the middle of the view
        public int PxW => Math.Max(1, (int)MathF.Round(W * Scale)); public int PxH => Math.Max(1, (int)MathF.Round(H * Scale));
    }

    public sealed class Raster
    {
        sealed class Tex { public int W, H; public float[] P; }  // premultiplied 0..1
        readonly Rig rig; readonly Tex[] tex;
        public HashSet<string> Only, Hide;

        public Raster(Rig r, Func<string, Picture> images)
        {
            rig = r; tex = new Tex[r.Layers.Count];
            Parallel.For(0, tex.Length, i =>
            {
                var s = images(r.Layers[i].Image); var t = new Tex { W = s.W, H = s.H, P = new float[s.Px.Length] };
                for (int k = 0; k < s.Px.Length; k += 4) { float a = s.Px[k + 3] / 255f; t.P[k + 3] = a; for (int c = 0; c < 3; c++) t.P[k + c] = s.Px[k + c] / 255f * a; }
                tex[i] = t;
            });
        }

        /// <summary>bg is RGB 0..1, or null for a transparent picture.</summary>
        public Picture Draw(Skel skel, View v, float[] bg)
        {
            int k = v.Scale < 0.7f ? (int)MathF.Ceiling(0.7f / v.Scale) : 1;   // small pictures are drawn large and averaged down
            int W = v.PxW * k, H = v.PxH * k; float s = v.Scale * k; var fb = new float[W * H * 4];
            if (bg != null) for (int i = 0; i < fb.Length; i += 4) { fb[i] = bg[0]; fb[i + 1] = bg[1]; fb[i + 2] = bg[2]; fb[i + 3] = 1; }
            var masks = new Dictionary<int, float[]>();
            foreach (int at in skel.DrawOrder)
            {
                var l = rig.Layers[at]; float a = skel.Alpha(l);
                if (a <= 0 || l.Count == 0 || Only != null && !Only.Contains(l.Name) || Hide != null && Hide.Contains(l.Name)) continue;
                float[] mask = null;
                if (l.Clip >= 0 && !masks.TryGetValue(l.Clip, out mask))
                {
                    var m = rig.Layers[l.Clip]; mask = new float[W * H]; masks[l.Clip] = mask;
                    if (m.Count > 0) Mesh(m, skel.Vertices(m), v, s, W, H, null, mask, null, 1, null);
                }
                skel.Colors(l, out float cr, out float cg, out float cb, out float gr, out float gg, out float gb);
                Mesh(l, skel.Vertices(l), v, s, W, H, fb, null, mask, a, cr == 1 && cg == 1 && cb == 1 && gr == 0 && gg == 0 && gb == 0 ? null : new[] { cr, cg, cb, gr, gg, gb }, l.Outside);
            }
            var o = new Picture(W / k, H / k); float q = 1f / (k * k);
            Parallel.For(0, o.H, y =>
            {
                for (int x = 0; x < o.W; x++)
                {
                    float r = 0, g = 0, b = 0, a = 0;
                    for (int j = 0; j < k; j++) for (int i = 0; i < k; i++) { int p = 4 * ((y * k + j) * W + x * k + i); r += fb[p]; g += fb[p + 1]; b += fb[p + 2]; a += fb[p + 3]; }
                    a *= q; float u = a > 0 ? q / a * 255 : 0; int d = 4 * (y * o.W + x);
                    o.Px[d] = B(r * u); o.Px[d + 1] = B(g * u); o.Px[d + 2] = B(b * u); o.Px[d + 3] = B(a * 255);
                }
            });
            return o;
        }
        static byte B(float f) => (byte)Math.Min(255, Math.Max(0, f + 0.5f));

        void Mesh(Layer l, float[] vs, View v, float s, int W, int H, float[] fb, float[] outMask, float[] inMask, float alpha, float[] colors, bool outside = false)
        {
            // corners snap to 1/256 pixel, so triangles that share an edge never overlap or leave a gap
            const int F = 256; int n = l.Count; var X = new long[n]; var Y = new long[n]; var t = tex[l.Index];
            float sin = MathF.Sin(v.Turn), cos = MathF.Cos(v.Turn), mx = v.X + v.W * 0.5f, my = v.Y + v.H * 0.5f;
            for (int i = 0; i < n; i++)
            {
                float x = vs[2 * i], y = vs[2 * i + 1]; if (v.Turn != 0) { x -= mx; y -= my; (x, y) = (cos * x - sin * y + mx, sin * x + cos * y + my); }
                X[i] = (long)MathF.Round((x - v.X) * s * F); Y[i] = (long)MathF.Round((y - v.Y) * s * F);
            }
            const int Band = 48;
            Parallel.For(0, (H + Band - 1) / Band, band =>
            {
                int b0 = band * Band, b1 = Math.Min(H, b0 + Band);
                for (int q = 0; q < l.Tris.Length; q += 3)
                {
                    int a = l.Tris[q], b = l.Tris[q + 1], c = l.Tris[q + 2];
                    long area = (X[b] - X[a]) * (Y[c] - Y[a]) - (Y[b] - Y[a]) * (X[c] - X[a]);
                    if (area == 0) continue; if (area < 0) { (b, c) = (c, b); area = -area; }
                    int y0 = Math.Max(b0, (int)(Math.Min(Y[a], Math.Min(Y[b], Y[c])) / F) - 1), y1 = Math.Min(b1 - 1, (int)(Math.Max(Y[a], Math.Max(Y[b], Y[c])) / F) + 1); if (y0 > y1) continue;
                    int x0 = Math.Max(0, (int)(Math.Min(X[a], Math.Min(X[b], X[c])) / F) - 1), x1 = Math.Min(W - 1, (int)(Math.Max(X[a], Math.Max(X[b], X[c])) / F) + 1); if (x0 > x1) continue;
                    long ax = Y[b] - Y[c], ay = X[c] - X[b], bx = Y[c] - Y[a], by = X[a] - X[c], cx = Y[a] - Y[b], cy = X[b] - X[a];
                    int ka = Own(ax, ay), kb = Own(bx, by), kc = Own(cx, cy); double inv = 1.0 / area;
                    for (int y = y0; y <= y1; y++)
                    {
                        long py = (long)y * F + F / 2, px = (long)x0 * F + F / 2;
                        long wa = (px - X[b]) * ax + (py - Y[b]) * ay, wb = (px - X[c]) * bx + (py - Y[c]) * by, wc = (px - X[a]) * cx + (py - Y[a]) * cy;
                        for (int x = x0; x <= x1; x++, wa += ax * F, wb += bx * F, wc += cx * F)
                        {
                            if (wa < ka || wb < kb || wc < kc) continue;
                            float ua = (float)(wa * inv), ub = (float)(wb * inv), uc = 1 - ua - ub;
                            float u = ua * l.Uv[2 * a] + ub * l.Uv[2 * b] + uc * l.Uv[2 * c] - 0.5f, w = ua * l.Uv[2 * a + 1] + ub * l.Uv[2 * b + 1] + uc * l.Uv[2 * c + 1] - 0.5f;
                            int p = y * W + x; float k = alpha; if (inMask != null) { k *= outside ? 1 - inMask[p] : inMask[p]; if (k <= 0) continue; }
                            int iu = (int)MathF.Floor(u), iv = (int)MathF.Floor(w); float fu = u - iu, fv = w - iv;
                            float m00 = (1 - fu) * (1 - fv), m10 = fu * (1 - fv), m01 = (1 - fu) * fv, m11 = fu * fv;
                            int i00 = At(t, iu, iv), i10 = At(t, iu + 1, iv), i01 = At(t, iu, iv + 1), i11 = At(t, iu + 1, iv + 1); var P = t.P;
                            float A = ((i00 < 0 ? 0 : P[i00 + 3] * m00) + (i10 < 0 ? 0 : P[i10 + 3] * m10) + (i01 < 0 ? 0 : P[i01 + 3] * m01) + (i11 < 0 ? 0 : P[i11 + 3] * m11)) * k;
                            if (A <= 0) continue;
                            if (outMask != null) { outMask[p] += A * (1 - outMask[p]); continue; }
                            int d = 4 * p; float r = 1 - A;
                            for (int ch = 0; ch < 3; ch++)
                            {
                                float S = ((i00 < 0 ? 0 : P[i00 + ch] * m00) + (i10 < 0 ? 0 : P[i10 + ch] * m10) + (i01 < 0 ? 0 : P[i01 + ch] * m01) + (i11 < 0 ? 0 : P[i11 + ch] * m11)) * k;
                                if (colors != null) S = Math.Min(A, S * colors[ch] + A * colors[ch + 3]);
                                fb[d + ch] = l.Blend == Blend.Normal ? fb[d + ch] * r + S : Mix(l.Blend, fb[d + ch], fb[d + 3], S, A);
                            }
                            fb[d + 3] = fb[d + 3] * r + A;
                        }
                    }
                }
            });
        }
        /// <summary>One colour of the layer, S, over what is below, D, both multiplied by their alphas a and b. These are the W3C formulas: where nothing is below, every
        /// mode shows the layer as it is. Only add is cut off after the sum and not before, as a graphics card does it.</summary>
        static float Mix(Blend how, float D, float b, float S, float a) => how == Blend.Multiply ? D * (1 - a) + S * D + S * (1 - b) : how == Blend.Add ? Math.Min(b + a * (1 - b), D + S) : D + S - S * D;
        static int Own(long ex, long ey) => ex > 0 || ex == 0 && ey > 0 ? 0 : 1;  // an edge belongs to one of its two triangles
        static int At(Tex t, int x, int y) => x < 0 || y < 0 || x >= t.W || y >= t.H ? -1 : 4 * (y * t.W + x);
    }

    /// <summary>Lines, dots and text on top of a picture.</summary>
    public sealed class Pen
    {
        readonly Picture p; public Pen(Picture pic) { p = pic; } public int W => p.W; public int H => p.H;
        void Dot(int x, int y, uint rgb, float a)
        {
            if (x < 0 || y < 0 || x >= p.W || y >= p.H || a <= 0) return; int o = 4 * (y * p.W + x); float b = p.Px[o + 3] / 255f, n = a + b * (1 - a);
            for (int c = 0; c < 3; c++) p.Px[o + c] = (byte)(((rgb >> (16 - 8 * c) & 255) * a + p.Px[o + c] * b * (1 - a)) / n + 0.5f);
            p.Px[o + 3] = (byte)(n * 255 + 0.5f);
        }
        public void Line(float x0, float y0, float x1, float y1, uint rgb, float width = 2, float a = 1)
        {
            float r = width / 2 + 1, dx = x1 - x0, dy = y1 - y0, q = Math.Max(1e-6f, dx * dx + dy * dy);
            for (int y = (int)(Math.Min(y0, y1) - r); y <= Math.Max(y0, y1) + r; y++) for (int x = (int)(Math.Min(x0, x1) - r); x <= Math.Max(x0, x1) + r; x++)
            {
                float u = Math.Min(1, Math.Max(0, ((x - x0) * dx + (y - y0) * dy) / q)), ex = x - x0 - u * dx, ey = y - y0 - u * dy;
                Dot(x, y, rgb, a * Math.Min(1, Math.Max(0, width / 2 + 0.5f - MathF.Sqrt(ex * ex + ey * ey))));
            }
        }
        public void Circle(float x, float y, float r, uint rgb, float a = 1) => Line(x, y, x, y, rgb, 2 * r, a);
        // 5x7 letters from space to ~, five columns each, lowest bit on top
        const string Font =
            "000000000000005F00000007000700147F147F14242A7F2A12231308646236495620500008070300001C2241000041221C002A1C7F1C2A08083E08080080703000080808080800006060002010080402" +
            "3E5149453E00427F400072494949462141494D331814127F1027454545393C4A49493141211109073649494936464949291E000014000000403400000008142241141414141400412214080201590906" +
            "3E415D594E7C1211127C7F494949363E414141227F4141413E7F494949417F090909013E414151737F0808087F00417F41002040413F017F081422417F404040407F021C027F7F0408107F3E4141413E" +
            "7F090909063E4151215E7F09192946264949493203017F01033F4040403F1F2040201F3F4038403F631408146303047804036159494D43007F4141410204081020004141417F04020102044040404040" +
            "000307080020545478407F284444383844444428384444287F385454541800087E090218A4A49C787F0804047800447D40002040403D007F1028440000417F40007C047804787C080404783844444438" +
            "FC1824241818242418FC7C08040408485454542404043F44243C4040207C1C2040201C3C4030403C44281028444C9090907C4464544C440008364100000077000000413608000201020402";
        public static int Width(string s, int size) => s.Length * 6 * size;
        public void Text(float fx, float fy, string s, uint rgb, int size = 2, uint back = 0x000000)
        {
            int x0 = (int)fx, y0 = (int)fy;
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < s.Length; i++)
                {
                    int c = s[i] < 32 || s[i] > 126 ? '?' : s[i];
                    for (int col = 0; col < 5; col++)
                    {
                        int bits = Convert.ToInt32(Font.Substring(((c - 32) * 5 + col) * 2, 2), 16);
                        for (int row = 0; row < 8; row++)
                        {
                            if ((bits >> row & 1) == 0) continue; int x = x0 + (i * 6 + col) * size, y = y0 + row * size, g = pass == 0 ? 1 : 0;
                            for (int v = -g; v < size + g; v++) for (int u = -g; u < size + g; u++) Dot(x + u, y + v, pass == 0 ? back : rgb, pass == 0 ? 0.75f : 1);
                        }
                    }
                }
        }
        public void Paste(Picture s, int x, int y) { for (int j = 0; j < s.H; j++) for (int i = 0; i < s.W; i++) { int o = 4 * (j * s.W + i); Dot(x + i, y + j, (uint)(s.Px[o] << 16 | s.Px[o + 1] << 8 | s.Px[o + 2]), s.Px[o + 3] / 255f); } }
        public void Fill(uint rgb) { for (int i = 0; i < p.Px.Length; i += 4) { p.Px[i] = (byte)(rgb >> 16); p.Px[i + 1] = (byte)(rgb >> 8); p.Px[i + 2] = (byte)rgb; p.Px[i + 3] = 255; } }
    }
}
