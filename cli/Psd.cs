// Reads the pixel layers of an 8-bit RGB PSD file, back to front.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace Woora.Cli
{
    public sealed class PsdLayer
    {
        public string Name; public int X, Y; public bool Hidden; public Picture Image;   // Image is null for a layer without pixels
        public string Mode = "norm";                                                     // the four letters PSD has for a blend mode
        public float Opacity = 1; public bool Masked;                                    // what Image's alpha already holds, the folders' share included
        public PsdLayer Clip;                                                            // shown only inside this layer
        public bool Folder; public readonly List<string> Lost = new List<string>();      // what is in the file and could not be taken over
        internal PsdMask Mask; internal float Own = 1; internal PsdLayer Parent;
    }
    sealed class PsdMask
    {
        public int X, Y, W, H; public byte Outside; public float Density = 1; public byte[] Px;
        public float At(int x, int y) { x -= X; y -= Y; int v = Px != null && x >= 0 && y >= 0 && x < W && y < H ? Px[y * W + x] : Outside; return 1 - Density * (255 - v) / 255f; }
    }

    public static class Psd
    {
        static readonly string[] Modes = { "norm normal", "pass normal", "mul  multiply", "lddg add", "add  add", "scrn screen", "diss dissolve", "dark darken", "idiv color burn", "lbrn linear burn", "dkCl darker color", "lite lighten", "div  color dodge", "lgCl lighter color",
            "over overlay", "sLit soft light", "hLit hard light", "vLit vivid light", "lLit linear light", "pLit pin light", "hMix hard mix", "diff difference", "smud exclusion", "fsub subtract", "fdiv divide", "hue  hue", "sat  saturation", "colr color", "lum  luminosity" };
        /// <summary>The blend mode of a rig for that of a PSD layer, or null if a rig has no such mode. name is what painting programs call it.</summary>
        public static string Blend(string mode, out string name)
        {
            name = Array.Find(Modes, m => m.StartsWith(mode.PadRight(4) + " ", StringComparison.Ordinal))?.Substring(5) ?? mode.Trim(); return name == "normal" || name == "multiply" || name == "add" || name == "screen" ? name : null;
        }

        // layers that change what is below them and have no pixels of their own
        static readonly string[] Adjust = { "levl levels", "curv curves", "brit brightness", "CgEd brightness", "blnc color balance", "blwh black and white", "hue  hue", "hue2 hue and saturation", "selc selective color", "mixr channel mixer", "grdm gradient map", "phfl photo filter", "expA exposure", "vibA vibrance", "thrs threshold", "nvrt invert", "post posterize", "clrL color lookup" };

        /// <summary>The layers that have pixels or could have them, back to front. Masks and opacity, also those of folders, are worked into the pictures.
        /// folders gets every folder.</summary>
        public static List<PsdLayer> Read(string path, out int width, out int height, List<PsdLayer> folders = null)
        {
            try { return Parse(path, out width, out height, folders); }
            catch (Exception e) when (e is IndexOutOfRangeException || e is ArgumentException || e is OverflowException) { throw new InvalidDataException("the PSD file is cut short or damaged"); }
        }
        static List<PsdLayer> Parse(string path, out int width, out int height, List<PsdLayer> folders)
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
            var recs = new List<(PsdLayer l, int w, int h, List<(int id, int len)> ch, int group)>();
            for (int i = 0; i < count; i++)
            {
                int top = I32(), left = I32(), bottom = I32(), right = I32(), n = U16(); var ch = new List<(int, int)>();
                for (int c = 0; c < n; c++) { int id = I16(); ch.Add((id, I32())); }
                Tag(4); string blend = Tag(4); int opacity = U8(); bool clipped = U8() != 0; int flags = U8(); U8(); int extra = I32(), end = p + extra;
                var l = new PsdLayer { Mode = blend, X = left, Y = top, Hidden = (flags & 2) != 0 || opacity == 0 }; if (opacity > 0) l.Own = opacity / 255f;
                int size = I32(), after = p + size;
                if (size >= 18)
                {
                    int mt = I32(), ml = I32(), mb = I32(), mr = I32(); var m = new PsdMask { X = ml, Y = mt, W = Math.Max(0, mr - ml), H = Math.Max(0, mb - mt), Outside = (byte)U8() }; int f = U8();
                    if ((f & 16) != 0 && p < after)
                    {
                        int has = U8(); if ((has & 1) != 0) m.Density = U8() / 255f;
                        if ((has & 2) != 0) { var d = new byte[8]; for (int k = 7; k >= 0; k--) d[k] = (byte)U8(); if (BitConverter.ToDouble(d, 0) > 0) l.Lost.Add("feathered mask edge"); }
                    }
                    // A mask can be switched off (2). One that Photoshop drew from a vector mask (8) is in the layer's own alpha already; a painted mask beside it has channel -3.
                    if ((f & 2) == 0 && ((f & 8) == 0 || ch.Exists(c => c.Item1 == -3))) l.Mask = m;
                }
                p = after; int ranges = I32(); if (ranges >= 8 && (I32At(b, p) != 0xFFFF || I32At(b, p + 4) != 0xFFFF) && (I32At(b, p) | I32At(b, p + 4)) != 0) l.Lost.Add("blend-if range"); p += ranges;
                int nl = U8(); string name = Encoding.UTF8.GetString(b, p, nl); p += nl; p += (4 - (nl + 1) % 4) % 4;
                int group = 0; bool vector = false, shape = false; string effects = null;
                while (p + 12 <= end)
                {
                    Tag(4); string key = Tag(4); int len = I32(), next = p + len + (len & 1);
                    if (key == "luni") { int k = I32(); name = Encoding.BigEndianUnicode.GetString(b, p, 2 * k).TrimEnd('\0'); }
                    else if (key == "lsct") { group = I32(); }
                    else if (key == "iOpa" && len > 0) l.Own *= b[p] / 255f;
                    else if ((key == "vmsk" || key == "vsms") && len > 8) vector = (I32At(b, p + 4) & 4) == 0;
                    else if (key == "SoCo" || key == "GdFl" || key == "PtFl") shape = true;   // the pixels of a shape are cut by its outline already
                    else if (key == "lfx2" && len > 0 || key == "lrFX" && effects == null) effects = Effects(b, p, len, key == "lfx2");
                    else if (Array.Find(Adjust, a => a.StartsWith(key + " ", StringComparison.Ordinal)) is string adjust) l.Lost.Add("adjustment: " + adjust.Substring(5));
                    p = next;
                }
                p = end; l.Name = name; l.Folder = group == 1 || group == 2; if (l.Folder) folders?.Add(l); if (clipped) l.Clip = l;   // which layer it is comes below
                if (vector && !shape && !ch.Exists(c => c.Item1 == -2)) l.Lost.Add("vector mask"); if (!string.IsNullOrEmpty(effects)) l.Lost.Add("effects: " + effects);
                recs.Add((l, right - left, bottom - top, ch, group));
            }
            // A folder comes as its end (3), what is in it, and its head. A clipped layer is cut by the next one below it in the same folder that is not.
            var open = new Stack<PsdLayer>(); var below = new Stack<PsdLayer>(); PsdLayer last = null;
            for (int i = count - 1; i >= 0; i--) { var (l, _, _, _, group) = recs[i]; if (group == 3) { if (open.Count > 0) open.Pop(); continue; } l.Parent = open.Count > 0 ? open.Peek() : null; if (l.Folder) open.Push(l); }
            foreach (var (l, _, _, _, group) in recs)
            {
                if (group == 3) { below.Push(last); last = null; continue; }
                if (l.Folder) last = below.Count > 0 ? below.Pop() : null;
                if (l.Clip == null) { last = l; continue; }
                l.Clip = last; if (last == null) continue;
                if (l.Folder) { l.Clip = null; l.Lost.Add($"clipping to \"{last.Name}\""); } else if (last.Folder) { l.Clip = null; l.Lost.Add($"clipping to the folder \"{last.Name}\""); }
                l.Hidden |= last.Hidden;
            }
            foreach (var (l, w, h, ch, group) in recs)
            {
                bool use = (group != 1 && group != 2 && group != 3) && w > 0 && h > 0; var pic = use ? new Picture(w, h) : null; bool alpha = false;
                foreach (var (id, len) in ch)
                {
                    int end = p + len; if (len < 0 || end > b.Length) throw new InvalidDataException("the PSD file is cut short");
                    if (use && id >= -1 && id <= 2)
                    {
                        var plane = Plane(b, p, end, w, h); int o = id < 0 ? 3 : id; alpha |= id < 0;
                        for (int i = 0; i < plane.Length; i++) pic.Px[4 * i + o] = plane[i];
                    }
                    else if (id == -2 && l.Mask != null && l.Mask.W > 0 && l.Mask.H > 0 && len > 2) l.Mask.Px = Plane(b, p, end, l.Mask.W, l.Mask.H);
                    p = end;
                }
                if (use && !alpha) for (int i = 3; i < pic.Px.Length; i += 4) pic.Px[i] = 255;
                l.Image = pic; if (group != 1 && group != 2 && group != 3) result.Add(l);
            }
            // only now are the masks of the folders known, whose heads come after what is in them
            foreach (var l in result)
            {
                var masks = new List<PsdMask>(); for (var a = l; a != null; a = a.Parent) { l.Opacity *= a.Own; l.Hidden |= a.Hidden; if (a.Mask != null) masks.Add(a.Mask); }
                l.Masked = masks.Count > 0; if (l.Image == null || !l.Masked && l.Opacity == 1) continue;
                for (int y = 0; y < l.Image.H; y++) for (int x = 0; x < l.Image.W; x++)
                {
                    int i = 4 * (y * l.Image.W + x) + 3; if (l.Image.Px[i] == 0) continue;
                    float v = l.Image.Px[i] * l.Opacity; foreach (var m in masks) v *= m.At(l.X + x, l.Y + y); l.Image.Px[i] = (byte)(v + 0.5f);
                }
            }
            return result;
        }
        // The effects of a layer that are switched on. They are stored as a list of names and values, in which only the names are looked for.
        static string Effects(byte[] b, int p, int len, bool list)
        {
            if (!list) return "of an old Photoshop";              // lrFX without lfx2; newer ones write both
            string s = Encoding.Latin1.GetString(b, p, Math.Min(len, b.Length - p)); if (s.Contains("masterFXSwitchbool\0")) return "";
            var on = new List<string>();
            foreach (var e in new[] { "DrSh drop shadow", "IrSh inner shadow", "OrGl outer glow", "IrGl inner glow", "ebbl bevel", "SoFi color overlay", "GrFl gradient overlay", "patternFill pattern overlay", "FrFX stroke", "ChFX satin" })
            {
                int cut = e.IndexOf(' '), at = s.IndexOf(e.Substring(0, cut) + "Objc", StringComparison.Ordinal); if (at < 0) continue;
                int flag = s.IndexOf("enabbool", at, StringComparison.Ordinal); if (flag >= 0 && flag + 8 < s.Length && s[flag + 8] != 0) on.Add(e.Substring(cut + 1));
            }
            return string.Join(", ", on);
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
