// Command line side of forms.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Woora.Cli
{
    static partial class Program
    {
        /// <summary>The values that show one look of a form.</summary>
        /// <summary>The values that have a look in the rig, without those that an opening puts in between.</summary>
        static float[] Written(Form f, int axis) => f.Stops[axis].Where(v => Enumerable.Range(0, f.Nodes.Length).Any(n => f.At(n, axis) == v && f.Nodes[n] != FormNode.Between)).ToArray();
        static string Kind(Form f) => f.Opening ? "openings" : f.Lattice != null ? "lattices" : "forms";
        /// <summary>Whether a form changes a layer, also through lattices around the one it is in.</summary>
        static bool Bends(Form f, Layer l) { if (f.Lattice == null) return l.Forms.Any(u => u.Form == f); for (var g = l.Lattice; g != null; g = g.In) if (g == f.Lattice) return true; return false; }
        static (string name, float v)[] At(Form f, int node) => f.By.Select((n, i) => (n, f.At(node, i))).ToArray();
        static string Label(IEnumerable<(string name, float v)> at) => string.Join(", ", at.Select(p => $"{p.name} {p.v:0.##}"));
        static void SetAll(Skel s, IEnumerable<(string name, float v)> at)
        {
            foreach (var (n, v) in at) if (SwingOf(s.Rig, n) is Chain c) { s.HoldSwing(c, v); s.Set(c.Name + ".rot", v * 2 * c.Count / (c.Count + 1)); } else s.Set(n, v); // bent so that its links turn this far on average
        }
        /// <summary>The chain whose swing a form calls by this name, or null.</summary>
        static Chain SwingOf(Rig r, string name) => r.Targets.ContainsKey(name) ? null : r.Forms.SelectMany(f => f.By.Zip(f.Swings, (n, c) => (n, c))).FirstOrDefault(p => p.n == name).c;
        static bool Knows(Rig r, string name) => r.Targets.ContainsKey(name) || SwingOf(r, name) != null;

        /// <summary>The outermost looks that no single control shows: where both controls of a form are away from 0, and those of a swing.</summary>
        internal static IEnumerable<(string name, float v)[]> Corners(Rig r)
        {
            var seen = new HashSet<string>();
            foreach (var f in r.Forms) for (int i = 0; i < f.By.Length; i++) if (f.Swings[i] != null)
                foreach (float v in new[] { f.Stops[i][0], f.Stops[i].Last() }) if (v != 0) { var at = new[] { (f.By[i], v) }; if (seen.Add(Label(at))) yield return at; }
            foreach (var f in r.Forms) for (int a = 0; a < f.By.Length; a++) for (int b = a + 1; b < f.By.Length; b++) foreach (float y in Ends(f, b)) foreach (float x in Ends(f, a))
                        { var at = new[] { (f.By[a], x), (f.By[b], y) }; if (seen.Add(Label(at))) yield return at; }
            foreach (var f in r.Forms.Where(f => f.By.Length == 3)) foreach (float z in Ends(f, 2)) foreach (float y in Ends(f, 1)) foreach (float x in Ends(f, 0)) { var at = new[] { (f.By[0], x), (f.By[1], y), (f.By[2], z) }; if (seen.Add(Label(at))) yield return at; }
            static IEnumerable<float> Ends(Form f, int axis) => new[] { f.Stops[axis][0], f.Stops[axis].Last() }.Where(v => v != 0);
        }

        static IEnumerable<object> InfoForms() => rig.Forms.Select(f => new
        {
            name = f.Name, by = f.By, at = f.By.Select((_, i) => Written(f, i)), spring = f.Spring == null ? null : new { freq = f.Spring.Freq, damping = f.Spring.Damping }, layers = rig.Layers.Where(l => Bends(f, l)).Select(l => l.Name), bones = f.Lattice != null ? rig.Bones.Where(b => b.Lattice == f.Lattice).Select(b => b.Chain?.Name ?? b.Name) : f.Bones.Select(b => rig.Bones[b].Chain?.Name ?? rig.Bones[b].Name),
            points = f.Lattice != null ? null : f.PointNames, lattice = f.Lattice == null ? null : new { box = new[] { f.Lattice.X, f.Lattice.Y, f.Lattice.W, f.Lattice.H }, size = new[] { f.Lattice.Cols, f.Lattice.Rows }, inside = f.Lattice.In?.Name }
        });

        static List<Chain> Read(Rig r) => r.Forms.SelectMany(f => f.Swings).Where(c => c != null).Distinct().ToList();
        /// <summary>How far each chain that a form reads swings to either side, in any clip and in the shakes of a figure at rest, in all clothes worth trying.</summary>
        static Dictionary<Chain, (float lo, float hi)> Reach()
        {
            var chains = Read(rig); var o = chains.ToDictionary(c => c, c => (lo: 0f, hi: 0f)); if (chains.Count == 0) return o;
            var found = Together(Fittings().SelectMany(fit => rig.Clips.Values.Select(c => (fit, c, p: (Impulse)null)).Concat(Impulses.Select(p => (fit, c: (Clip)null, p)))), q =>
            {
                var s = Dressed(q.fit); if (q.c != null) s.Play(q.c.Name); s.Settle(); var far = new (float lo, float hi)[chains.Count];
                for (int n = 1, all = (int)((q.c != null ? q.c.Length : q.p.Seconds + 2) / Skel.Step); n <= all; n++)
                {
                    if (q.c != null) s.Update(Skel.Step); else Push(s, q.p, n);
                    for (int i = 0; i < far.Length; i++) { float v = s.SwingOf(chains[i]); far[i] = (Math.Min(far[i].lo, v), Math.Max(far[i].hi, v)); }
                }
                return far;
            });
            for (int i = 0; i < chains.Count; i++) o[chains[i]] = (found.Min(f => f[i].lo), found.Max(f => f[i].hi)); return o;
        }
        /// <summary>The points of forms that a spring or a swing moves, which have to close a loop too.</summary>
        static float[][] Springy(Skel s) => rig.Forms.Where(f => f.Spring != null || f.Late).SelectMany(f => Enumerable.Range(0, f.Points.Length).Select(i => { s.FormPoint(f, i, out var x, out var y); return new[] { x, y }; })).ToArray();

        /// <summary>add(path, message, hint)</summary>
        static void CheckForms(Action<string, string, string> add)
        {
            var ends = new HashSet<(string, float)>(Ends(rig));
            foreach (var f in rig.Forms) for (int n = 0; n < f.Nodes.Length; n++)
                {
                    if (f.Nodes[n] == FormNode.Rest) continue; var at = At(f, n); var away = at.Where(p => p.v != 0).ToList(); if (away.Count == 1 && ends.Contains(away[0])) continue; // the ends of a control are looked at anyway
                    var s = new Skel(rig); SetAll(s, at); s.Settle();
                    foreach (var (l, bad, x, y) in Folded(s)) if (Bends(f, l))
                        add(Kind(f) + "." + f.Name, $"layer \"{l.Name}\" folds or tears at {Label(at)}: {bad} triangles, near ({x:0}, {y:0})", f.Nodes[n] == FormNode.Sum ? "this look is put together from others; write a key for it" : f.Opening ? "move the lines less, or write a key in between" : f.Lattice != null ? "move neighbouring handles less differently" : "move less, or use a larger radius");
                }
            var reach = Reach();
            foreach (var f in rig.Forms) for (int i = 0; i < f.By.Length; i++) if (f.Swings[i] != null) foreach (int side in new[] { -1, 1 })
                {
                    float far = side < 0 ? reach[f.Swings[i]].lo : reach[f.Swings[i]].hi; var never = Written(f, i).Where(v => v * side > 0 && far / v < 0.5f).Select(v => $"{v:0.##}").ToList();
                    if (never.Count > 0) add($"{Kind(f)}.{f.Name}.keys", $"the chain \"{f.Swings[i].Name}\" never swings half way to {string.Join(", ", never)}: it gets to {far:0.#} degrees in the clips and shakes", "write keys for smaller angles, or let the chain swing more");
                }
        }

        /// <summary>woora forms: every look of each form, laid out as on its grid.</summary>
        static int FormsCmd(string path)
        {
            Load(path); if (rig.Forms.Count == 0) throw new Fail("the rig has no forms"); var only = List("only"); foreach (var n in only ?? new string[0]) if (!rig.Forms.Any(f => f.Name == n)) throw new Fail($"no form named \"{n}\". {Names.Hint(n, rig.Forms.Select(f => f.Name)) ?? "forms: " + string.Join(", ", rig.Forms.Select(f => f.Name))}");
            var forms = rig.Forms.Where(f => only == null || only.Contains(f.Name)).ToList(); var v = Frame(300); var bg = Bg(); var show = List("show");
            if (Opt("crop") == null) // where something changes, with some room
            {
                float x0 = 1e9f, y0 = 1e9f, x1 = -1e9f, y1 = -1e9f; foreach (var g in forms.Where(f => f.Lattice != null).Select(f => f.Lattice)) { x0 = Math.Min(x0, g.X); y0 = Math.Min(y0, g.Y); x1 = Math.Max(x1, g.X + g.W); y1 = Math.Max(y1, g.Y + g.H); } foreach (var l in rig.Layers) foreach (var u in l.Forms) if (forms.Contains(u.Form)) foreach (int i in u.At) { x0 = Math.Min(x0, l.Rest[2 * i]); y0 = Math.Min(y0, l.Rest[2 * i + 1]); x1 = Math.Max(x1, l.Rest[2 * i]); y1 = Math.Max(y1, l.Rest[2 * i + 1]); }
                if (x1 > x0 && y1 > y0) { float m = 0.2f * Math.Max(x1 - x0, y1 - y0); v.X = Math.Max(0, x0 - m); v.Y = Math.Max(0, y0 - m); v.W = Math.Min(rig.Width, x1 + m) - v.X; v.H = Math.Min(rig.Height, y1 + m) - v.Y; v.Scale = Num("size", 300, 8, 8192) / v.W; }
            }
            var cells = Together(forms.SelectMany(f => Enumerable.Range(0, f.Nodes.Length).Where(n => f.Nodes[n] != FormNode.Between).Select(n => (f, n))), q =>
            {
                var s = Posed(false); SetAll(s, At(q.f, q.n)); s.Settle(); var p = raster.Draw(s, v, bg); if (show != null) Overlay(p, s, v, show); string kind = q.f.Nodes[q.n] == FormNode.Sum ? " (sum)" : q.f.Nodes[q.n] == FormNode.Mirrored ? " (mirrored)" : "";
                return (q.f, q.n, cell: (Label(At(q.f, q.n)) + kind, p));
            });
            var reach = Reach();
            var sheet = Contact(cells.GroupBy(c => (c.f, c.n / c.f.Stops[0].Length)).Select(g => g.Select(c => c.cell).ToList()).ToList(), v.PxW, v.PxH);
            Out(new
            {
                image = Save(sheet, "forms.png"), size = new[] { sheet.W, sheet.H }, note = "columns: the first control of a form, rows: the second, and all of these again for each value of a third. mirrored and sum are looks that the rig does not write itself. swings: how far, in degrees, the clips and shakes make each chain swing that a form reads",
                forms = forms.Select(f => new { name = f.Name, by = f.By, at = f.By.Select((_, i) => Written(f, i)), written = f.Nodes.Count(n => n == FormNode.Written), mirrored = f.Nodes.Count(n => n == FormNode.Mirrored), sum = f.Nodes.Count(n => n == FormNode.Sum) }),
                swings = reach.Select(p => new { name = p.Key.Name, from = R(p.Value.lo), to = R(p.Value.hi) })
            });
            return 0;
        }

        /// <summary>The points of every form where they are now, with an arrow from where this form alone takes them.</summary>
        static void OverlayForms(Pen pen, Skel s, Func<float, float> X, Func<float, float> Y)
        {
            int hue = 0;
            foreach (var f in rig.Forms)
            {
                uint c = Hue[hue++ % Hue.Length]; var on = rig.Layers.Where(l => s.Alpha(l) > 0 && Bends(f, l)).ToList();
                if (f.Lattice != null) { OverlayLattice(pen, s, f.Lattice, on, c, X, Y); continue; }
                for (int i = 0; i < f.Points.Length; i++)
                {
                    float x = f.Points[i][0], y = f.Points[i][1]; s.FormPoint(f, i, out float dx, out float dy); float ox = x + dx, oy = y + dy; foreach (var l in on) if (Carried(l, s.Vertices(l), x, y, ref ox, ref oy)) break;
                    if (dx * dx + dy * dy > 0.25f) pen.Line(X(ox - dx), Y(oy - dy), X(ox), Y(oy), c, 1.5f); pen.Circle(X(ox), Y(oy), 4, 0xFFFFFF); pen.Circle(X(ox), Y(oy), 2.8f, c); pen.Text(X(ox) + 6, Y(oy) - 3, f.PointNames[i], c, 1, 0xFFFFFF);
                }
            }
        }
        /// <summary>The bent grid, on the bone that its layers mostly hang from.</summary>
        static void OverlayLattice(Pen pen, Skel s, Lattice g, List<Layer> on, uint c, Func<float, float> X, Func<float, float> Y)
        {
            var by = on.SelectMany(l => Enumerable.Range(0, 4 * l.Count).Select(i => (b: l.BoneIx[i], w: l.Weight[i]))).Where(p => p.w > 0).GroupBy(p => p.b).OrderByDescending(q => q.Sum(p => p.w)).Select(q => q.Key).Cast<int?>().FirstOrDefault(); int across = g.Cols + 1;
            var at = g.Form.Points.Select((_, i) => { s.LatticePoint(g, i, out float x, out float y); if (by != null) s.BonePoint(by.Value, x, y, out x, out y); return (x: X(x), y: Y(y)); }).ToArray();
            for (int i = 0; i < at.Length; i++)
            {
                if (i % across < g.Cols) pen.Line(at[i].x, at[i].y, at[i + 1].x, at[i + 1].y, c, 1.2f); if (i / across < g.Rows) pen.Line(at[i].x, at[i].y, at[i + across].x, at[i + across].y, c, 1.2f);
                pen.Circle(at[i].x, at[i].y, 3.2f, 0xFFFFFF); pen.Circle(at[i].x, at[i].y, 2.2f, c); pen.Text(at[i].x + 5, at[i].y - 3, g.Form.PointNames[i], c, 1, 0xFFFFFF);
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
