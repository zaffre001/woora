// 8-bit PNG reading and writing.
using System;
using System.IO;
using System.IO.Compression;

namespace Woora.Cli
{
    /// <summary>Straight-alpha RGBA picture.</summary>
    public sealed class Picture
    {
        public int W, H; public byte[] Px;
        /// <summary>Where it was cut out of a larger picture, x, y, and the size of that picture. A PNG keeps them in oFFs and in caNv, the chunk of ImageMagick for it. Null when nobody said.</summary>
        public int[] Origin, Canvas;
        public Picture(int w, int h) { W = w; H = h; Px = new byte[w * h * 4]; }
        public AlphaImage Alpha() { var a = new byte[W * H]; for (int i = 0; i < a.Length; i++) a[i] = Px[4 * i + 3]; return new AlphaImage { W = W, H = H, A = a }; }
        public Picture Cut(int x, int y, int w, int h) { var r = new Picture(w, h); for (int j = 0; j < h; j++) Buffer.BlockCopy(Px, 4 * ((y + j) * W + x), r.Px, 4 * j * w, 4 * w); return r; }
        /// <summary>Smallest rectangle holding every visible pixel: x, y, w, h. Null when empty.</summary>
        public int[] Bounds()
        {
            int x0 = W, y0 = H, x1 = -1, y1 = -1;
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) if (Px[4 * (y * W + x) + 3] > 0) { x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = y; }
            return x1 < 0 ? null : new[] { x0, y0, x1 - x0 + 1, y1 - y0 + 1 };
        }
    }

    public static class Png
    {
        static readonly byte[] Sig = { 137, 80, 78, 71, 13, 10, 26, 10 };
        static int I32(byte[] b, int i) => b[i] << 24 | b[i + 1] << 16 | b[i + 2] << 8 | b[i + 3];

        public static Picture Read(string path)
        {
            var b = File.ReadAllBytes(path);
            for (int i = 0; i < 8; i++) if (b.Length < 33 || b[i] != Sig[i]) throw new InvalidDataException("not a PNG file");
            int w = 0, h = 0, type = 0; byte[] pal = null, trns = null; int[] origin = null, canvas = null; var idat = new MemoryStream();
            for (int p = 8; p + 8 <= b.Length;)
            {
                int n = I32(b, p); string t = System.Text.Encoding.ASCII.GetString(b, p + 4, 4); int d = p + 8;
                if (n < 0 || d + n > b.Length) throw new InvalidDataException("the PNG file is cut short");
                if (t == "IHDR")
                {
                    w = I32(b, d); h = I32(b, d + 4); type = b[d + 9];
                    if (b[d + 8] != 8 || b[d + 12] != 0) throw new InvalidDataException("only 8-bit, non-interlaced PNG is supported");
                    if (w <= 0 || h <= 0 || (long)w * h > 1 << 28) throw new InvalidDataException("bad PNG size");
                }
                else if (t == "PLTE") pal = b.AsSpan(d, n).ToArray();
                else if (t == "tRNS") trns = b.AsSpan(d, n).ToArray();
                else if (t == "oFFs" && n == 9 && b[d + 8] == 0) origin = new[] { I32(b, d), I32(b, d + 4) }; // 0: in pixels
                else if (t == "caNv" && n == 16) canvas = new[] { I32(b, d), I32(b, d + 4) };
                else if (t == "IDAT") idat.Write(b, d, n);
                else if (t == "IEND") break;
                p = d + n + 4;
            }
            int ch = type switch { 0 => 1, 2 => 3, 3 => 1, 4 => 2, 6 => 4, _ => throw new InvalidDataException("unknown PNG colour type") }, row = w * ch;
            idat.Position = 0; var raw = new byte[(row + 1) * h]; int got = 0;
            using (var z = new ZLibStream(idat, CompressionMode.Decompress)) while (got < raw.Length) { int k = z.Read(raw, got, raw.Length - got); if (k <= 0) throw new InvalidDataException("the PNG data is cut short"); got += k; }
            var r = new Picture(w, h) { Origin = origin, Canvas = canvas }; var prev = new byte[row]; var cur = new byte[row];
            for (int y = 0; y < h; y++)
            {
                int s = y * (row + 1), f = raw[s];
                for (int i = 0; i < row; i++)
                {
                    int a = i >= ch ? cur[i - ch] : 0, u = prev[i], c = i >= ch ? prev[i - ch] : 0, v = raw[s + 1 + i];
                    if (f == 1) v += a; else if (f == 2) v += u; else if (f == 3) v += (a + u) >> 1;
                    else if (f == 4) { int q = a + u - c, pa = Math.Abs(q - a), pb = Math.Abs(q - u), pc = Math.Abs(q - c); v += pa <= pb && pa <= pc ? a : pb <= pc ? u : c; }
                    cur[i] = (byte)v;
                }
                for (int x = 0; x < w; x++)
                {
                    int o = 4 * (y * w + x), i = x * ch; byte A = 255, R, G, B;
                    if (type == 3) { int q = cur[i]; R = pal[3 * q]; G = pal[3 * q + 1]; B = pal[3 * q + 2]; if (trns != null && q < trns.Length) A = trns[q]; }
                    else if (ch < 3) { R = G = B = cur[i]; if (ch == 2) A = cur[i + 1]; }
                    else { R = cur[i]; G = cur[i + 1]; B = cur[i + 2]; if (ch == 4) A = cur[i + 3]; }
                    r.Px[o] = R; r.Px[o + 1] = G; r.Px[o + 2] = B; r.Px[o + 3] = A;
                }
                (prev, cur) = (cur, prev);
            }
            return r;
        }

        static readonly uint[] Crc = MakeCrc();
        static uint[] MakeCrc() { var t = new uint[256]; for (uint n = 0; n < 256; n++) { uint c = n; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1; t[n] = c; } return t; }

        public static void Write(string path, Picture p) { Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))); File.WriteAllBytes(path, Bytes(p)); }
        public static byte[] Bytes(Picture p)
        {
            int row = p.W * 4; var raw = new byte[(row + 1) * p.H];
            for (int y = 0; y < p.H; y++)
            {
                int o = y * (row + 1); raw[o] = (byte)(y == 0 ? 1 : 2);
                for (int i = 0; i < row; i++) { int k = y * row + i; raw[o + 1 + i] = (byte)(p.Px[k] - (y == 0 ? (i >= 4 ? p.Px[k - 4] : 0) : p.Px[k - row])); }
            }
            var ms = new MemoryStream(); using (var z = new ZLibStream(ms, CompressionLevel.Optimal, true)) z.Write(raw, 0, raw.Length);
            var f = new MemoryStream(); f.Write(Sig, 0, 8);
            void Chunk(string t, byte[] d)
            {
                var b = new byte[d.Length + 12]; void Put(int at, uint v) { b[at] = (byte)(v >> 24); b[at + 1] = (byte)(v >> 16); b[at + 2] = (byte)(v >> 8); b[at + 3] = (byte)v; }
                Put(0, (uint)d.Length); System.Text.Encoding.ASCII.GetBytes(t, 0, 4, b, 4); Buffer.BlockCopy(d, 0, b, 8, d.Length);
                uint c = ~0u; for (int i = 4; i < 8 + d.Length; i++) c = Crc[(c ^ b[i]) & 255] ^ (c >> 8);
                Put(8 + d.Length, ~c); f.Write(b, 0, b.Length);
            }
            var h = new byte[13]; h[0] = (byte)(p.W >> 24); h[1] = (byte)(p.W >> 16); h[2] = (byte)(p.W >> 8); h[3] = (byte)p.W; h[4] = (byte)(p.H >> 24); h[5] = (byte)(p.H >> 16); h[6] = (byte)(p.H >> 8); h[7] = (byte)p.H; h[8] = 8; h[9] = 6;
            Chunk("IHDR", h); byte[] Ints(int size, params int[] v) { var o = new byte[size]; for (int i = 0; i < 4 * v.Length; i++) o[i] = (byte)(v[i / 4] >> 24 - 8 * (i % 4)); return o; }
            if (p.Origin != null) { Chunk("oFFs", Ints(9, p.Origin)); if (p.Canvas != null) Chunk("caNv", Ints(16, p.Canvas[0], p.Canvas[1], p.Origin[0], p.Origin[1])); }
            Chunk("IDAT", ms.ToArray()); Chunk("IEND", new byte[0]); return f.ToArray();
        }
    }
}
