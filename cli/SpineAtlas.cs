// Pictures of a Spine export: cut out of its atlas and turned upright, or loose files.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Woora.Cli
{
    static partial class Spine
    {
        /// <summary>One picture. W and H are what is stored of it, upright. The whole picture is FullW x FullH, and what is stored begins at Left, Top of it.</summary>
        internal sealed class Region { public string Name; public Page Page; public int X, Y, W, H, Turn, Left, Top, FullW, FullH; }
        internal sealed class Page { public string File; public bool Multiplied; public double Scale = 1; public Picture Picture; }

        internal sealed class Pack
        {
            public readonly Dictionary<string, Region> Regions = new Dictionary<string, Region>(); public string File; string loose;
            public bool Multiplied => Regions.Values.Any(r => r.Page.Multiplied);

            public static Pack Read(string text, string folder)
            {
                var all = new Pack(); Page page = null; Region r = null; bool begin = true; int bottom = 0; void Close() { if (r == null) return; if (r.FullW <= 0) { r.FullW = r.W; r.FullH = r.H; r.Left = bottom = 0; } r.Top = r.FullH - r.H - bottom; if (!all.Regions.ContainsKey(r.Name)) all.Regions[r.Name] = r; r = null; }
                foreach (var raw in text.Split('\n'))
                {
                    string line = raw.Trim('\r', ' ', '\t', '﻿'); if (line.Length == 0) { Close(); begin = true; continue; }
                    int colon = line.IndexOf(':'); if (begin) { if (Path.IsPathRooted(line) || line.Split('/', '\\').Contains("..")) throw new Fail($"the atlas names a picture outside of its folder: {line}"); page = new Page { File = Path.Combine(folder, line) }; begin = false; continue; }
                    if (colon < 0 || r == null && !PageKeys.Contains(line.Substring(0, colon).Trim()) ) { Close(); bottom = 0; r = new Region { Name = line, Page = page }; continue; }
                    string key = line.Substring(0, colon).Trim(), value = line.Substring(colon + 1).Trim(); int[] n = null; int[] Whole(int count) { var p = value.Split(','); var v = new int[count]; if (p.Length != count) throw Wrong(); for (int i = 0; i < count; i++) if (!int.TryParse(p[i].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out v[i]) || Math.Abs((long)v[i]) > 1 << 20) throw Wrong(); return v; } Exception Wrong() => new InvalidDataException($"the atlas is damaged: \"{line}\"");
                    if (r == null) { if (key == "pma") page.Multiplied = value == "true"; else if (key == "scale" && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double s) && s > 0) page.Scale = s; continue; }
                    switch (key)
                    {
                        case "bounds": n = Whole(4); r.X = n[0]; r.Y = n[1]; r.W = n[2]; r.H = n[3]; break;
                        case "offsets": n = Whole(4); r.Left = n[0]; bottom = n[1]; r.FullW = n[2]; r.FullH = n[3]; break;
                        case "xy": n = Whole(2); r.X = n[0]; r.Y = n[1]; break;
                        case "size": n = Whole(2); r.W = n[0]; r.H = n[1]; break;
                        case "orig": n = Whole(2); r.FullW = n[0]; r.FullH = n[1]; break;
                        case "offset": n = Whole(2); r.Left = n[0]; bottom = n[1]; break;
                        case "rotate": r.Turn = value == "true" ? 90 : value == "false" ? 0 : Whole(1)[0]; if (r.Turn % 90 != 0) throw Wrong(); r.Turn = (r.Turn % 360 + 360) % 360; break;
                    }
                }
                Close(); return all;
            }
            static readonly HashSet<string> PageKeys = new HashSet<string> { "size", "format", "filter", "repeat", "pma", "scale" };

            /// <summary>The atlas beside a skeleton that has the most of the pictures it needs. Among equals the one of the same name, and one whose colours are not multiplied by their alpha, which loses some of them.</summary>
            public static Pack Find(string skeleton, string images, List<string> needed)
            {
                string folder = Path.GetDirectoryName(Path.GetFullPath(skeleton)), name = Path.GetFileName(skeleton).ToLowerInvariant(); string Plain(string f) { f = Path.GetFileName(f).ToLowerInvariant(); foreach (var e in new[] { ".txt", ".atlas" }) if (f.EndsWith(e)) f = f.Substring(0, f.Length - e.Length); return f; }
                foreach (var e in new[] { ".bytes", ".json", ".skel", "-pro", "-ess" }) if (name.EndsWith(e)) name = name.Substring(0, name.Length - e.Length); Pack best = null; (int, int, int) most = default; string broken = null;
                foreach (var f in Directory.GetFiles(folder).Where(f => f.EndsWith(".atlas", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".atlas.txt", StringComparison.OrdinalIgnoreCase)).OrderBy(f => f, StringComparer.Ordinal))
                {
                    Pack p; try { p = Read(System.IO.File.ReadAllText(f), folder); } catch (InvalidDataException e) { broken = $"{Path.GetFileName(f)}: {e.Message}"; continue; }
                    p.File = f; string plain = Plain(f); if 
                        (plain.EndsWith("-pma")) foreach (var r in p.Regions.Values) r.Page.Multiplied = true; // before 4.0 only the name may say so 
                    var good = (needed.Count(p.Regions.ContainsKey), (plain.EndsWith("-pma") ? plain.Substring(0, plain.Length - 4) : plain) == name ? 1 : 0, p.Multiplied ? 0 : 1); if (best == null || good.CompareTo(most) > 0) { best = p; most = good; }
                }
                if (best != null && most.Item1 == 0 && needed.Count > 0) best = null; if (best == null && broken != null) throw new InvalidDataException(broken); best = best ?? new Pack();
                best.loose = new[] { images == null ? null : Path.Combine(folder, images), Path.Combine(folder, "images"), folder }.Where(d => d != null && Directory.Exists(d)).FirstOrDefault(d => needed.Any(n => Loose(d, n) != null)); return best;
            }
            /// <summary>The file of a picture, which must lie in the folder: a name may not lead out of it.</summary>
            static string Loose(string folder, string name)
            {
                if (name.IndexOfAny(Path.GetInvalidPathChars()) >= 0) return null; string f = Path.GetFullPath(Path.Combine(folder, name + ".png")); return f.StartsWith(Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar) && System.IO.File.Exists(f) ? f : null;
            }
            /// <summary>Null when there is no such picture.</summary>
            public Region Get(string name)
            {
                if (Regions.TryGetValue(name, out var r)) return r; string f = loose == null ? null : Loose(loose, name); if (f == null) return null;
                var p = Png.Read(f); return Regions[name] = new Region { Name = name, W = p.W, H = p.H, FullW = p.W, FullH = p.H, Page = new Page { File = f, Picture = p } };
            }
        }

        /// <summary>The picture upright, with straight alpha. Whole: with the empty margins that were cut off when it was packed.</summary>
        internal static Picture Cut(Region r, bool whole)
        {
            var p = r.Page; if (p.Picture == null) { if (!File.Exists(p.File)) throw new Fail($"the picture {Path.GetFileName(p.File)} of the atlas is missing"); p.Picture = Png.Read(p.File); }
            bool side = r.Turn % 180 != 0; int w = side ? r.H : r.W, h = side ? r.W : r.H; if (r.X < 0 || r.Y < 0 || r.W < 1 || r.H < 1 || r.X + w > p.Picture.W || r.Y + h > p.Picture.H) throw new InvalidDataException($"the atlas is damaged: {r.Name} lies outside of its page, which is {p.Picture.W} x {p.Picture.H}");
            whole &= r.Left >= 0 && r.Top >= 0 && r.Left + r.W <= r.FullW && r.Top + r.H <= r.FullH; int left = whole ? r.Left : 0, top = whole ? r.Top : 0; var o = whole ? new Picture(r.FullW, r.FullH) : new Picture(r.W, r.H);
            for (int j = 0; j < r.H; j++) for (int i = 0; i < r.W; i++)
            {
                int x = r.Turn == 0 ? i : r.Turn == 90 ? j : r.Turn == 180 ? r.W - 1 - i : r.H - 1 - j, y = r.Turn == 0 ? j : r.Turn == 90 ? r.W - 1 - i : r.Turn == 180 ? r.H - 1 - j : i;
                int from = 4 * ((r.Y + y) * p.Picture.W + r.X + x), to = 4 * ((top + j) * o.W + left + i), a = p.Picture.Px[from + 3]; o.Px[to + 3] = (byte)a;
                for (int c = 0; c < 3; c++) { int v = p.Picture.Px[from + c]; o.Px[to + c] = (byte)(p.Multiplied && a > 0 ? Math.Min(255, (v * 255 + a / 2) / a) : v); }
            }
            return o;
        }
    }
}
