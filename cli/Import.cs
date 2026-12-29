// A picture that changed after it was rigged: import writes its layers again, and the layers of the rig follow to where they now lie.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Woora.Cli
{
    static partial class Program
    {
        /// <summary>A layer of the picture as import wrote it. Cut: how much empty edge it took off at the left and the top of a picture of W x H. Old: the file that was there before, if it could be read.</summary>
        sealed class Taken { public string Name, Png; public int X, Y, CutX, CutY, W, H; public Picture Now, Old; }

        /// <summary>Writes the pictures, moves the layers of a rig that is there already as far as their pictures moved since the last import, and says what is only in one of the two.
        /// A layer that was moved in the rig by hand keeps its distance. Where it is not known how far a picture moved, the layer stays and is named.</summary>
        static void Refit(string rigPath, string text, List<Taken> all, int W, int H, bool psd, List<(string, object)> said)
        {
            bool crlf = text.Contains("\r\n"); string was = text; var s = new Source(text); var layers = s.Root["layers"];
            // The canvas of the picture then and now. The one of the rig may have been changed on purpose, so it counts only where the PNG does not say.
            int w = W, h = H; CanvasOf(s, ref w, ref h); if (psd) { var before = all.FirstOrDefault(t => t.Old?.Canvas != null)?.Old.Canvas; if (before != null) { w = before[0]; h = before[1]; } }
            bool other = psd && (w != W || h != H);
            foreach (var t in all)
            {
                var p = t.Now; if (other && t.Old != null) { p = p.Cut(0, 0, p.W, p.H); p.Origin = t.Old.Origin; p.Canvas = t.Old.Canvas; } // the rig stays, so the next import still has to count from the old place
                Png.Write(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(rigPath)), "layers", t.Png), p);
            }
            if (layers == null || layers.Kind != '[') return;
            if (!OwnLayers(s, Path.GetDirectoryName(Path.GetFullPath(rigPath)))) { said.Add(("note", "the pictures of this rig are in another folder than layers/, so the new ones are not used")); return; }
            var byFile = all.GroupBy(t => t.Png).ToDictionary(g => g.Key, g => g.Last()); var used = new HashSet<string>(); List<string> moved = new List<string>(), guessed = new List<string>(), unsure = new List<string>(), gone = new List<string>();
            for (int i = 0; i < layers.Kids.Count; i++)
            {
                var l = layers.Kids[i]; string name = l.Name; if (name == null) continue; string image = ImageOf(l);
                if (!byFile.TryGetValue(image, out var t)) { gone.Add(name); continue; } used.Add(image); if (other) continue;
                var at = l["at"]; if (at == null || at.Kids.Count != 2) { if (Changed(t)) unsure.Add($"{name}: its mesh says where it lies"); continue; }
                double x = Number(s, at.Kids[0]), y = Number(s, at.Kids[1]); double dx, dy; bool sure = t.Old?.Origin != null && t.Now.Origin != null;
                if (t.Now.Origin == null)
                {
                    if (t.Old == null || t.Old.W != t.W || t.Old.H != t.H) { if (Resized(t)) unsure.Add($"{name}: {image} has another size, and does not say where it lies on the canvas"); continue; }
                    sure = true; dx = t.CutX; dy = t.CutY; // the same frame as before, without its empty edges
                }
                else if (sure) { dx = t.X - t.Old.Origin[0]; dy = t.Y - t.Old.Origin[1]; }
                else
                {
                    dx = t.X - x; dy = t.Y - y; if (dx == 0 && dy == 0) continue;
                    if (!Resized(t) || t.Old == null || !Lies(t, x, y)) { unsure.Add($"{name}: at [{Text(x)}, {Text(y)}] in the rig, [{t.X}, {t.Y}] in the picture"); continue; }
                }
                if (dx == 0 && dy == 0 && !(Sheet(l) && Resized(t))) continue;
                if (Sheet(l)) { unsure.Add($"{name}: shows a part of {image}, whose size or place changed"); continue; }
                string to = $"[{Text(x + dx)}, {Text(y + dy)}]"; (sure ? moved : guessed).Add($"{name}: [{Text(x)}, {Text(y)}] -> {to}");
                text = s.Replace(at, to); s = new Source(text); layers = s.Root["layers"];
            }
            if (other) said.Add(("canvasDiffers", $"the picture is {W}x{H} and was {w}x{h}, so no layer was moved: bones and layers would no longer fit each other. Give the picture its old canvas and import again, or import it into a new folder"));
            if (text != was) { bool mark; using (var f = File.OpenRead(rigPath)) mark = f.ReadByte() == 0xEF; File.WriteAllText(rigPath, crlf ? text.Replace("\r\n", "\n").Replace("\n", "\r\n") : text, new UTF8Encoding(mark)); }
            if (moved.Count > 0) said.Add(("moved", moved));
            if (guessed.Count > 0) { said.Add(("movedByLikeness", guessed)); said.Add(("movedNote", "these were imported before woora wrote down where a picture lay. The old and the new picture fit there; look at them with view")); }
            if (unsure.Count > 0) { said.Add(("notMoved", unsure)); said.Add(("notMovedNote", "it is not known whether the picture or the rig moved these: look at them, and set \"at\" yourself if they are off")); }
            var fresh = all.Where(t => !used.Contains(t.Png)).Select(t => t.Name).ToList();
            if (fresh.Count > 0) { said.Add(("notInRig", fresh)); said.Add(("notInRigNote", "no layer of the rig shows these. To add one: woora set rig.json layers.NAME '{\"image\": \"NAME.png\", \"at\": [x, y], \"bind\": \"head\"}' --front \"the layer below it\". Their places are below")); }
            if (gone.Count > 0) { said.Add(("notInPicture", gone)); said.Add(("notInPictureNote", "the rig shows these, and the picture has no such layer now. Their old PNGs stay")); }
        }
        static void CanvasOf(Source s, ref int w, ref int h) { var c = s.Root["canvas"]; if (c != null && c.Kids.Count == 2) { w = (int)Number(s, c.Kids[0]); h = (int)Number(s, c.Kids[1]); } }
        static bool OwnLayers(Source s, string dir) { dir = Path.GetFullPath(dir); return Path.GetFullPath(Path.Combine(dir, s.Root["images"]?.Text ?? "")).TrimEnd('/', '\\') == Path.Combine(dir, "layers").TrimEnd('/', '\\'); }
        static string ImageOf(Span layer) => layer["image"]?.Text ?? layer.Name + ".png"; // without "image" the name of the layer is that of the file

        /// <summary>The file that import makes for a layer of this name.</summary>
        static string FileOf(string name) => string.Concat(name.Select(c => c < 32 || " <>:\"/\\|?*".IndexOf(c) >= 0 ? '_' : c)) + ".png";
        /// <summary>The files of a rig that import would name otherwise, such as "hair back.png" for hair_back.png: it writes to those, or the rig would go on showing the old picture.</summary>
        static Dictionary<string, string> Called(string text, string dir)
        {
            var all = new Dictionary<string, string>(); var s = new Source(text); var layers = s.Root["layers"]; if (layers == null || layers.Kind != '[' || !OwnLayers(s, dir)) return all;
            var images = layers.Kids.Where(l => l.Name != null).Select(ImageOf).Where(i => i.EndsWith(".png") && i.IndexOfAny(new[] { '/', '\\' }) < 0).ToHashSet();
            foreach (var i in images) { string f = FileOf(i.Substring(0, i.Length - 4)); if (f != i && !images.Contains(f) && File.Exists(Path.Combine(dir, "layers", i))) all[f] = i; }
            return all;
        }
        static bool Resized(Taken t) => t.Old == null || t.Old.W != t.Now.W || t.Old.H != t.Now.H;
        static bool Changed(Taken t) => Resized(t) || t.Old.Origin != null && t.Now.Origin != null && (t.Old.Origin[0] != t.X || t.Old.Origin[1] != t.Y);
        static bool Sheet(Span l) => l["grid"] != null || l["cell"] != null || l["mesh"]?["uv"] != null;
        static double Number(Source s, Span v) => double.TryParse(s.Text.Substring(v.Start, v.End - v.Start), NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? d : 0;
        static string Text(double v) => Math.Round(v, 3).ToString(CultureInfo.InvariantCulture);

        /// <summary>Whether the old picture at x, y has mostly the pixels of the new one at its place: then the layer had not been moved in the rig.</summary>
        static bool Lies(Taken t, double x, double y)
        {
            int dx = (int)Math.Round(x) - t.X, dy = (int)Math.Round(y) - t.Y; long seen = 0, alike = 0;
            for (int j = 0; j < t.Old.H; j++)
                for (int i = 0; i < t.Old.W; i++)
                {
                    int o = 4 * (j * t.Old.W + i); if (t.Old.Px[o + 3] < 128) continue; seen++; int u = i + dx, v = j + dy; if (u < 0 || v < 0 || u >= t.Now.W || v >= t.Now.H) continue;
                    int n = 4 * (v * t.Now.W + u); bool same = true; for (int c = 0; c < 4; c++) same &= Math.Abs(t.Old.Px[o + c] - t.Now.Px[n + c]) <= 2; if (same) alike++;
                }
            return seen > 0 && 2 * alike >= seen;
        }
    }
}
