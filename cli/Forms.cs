// Command line side of forms.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Woora.Cli
{
    static partial class Program
    {
        /// <summary>The values that show one look of a form.</summary>
        static (string name, float v)[] At(Form f, int node) => f.By.Select((n, i) => (n, f.Stops[i][i == 0 ? node % f.Stops[0].Length : node / f.Stops[0].Length])).ToArray();
        static string Label(IEnumerable<(string name, float v)> at) => string.Join(", ", at.Select(p => $"{p.name} {p.v:0.##}"));
        static void SetAll(Skel s, IEnumerable<(string name, float v)> at) { foreach (var (n, v) in at) s.Set(n, v); }

        /// <summary>The outermost looks where both controls of a form are away from 0, which no single control shows.</summary>
        internal static IEnumerable<(string name, float v)[]> Corners(Rig r)
        {
            var seen = new HashSet<string>();
            foreach (var f in r.Forms.Where(f => f.By.Length == 2))
                foreach (float b in new[] { f.Stops[1][0], f.Stops[1].Last() }) foreach (float a in new[] { f.Stops[0][0], f.Stops[0].Last() })
                    if (a != 0 && b != 0) { var at = new[] { (f.By[0], a), (f.By[1], b) }; if (seen.Add(Label(at))) yield return at; }
        }

        static IEnumerable<object> InfoForms() => rig.Forms.Select(f => new
        {
            name = f.Name, by = f.By, at = f.Stops.Take(f.By.Length), layers = rig.Layers.Where(l => l.Forms.Any(u => u.Form == f)).Select(l => l.Name), bones = f.Bones.Select(b => rig.Bones[b].Chain?.Name ?? rig.Bones[b].Name), points = f.PointNames
        });

        /// <summary>add(path, message, hint)</summary>
        static void CheckForms(Action<string, string, string> add)
        {
            var ends = new HashSet<(string, float)>(Ends(rig));
            foreach (var f in rig.Forms) for (int n = 0; n < f.Nodes.Length; n++)
                {
                    if (f.Nodes[n] == FormNode.Rest) continue; var at = At(f, n); var away = at.Where(p => p.v != 0).ToList(); if (away.Count == 1 && ends.Contains(away[0])) continue; // the ends of a control are looked at anyway
                    var s = new Skel(rig); SetAll(s, at); s.Settle();
                    foreach (var (l, bad, x, y) in Folded(s)) if (l.Forms.Any(u => u.Form == f))
                        add("forms." + f.Name, $"layer \"{l.Name}\" folds or tears at {Label(at)}: {bad} triangles, near ({x:0}, {y:0})", f.Nodes[n] == FormNode.Sum ? "this look is the sum of its row and its column; write a key for it" : "move less, or use a larger radius");
                }
        }

        /// <summary>woora forms: every look of each form, laid out as on its grid.</summary>
        static int FormsCmd(string path)
        {
            Load(path); if (rig.Forms.Count == 0) throw new Fail("the rig has no forms"); var only = List("only"); foreach (var n in only ?? new string[0]) if (!rig.Forms.Any(f => f.Name == n)) throw new Fail($"no form named \"{n}\". {Names.Hint(n, rig.Forms.Select(f => f.Name)) ?? "forms: " + string.Join(", ", rig.Forms.Select(f => f.Name))}");
            var forms = rig.Forms.Where(f => only == null || only.Contains(f.Name)).ToList(); var v = Frame(300); var bg = Bg(); var show = List("show");
            if (Opt("crop") == null) // where something changes, with some room
            {
                float x0 = 1e9f, y0 = 1e9f, x1 = -1e9f, y1 = -1e9f; foreach (var l in rig.Layers) foreach (var u in l.Forms) if (forms.Contains(u.Form)) foreach (int i in u.At) { x0 = Math.Min(x0, l.Rest[2 * i]); y0 = Math.Min(y0, l.Rest[2 * i + 1]); x1 = Math.Max(x1, l.Rest[2 * i]); y1 = Math.Max(y1, l.Rest[2 * i + 1]); }
                if (x1 > x0 && y1 > y0) { float m = 0.2f * Math.Max(x1 - x0, y1 - y0); v.X = Math.Max(0, x0 - m); v.Y = Math.Max(0, y0 - m); v.W = Math.Min(rig.Width, x1 + m) - v.X; v.H = Math.Min(rig.Height, y1 + m) - v.Y; v.Scale = Num("size", 300, 8, 8192) / v.W; }
            }
            var cells = Together(forms.SelectMany(f => Enumerable.Range(0, f.Nodes.Length).Select(n => (f, n))), q =>
            {
                var s = Posed(false); SetAll(s, At(q.f, q.n)); s.Settle(); var p = raster.Draw(s, v, bg); if (show != null) Overlay(p, s, v, show); string kind = q.f.Nodes[q.n] == FormNode.Sum ? " (sum)" : q.f.Nodes[q.n] == FormNode.Mirrored ? " (mirrored)" : "";
                return (q.f, q.n, cell: (Label(At(q.f, q.n)) + kind, p));
            });
            var sheet = Contact(cells.GroupBy(c => (c.f, c.n / c.f.Stops[0].Length)).Select(g => g.Select(c => c.cell).ToList()).ToList(), v.PxW, v.PxH);
            Out(new
            {
                image = Save(sheet, "forms.png"), size = new[] { sheet.W, sheet.H }, note = "columns: the first control of a form, rows: the second. mirrored and sum are looks that the rig does not write itself",
                forms = forms.Select(f => new { name = f.Name, by = f.By, at = f.Stops.Take(f.By.Length), written = f.Nodes.Count(n => n == FormNode.Written), mirrored = f.Nodes.Count(n => n == FormNode.Mirrored), sum = f.Nodes.Count(n => n == FormNode.Sum) })
            });
            return 0;
        }

        /// <summary>The points of every form where they are now, with an arrow from where this form alone takes them.</summary>
        static void OverlayForms(Pen pen, Skel s, Func<float, float> X, Func<float, float> Y)
        {
            int hue = 0;
            foreach (var f in rig.Forms)
            {
                uint c = Hue[hue++ % Hue.Length]; var on = rig.Layers.Where(l => s.Alpha(l) > 0 && l.Forms.Any(u => u.Form == f)).ToList();
                for (int i = 0; i < f.Points.Length; i++)
                {
                    float x = f.Points[i][0], y = f.Points[i][1]; s.FormPoint(f, i, out float dx, out float dy); float ox = x + dx, oy = y + dy; foreach (var l in on) if (Carried(l, s.Vertices(l), x, y, ref ox, ref oy)) break;
                    if (dx * dx + dy * dy > 0.25f) pen.Line(X(ox - dx), Y(oy - dy), X(ox), Y(oy), c, 1.5f); pen.Circle(X(ox), Y(oy), 4, 0xFFFFFF); pen.Circle(X(ox), Y(oy), 2.8f, c); pen.Text(X(ox) + 6, Y(oy) - 3, f.PointNames[i], c, 1, 0xFFFFFF);
                }
            }
        }
        /// <summary>Where the mesh of a layer carries a place of the picture. False when the layer is not there.</summary>
        static bool Carried(Layer l, float[] v, float x, float y, ref float ox, ref float oy)
        {
            for (int t = 0; t < l.Tris.Length; t += 3)
            {
                int a = l.Tris[t], b = l.Tris[t + 1], c = l.Tris[t + 2]; var r = l.Rest; float ux = r[2 * b] - r[2 * a], uy = r[2 * b + 1] - r[2 * a + 1], wx = r[2 * c] - r[2 * a], wy = r[2 * c + 1] - r[2 * a + 1], px = x - r[2 * a], py = y - r[2 * a + 1];
                float area = ux * wy - uy * wx, p = (px * wy - py * wx) / area, q = (ux * py - uy * px) / area; if (p < -1e-4f || q < -1e-4f || p + q > 1.0001f) continue;
                ox = v[2 * a] + p * (v[2 * b] - v[2 * a]) + q * (v[2 * c] - v[2 * a]); oy = v[2 * a + 1] + p * (v[2 * b + 1] - v[2 * a + 1]) + q * (v[2 * c + 1] - v[2 * a + 1]); return true;
            }
            return false;
        }
    }
}
