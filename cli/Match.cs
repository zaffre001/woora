// woora match: the figure at rest beside the picture it was made from. Layers that a person or a model cut out of an illustration lose detail, change their colour or leave holes, and this says where.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Woora.Cli
{
    static partial class Program
    {
        /// <summary>A place where the figure is not like the original. Box: left, top, right, bottom in pixels. By is how far off it is, in the measure of its kind.</summary>
        internal sealed class Spot { public string Kind; public int[] Box; public int Tiles; public float By; public List<int> At = new List<int>(); }
        /// <summary>Ground: the colour of the background of an opaque original, when its edges are of one colour. Known: whether missing and extra could be measured. Why: what keeps the figure from being like the original; empty when it is.</summary>
        internal sealed class Likeness { public float Like, Missing, Extra; public bool CutOut; public byte[] Ground; public int Tile, Cols; public List<Spot> Spots = new List<Spot>(); public List<string> Why = new List<string>(); public bool Known => CutOut || Ground != null; public bool Ok => Why.Count == 0; }

        /// <summary>A colour counts as the same up to Alike steps of 255. A tile is off when its colour is Tone steps from the original on average or its pixels are Other steps from it, and blurred or busy when its detail is under Blur or over Busy times as strong.</summary>
        const int Alike = 12; const float Tone = 10, Other = 22, Blur = 0.6f, Busy = 1.7f, Detail = 4;
        /// <summary>An opaque original has a background of one colour when Edges of the pixels on its edges have the colour of a corner. Missing and extra from Few percent make it unlike.</summary>
        const float Edges = 0.75f, Few = 0.1f;

        internal static Likeness Match(Picture original, Picture figure)
        {
            int w = figure.W, h = figure.H, n = w * h; if (original.W != w || original.H != h) throw new ArgumentException("pictures of two sizes");
            var o = new Likeness { Tile = Math.Max(8, (int)MathF.Round(Math.Max(w, h) / 64f)) }; int size = o.Tile, cols = o.Cols = (w + size - 1) / size, rows = (h + size - 1) / size;
            for (int i = 0; i < n && !o.CutOut; i++) o.CutOut = original.Px[4 * i + 3] < 250;
            int Off(Picture p, int i, byte[] c) { int d = 0; for (int k = 0; k < 3; k++) d = Math.Max(d, Math.Abs(p.Px[4 * i + k] - c[k])); return d; }
            if (!o.CutOut) // an original with its background: if its edges are mostly of one colour, that colour is the background, and the pixels of another colour are the figure
            {
                var rim = Enumerable.Range(0, n).Where(i => i % w == 0 || i % w == w - 1 || i < w || i >= n - w).ToList();
                foreach (int corner in new[] { 0, w - 1, n - w, n - 1 })
                {
                    var c = new[] { original.Px[4 * corner], original.Px[4 * corner + 1], original.Px[4 * corner + 2] };
                    if (rim.Count(i => Off(original, i, c) <= Alike) >= Edges * rim.Count) { o.Ground = c; break; }
                }
            }
            var ground = o.Ground; bool Has(int i) => o.CutOut ? original.Px[4 * i + 3] >= 128 : ground == null || Off(original, i, ground) > Alike;

            // the rim of a figure is half see-through, and differs by what was behind it. So only what lies two pixels inside of it counts
            bool[] Inside(Func<int, bool> full)
            {
                var r = new bool[n];
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { int i = y * w + x; r[i] = full(i) && full(y * w + Math.Max(0, x - 2)) && full(y * w + Math.Min(w - 1, x + 2)) && full(Math.Max(0, y - 2) * w + x) && full(Math.Min(h - 1, y + 2) * w + x); }
                return r;
            }
            var both = Inside(i => figure.Px[4 * i + 3] >= 250 && original.Px[4 * i + 3] >= 250);
            // against a background, a part counts only where its colour is not that of the background: a white part on white is not seen to be missing, and not taken for extra
            var gone = o.Known ? Inside(i => Has(i) && figure.Px[4 * i + 3] < 64) : new bool[n];
            var made = o.CutOut ? Inside(i => original.Px[4 * i + 3] < 64 && figure.Px[4 * i + 3] >= 128) : o.Known ? Inside(i => !Has(i) && figure.Px[4 * i + 3] >= 128 && Off(figure, i, ground) > Alike) : new bool[n];
            float Grey(Picture p, int i) => 0.3f * p.Px[4 * i] + 0.59f * p.Px[4 * i + 1] + 0.11f * p.Px[4 * i + 2];
            float Edge(Picture p, int i) => Grey(p, i) - (Grey(p, i - 1) + Grey(p, i + 1) + Grey(p, i - w) + Grey(p, i + w)) / 4;

            var kind = new string[cols * rows]; var by = new float[cols * rows]; long seen = 0, like = 0, lost = 0, added = 0, whole = 0;
            for (int r = 0; r < rows; r++) for (int c = 0; c < cols; c++)
                {
                    int count = 0, miss = 0, more = 0, all = 0, fine = 0; float far = 0, ea = 0, eb = 0; var sum = new float[3];
                    for (int y = r * size; y < Math.Min(h, (r + 1) * size); y++) for (int x = c * size; x < Math.Min(w, (c + 1) * size); x++)
                        {
                            int i = y * w + x; all++; if (Has(i)) whole++; if (gone[i]) miss++; if (made[i]) more++; if (!both[i]) continue;
                            count++; int d = 0; for (int k = 0; k < 3; k++) { int e = figure.Px[4 * i + k] - original.Px[4 * i + k]; sum[k] += e; d = Math.Max(d, Math.Abs(e)); } far += d; if (d <= Alike) like++;
                            if (x == 0 || y == 0 || x == w - 1 || y == h - 1) continue; fine++; float a = Edge(original, i), b = Edge(figure, i); ea += a * a; eb += b * b;
                        }
                    seen += count; lost += miss; added += more; int t = r * cols + c; if (miss > all / 4) { kind[t] = "missing"; by[t] = 100f * miss / all; continue; }
                    if (more > all / 4) { kind[t] = "extra"; by[t] = 100f * more / all; continue; }
                    if (count < all / 4 || fine == 0) continue; far /= count; float tone = sum.Max(v => Math.Abs(v)) / count, light = (0.3f * sum[0] + 0.59f * sum[1] + 0.11f * sum[2]) / count;
                    ea = MathF.Sqrt(ea / fine); eb = MathF.Sqrt(eb / fine); float ratio = eb / Math.Max(ea, 0.01f);
                    if (tone > Tone) { kind[t] = light < -Tone / 2 ? "darker" : light > Tone / 2 ? "lighter" : "other colour"; by[t] = tone; }
                    else if (ea >= Detail && ratio < Blur) { kind[t] = "blurred"; by[t] = ratio; }
                    else if (eb >= 2 * Detail && ratio > Busy) { kind[t] = "busy"; by[t] = ratio; }
                    else if (far > Other) { kind[t] = "different"; by[t] = far; }
                }

            // neighbours of one kind are one place
            var taken = new bool[kind.Length];
            for (int t = 0; t < kind.Length; t++)
            {
                if (kind[t] == null || taken[t]) continue; var s = new Spot { Kind = kind[t], Box = new[] { w, h, 0, 0 } }; var next = new Stack<int>(); next.Push(t); taken[t] = true;
                while (next.Count > 0)
                {
                    int q = next.Pop(), c = q % cols, r = q / cols; s.At.Add(q); s.By += by[q];
                    s.Box[0] = Math.Min(s.Box[0], c * size); s.Box[1] = Math.Min(s.Box[1], r * size); s.Box[2] = Math.Max(s.Box[2], Math.Min(w, (c + 1) * size)); s.Box[3] = Math.Max(s.Box[3], Math.Min(h, (r + 1) * size));
                    for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) { int x = c + dx, y = r + dy, k = y * cols + x; if (x >= 0 && y >= 0 && x < cols && y < rows && !taken[k] && kind[k] == s.Kind) { taken[k] = true; next.Push(k); } }
                }
                s.Tiles = s.At.Count; s.By /= s.Tiles; o.Spots.Add(s);
            }
            o.Spots = o.Spots.OrderByDescending(s => s.Tiles).ToList(); o.Like = seen == 0 ? 0 : 100f * like / seen; o.Missing = whole == 0 ? 0 : 100f * lost / whole; o.Extra = whole == 0 ? 0 : 100f * added / whole;

            // like counts only where both are drawn, so a part that is not there at all leaves it at 100: the verdict looks at missing and extra too
            if (!o.Known) o.Why.Add("missing and extra unknown: the original has no transparent pixels and its edges are not of one colour, so a part that the figure lacks does not show. Give the original with a transparent background");
            if (o.Spots.Count > 0) o.Why.Add($"{o.Spots.Count} place{(o.Spots.Count == 1 ? "" : "s")} differ{(o.Spots.Count == 1 ? "s" : "")}, see places");
            if (o.Known && MathF.Round(o.Missing, 2) >= Few) o.Why.Add($"missing: {o.Missing.ToString("0.##", CultureInfo.InvariantCulture)}% of the original is not in the figure");
            if (o.Known && MathF.Round(o.Extra, 2) >= Few) o.Why.Add($"extra: the figure has {o.Extra.ToString("0.##", CultureInfo.InvariantCulture)}% beyond the original");
            return o;
        }

        /// <summary>A picture in another size: each new pixel is the average of what it covers, or lies between its neighbours when it grows.</summary>
        internal static Picture Resized(Picture p, int w, int h)
        {
            if (p.W == w && p.H == h) return p; var o = new Picture(w, h); float sx = (float)p.W / w, sy = (float)p.H / h;
            (int at, float share)[][] Parts(int to, int from, float s) => Enumerable.Range(0, to).Select(i =>
            {
                float c = (i + 0.5f) * s - 0.5f, reach = Math.Max(1, s); int a = Math.Max(0, (int)MathF.Ceiling(c - reach)), b = Math.Min(from - 1, (int)MathF.Floor(c + reach));
                var l = Enumerable.Range(a, b - a + 1).Select(k => (k, 1 - Math.Abs(k - c) / reach)).Where(q => q.Item2 > 0).ToArray(); if (l.Length == 0) l = new[] { (Math.Clamp((int)MathF.Round(c), 0, from - 1), 1f) }; float all = l.Sum(q => q.Item2); return l.Select(q => (q.Item1, q.Item2 / all)).ToArray();
            }).ToArray();
            var X = Parts(w, p.W, sx); var Y = Parts(h, p.H, sy);
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
                {
                    float r = 0, g = 0, b = 0, a = 0; foreach (var (j, v) in Y[y]) foreach (var (i, u) in X[x]) { int k = 4 * (j * p.W + i); float m = u * v * p.Px[k + 3]; r += m * p.Px[k]; g += m * p.Px[k + 1]; b += m * p.Px[k + 2]; a += m; }
                    int d = 4 * (y * w + x); if (a > 0) { o.Px[d] = (byte)(r / a + 0.5f); o.Px[d + 1] = (byte)(g / a + 0.5f); o.Px[d + 2] = (byte)(b / a + 0.5f); } o.Px[d + 3] = (byte)(a + 0.5f);
                }
            return o;
        }

        static readonly Dictionary<string, uint> Inks = new Dictionary<string, uint> { { "missing", 0xE00000 }, { "extra", 0xE07000 }, { "darker", 0x5030C0 }, { "lighter", 0xD0A000 }, { "other colour", 0xC000A0 }, { "blurred", 0x0070E0 }, { "busy", 0x00A060 }, { "different", 0x606060 } };

        static int MatchCmd(string path, string from)
        {
            Load(path); var v = new View { W = rig.Width, H = rig.Height, Scale = 1 }; var original = Png.Read(from); string fitted = null;
            if (Math.Abs((float)original.W / original.H * v.H / v.W - 1) > 0.01f) throw new Fail($"{from} is {original.W}x{original.H} and the canvas {v.W}x{v.H}: they must show the same part, so that places can be compared. Crop or pad the picture first");
            if (original.W != rig.Width || original.H != rig.Height) { fitted = $"{original.W}x{original.H} to {rig.Width}x{rig.Height}"; original = Resized(original, rig.Width, rig.Height); }
            var s = Posed(false); s.Settle(); var figure = raster.Draw(s, v, null); var m = Match(original, figure); var worst = m.Spots.Take(12).ToList();

            // whose picture it is: the front layer at most of the place
            var owner = new string[figure.W * figure.H]; var only = raster.Only;
            foreach (int i in s.DrawOrder.Reverse())
            {
                var l = rig.Layers[i]; if (s.Alpha(l) <= 0 || only != null && !only.Contains(l.Name)) continue; raster.Only = new HashSet<string> { l.Name }; var p = raster.Draw(s, v, null);
                for (int k = 0; k < owner.Length; k++) if (owner[k] == null && p.Px[4 * k + 3] >= 128) owner[k] = l.Name;
            }
            raster.Only = only; IEnumerable<int> Pixels(Spot q) => q.At.SelectMany(t => Enumerable.Range(t / m.Cols * m.Tile, m.Tile).Where(y => y < figure.H).SelectMany(y => Enumerable.Range(t % m.Cols * m.Tile, m.Tile).Where(x => x < figure.W).Select(x => y * figure.W + x)));
            string[] Layers(Spot q) => Pixels(q).Where(k => owner[k] != null).GroupBy(k => owner[k]).OrderByDescending(g => g.Count()).Take(3).Select(g => g.Key).ToArray();

            Picture Over(Picture p) { var bg = Bg() ?? new[] { 1f, 1f, 1f }; var r = new Picture(p.W, p.H); for (int i = 0; i < p.Px.Length; i += 4) { int a = p.Px[i + 3]; for (int c = 0; c < 3; c++) r.Px[i + c] = (byte)((p.Px[i + c] * a + 255 * bg[c] * (255 - a)) / 255 + 0.5f); r.Px[i + 3] = 255; } return r; }
            var left = Over(original); var right = Over(figure); var marks = new Picture(right.W, right.H);
            for (int i = 0; i < marks.Px.Length; i += 4) { int g = 255 - (255 - (right.Px[i] * 3 + right.Px[i + 1] * 6 + right.Px[i + 2]) / 10) / 3; marks.Px[i] = marks.Px[i + 1] = marks.Px[i + 2] = (byte)g; marks.Px[i + 3] = 255; }
            foreach (var q in m.Spots) { uint ink = Inks[q.Kind]; foreach (int k in Pixels(q)) for (int c = 0; c < 3; c++) marks.Px[4 * k + c] = (byte)((marks.Px[4 * k + c] + (ink >> 16 - 8 * c & 255)) / 2); }

            int width = (int)Num("size", 420, 8, 8192), height = Math.Max(1, (int)MathF.Round((float)width * rig.Height / rig.Width)); var rows = new List<List<(string, Picture)>> { new List<(string, Picture)> { ("original", Resized(left, width, height)), ("figure", Resized(right, width, height)), ("where they differ", Resized(marks, width, height)) } };
            foreach (var (q, i) in worst.Take(4).Select((q, i) => (q, i)))
            {
                float far = Math.Min(1, Math.Max(0.12f, Math.Max((q.Box[2] - q.Box[0]) * 1.3f / rig.Width, (q.Box[3] - q.Box[1]) * 1.3f / rig.Height))); int cw = (int)(rig.Width * far), ch = (int)(rig.Height * far);
                int x = Math.Clamp((q.Box[0] + q.Box[2] - cw) / 2, 0, rig.Width - cw), y = Math.Clamp((q.Box[1] + q.Box[3] - ch) / 2, 0, rig.Height - ch); Picture Zoom(Picture p) => Resized(p.Cut(x, y, cw, ch), width, height);
                rows.Add(new List<(string, Picture)> { ($"{i + 1} {q.Kind}", Zoom(left)), ("figure", Zoom(right)), (string.Join(", ", Layers(q)), Zoom(marks)) });
            }
            var sheet = Contact(rows, width, height);
            Out(new
            {
                image = Save(sheet, "match.png"), size = new[] { sheet.W, sheet.H }, ok = m.Ok, why = m.Why, like = R(m.Like), missing = m.Known ? (float?)R(m.Missing) : null, extra = m.Known ? (float?)R(m.Extra) : null,
                background = m.CutOut ? "transparent" : m.Ground != null ? $"{m.Ground[0]:x2}{m.Ground[1]:x2}{m.Ground[2]:x2}" : "unknown", fitted,
                note = "ok: no place differs, and missing and extra were measured and are under 0.1 percent. like: percent of the pixels drawn in both whose colour is that of the original, so a part that is not there at all does not lower it. missing, extra: percent of the original's pixels that the figure lacks or has beyond it; null when they cannot be measured. background: transparent, the colour taken from the edges of an opaque original, or unknown. places: largest first. by: steps of 255 for colours, times as much detail for blurred and busy, percent for missing and extra",
                places = worst.Select(q => new { kind = q.Kind, box = q.Box, by = R(q.By), share = R(100f * q.Tiles * m.Tile * m.Tile / (rig.Width * rig.Height)), layers = Layers(q) }), more = m.Spots.Count - worst.Count
            });
            return 0;
        }
    }
}
