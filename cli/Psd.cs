// Reads the pixel layers of an 8-bit RGB PSD file, back to front.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace Woora.Cli
{
    public sealed class PsdLayer { public string Name; public int X, Y; public bool Hidden; public string Mode = "norm"; public Picture Image; } // Mode: the four letters PSD has for a blend mode

    public static class Psd
    {
        static readonly string[] Modes = { "norm normal", "pass normal", "mul  multiply", "lddg add", "add  add", "scrn screen", "diss dissolve", "dark darken", "idiv color burn", "lbrn linear burn", "dkCl darker color", "lite lighten", "div  color dodge", "lgCl lighter color",
            "over overlay", "sLit soft light", "hLit hard light", "vLit vivid light", "lLit linear light", "pLit pin light", "hMix hard mix", "diff difference", "smud exclusion", "fsub subtract", "fdiv divide", "hue  hue", "sat  saturation", "colr color", "lum  luminosity" };
        /// <summary>The blend mode of a rig for that of a PSD layer, or null if a rig has no such mode. name is what painting programs call it.</summary>
        public static string Blend(string mode, out string name)
        {
            name = Array.Find(Modes, m => m.StartsWith(mode.PadRight(4) + " ", StringComparison.Ordinal))?.Substring(5) ?? mode.Trim(); return name == "normal" || name == "multiply" || name == "add" || name == "screen" ? name : null;
        }

        /// <summary>folders gets the groups that blend as a whole.</summary>
        public static List<PsdLayer> Read(string path, out int width, out int height, List<PsdLayer> folders = null)
        {
            var b = File.ReadAllBytes(path); int p = 0;
            int U8() { if (p >= b.Length) throw new InvalidDataException("the PSD file is cut short"); return b[p++]; }
            int U16() => U8() << 8 | U8(); int I16() => (short)U16(); int I32() => U16() << 16 | U16();
            string Tag(int n) { if (p + n > b.Length) throw new InvalidDataException("the PSD file is cut short"); var s = Encoding.ASCII.GetString(b, p, n); p += n; return s; }
            if (Tag(4) != "8BPS" || U16() != 1) throw new InvalidDataException("not a PSD file (PSB is not supported)");
            p += 6; U16(); height = I32(); width = I32(); int bits = U16(), mode = U16();
            if (bits != 8 || mode != 3) throw new InvalidDataException("only 8-bit RGB PSD is supported");
            p += 4 + I32At(b, p); p += 4 + I32At(b, p);          // colour data, resources
            var result = new List<PsdLayer>(); int total = I32(); if (total == 0) return result;
            I32(); int count = Math.Abs(I16());
            var recs = new List<(PsdLayer l, int w, int h, List<(int id, int len)> ch, bool skip)>();
            for (int i = 0; i < count; i++)
            {
                int top = I32(), left = I32(), bottom = I32(), right = I32(), n = U16(); var ch = new List<(int, int)>();
                for (int c = 0; c < n; c++) { int id = I16(); ch.Add((id, I32())); }
                Tag(4); string blend = Tag(4); int opacity = U8(); U8(); int flags = U8(); U8(); int extra = I32(), end = p + extra;
                p += 4 + I32At(b, p); p += 4 + I32At(b, p);
                int nl = U8(); string name = Encoding.UTF8.GetString(b, p, nl); p += nl; p += (4 - (nl + 1) % 4) % 4;
                bool divider = false; int group = 0;
                while (p + 12 <= end)
                {
                    Tag(4); string key = Tag(4); int len = I32(), next = p + len + (len & 1);
                    if (key == "luni") { int k = I32(); name = Encoding.BigEndianUnicode.GetString(b, p, 2 * k).TrimEnd('\0'); }
                    else if (key == "lsct") { group = I32(); divider = group != 0; }
                    p = next;
                }
                p = end; if ((group == 1 || group == 2) && blend != "pass") folders?.Add(new PsdLayer { Name = name, Mode = blend });
                recs.Add((new PsdLayer { Name = name, Mode = blend, X = left, Y = top, Hidden = (flags & 2) != 0 || opacity == 0 }, right - left, bottom - top, ch, divider));
            }
            foreach (var (l, w, h, ch, skip) in recs)
            {
                bool use = !skip && w > 0 && h > 0; var pic = use ? new Picture(w, h) : null; bool alpha = false;
                foreach (var (id, len) in ch)
                {
                    int end = p + len;
                    if (use && id >= -1 && id <= 2)
                    {
                        var plane = Plane(b, p, end, w, h); int o = id < 0 ? 3 : id; alpha |= id < 0;
                        for (int i = 0; i < plane.Length; i++) pic.Px[4 * i + o] = plane[i];
                    }
                    p = end;
                }
                if (!use) continue;
                if (!alpha) for (int i = 3; i < pic.Px.Length; i += 4) pic.Px[i] = 255;
                l.Image = pic; result.Add(l);
            }
            return result;
        }
        static int I32At(byte[] b, int i) => b[i] << 24 | b[i + 1] << 16 | b[i + 2] << 8 | b[i + 3];

        static byte[] Plane(byte[] b, int p, int end, int w, int h)
        {
            var o = new byte[w * h]; int kind = b[p] << 8 | b[p + 1]; p += 2;
            if (kind == 0) Buffer.BlockCopy(b, p, o, 0, o.Length);
            else if (kind == 1)
            {
                int q = p + 2 * h;
                for (int y = 0; y < h; y++)
                {
                    int stop = q + (b[p + 2 * y] << 8 | b[p + 2 * y + 1]), x = 0;
                    while (q < stop && x < w)
                    {
                        int c = (sbyte)b[q++];
                        if (c >= 0) { for (int k = 0; k <= c && x < w; k++) o[y * w + x++] = b[q + k]; q += c + 1; }
                        else if (c != -128) { for (int k = 0; k < 1 - c && x < w; k++) o[y * w + x++] = b[q]; q++; }
                    }
                    q = stop;
                }
            }
            else
            {
                using var z = new ZLibStream(new MemoryStream(b, p, end - p), CompressionMode.Decompress); int got = 0;
                while (got < o.Length) { int k = z.Read(o, got, o.Length - got); if (k <= 0) break; got += k; }
                if (kind == 3) for (int y = 0; y < h; y++) for (int x = 1; x < w; x++) o[y * w + x] += o[y * w + x - 1];
            }
            return o;
        }
    }
}
