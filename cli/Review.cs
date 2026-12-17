// woora review: everything worth knowing about a rig from one command, so that an agent need not ask six times.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Woora.Cli
{
    static partial class Program
    {
        /// <summary>The clips named by --clip a,b, or all of them.</summary>
        static List<Clip> Clips(Rig r)
        {
            var only = List("clip"); if (only == null) return r.Clips.Values.ToList();
            foreach (var n in only) if (!r.Clips.ContainsKey(n)) throw new Fail($"no clip named \"{n}\". clips: {string.Join(", ", r.Clips.Keys)}");
            return only.Select(n => r.Clips[n]).ToList();
        }

        /// <summary>Pictures in rows, each with its label above it.</summary>
        static Picture Contact(List<List<(string label, Picture p)>> rows, int w, int h)
        {
            var o = new Picture(rows.Max(r => r.Count) * (w + 6) - 6, rows.Count * (h + 24)); var pen = new Pen(o); pen.Fill(0x303030);
            for (int r = 0; r < rows.Count; r++) for (int i = 0; i < rows[r].Count; i++)
                {
                    int x = i * (w + 6), y = r * (h + 24); var (label, p) = rows[r][i]; pen.Paste(p, x, y + 20); int size = Pen.Width(label, 2) <= w - 4 ? 2 : 1;
                    pen.Text(x + 4, y + (size == 2 ? 4 : 8), label.Substring(0, Math.Min(label.Length, Math.Max(1, (w - 4) / (6 * size)))), 0xFFFFFF, size);
                }
            return o;
        }

        static int Review(string path)
        {
            Load(path, false); if (!rig.Ok) { Out(new { ok = false, errors = rig.Issues.Count(i => i.Level == "error"), issues = rig.Issues.Select(Show) }); return 1; }
            const int Cols = 8; var v = Frame(200); int w = v.PxW, h = v.PxH; var bg = Bg(); var clips = Clips(rig);
            Skel Rest() { var s = new Skel(rig); Clothe(s); s.Settle(); return s; }
            bool swinging = Swinging(Rest()).Count > 0; var still = Swinging(rig).Select(c => c.name).Except(Swinging(Rest()).Select(c => c.name)).ToArray(); // belongs to other clothes

            List<Issue> issues = null; List<(string, Picture)> poses = null, shakes = new List<(string, Picture)>(); (List<Moved> moved, List<(string, Picture)> cells)[] clipped = null; (List<Shaken> chains, Dictionary<string, (int bad, float x, float y, float t)> folds)[] shaken = null;
            Together(new Action[]
            {
                () => issues = Problems(),
                () => poses = Together(new[] { new (string name, float v)[0] }.Concat(Ends(rig).Concat(LooseShapes().Select(n => (name: n, v: 1f))).Select(p => new[] { p })).Concat(Corners(rig)), e =>
                {
                    var s = new Skel(rig); Clothe(s); SetAll(s, e); s.Settle();
                    return (e.Length == 0 ? "at rest" : Label(e), raster.Draw(s, v, bg));
                }).Concat(FaceCells(v, bg)).ToList(),
                () => clipped = Together(clips, c =>
                {
                    // as trace measures it, and a picture at every eighth
                    var s = new Skel(rig); Clothe(s); s.Play(c.Name); s.Settle(); var pts = Tracked(s, null); int n = Math.Max(Cols, (int)MathF.Round(c.Length * 60)); var P = new List<float[][]>(); var cells = new List<(string, Picture)>();
                    for (int f = 0; f <= n; f++)
                    {
                        if (f > 0) s.Update(c.Length / n); P.Add(Points(s, pts));
                        if (cells.Count < Cols && f == cells.Count * n / Cols) cells.Add(($"{c.Name} {c.Length * f / n:0.00}s", raster.Draw(s, v, bg)));
                    }
                    return (Motion(pts, P, c.Length / n), cells);
                }),
                () =>
                {
                    if (!swinging) return; var all = Together(Impulses, p =>
                    {
                        var r = ShakeAndLook(Rest, p); int peak = Moments(r.chains, 1)[0]; var s = Rest(); float turn = 0; for (int n = 1; n <= peak; n++) turn = Push(s, p, n);
                        var q = v; q.Turn = turn * MathF.PI / 180; return (r, ($"{p.Name} {peak * Skel.Step:0.00}s", raster.Draw(s, q, bg)));
                    });
                    shaken = all.Select(a => a.r).ToArray(); shakes = all.Select(a => a.Item2).ToList();
                }
            }, a => { a(); return 0; });

            var rows = new List<List<(string, Picture)>>(); poses.AddRange(shakes); for (int i = 0; i < poses.Count; i += Cols) rows.Add(poses.Skip(i).Take(Cols).ToList()); rows.AddRange(clipped.Select(c => c.cells)); var sheet = Contact(rows, w, h);
            Out(new
            {
                ok = true, warnings = issues.Count, issues = issues.Select(Show), image = Save(sheet, "review.png"), size = new[] { sheet.W, sheet.H }, units = "canvas px, seconds",
                note = "clips: the points that move most, and how far apart the two ends of a loop are. swings: for each chain the shake that moves it most, as in woora shake. notWorn: chains that move only in other clothes; see them with --wear",
                clips = clips.Select((c, i) => new { name = c.Name, length = c.Length, loop = c.Loop, seam = c.Loop ? R(clipped[i].moved.Max(m => m.Seam)) : (float?)null, most = clipped[i].moved.OrderByDescending(m => m.X + m.Y).Take(3).Where(m => m.X + m.Y > 0).Select(m => new { name = m.Name, moveX = R(m.X), moveY = R(m.Y), peakSpeed = R(m.Speed) }), events = InfoEvents(c) }),
                swings = !swinging ? new object[0] : Enumerable.Range(0, shaken[0].chains.Count).Select(k =>
                {
                    int by = Enumerable.Range(0, Impulses.Length).OrderByDescending(i => shaken[i].chains[k].Lag).First(); var c = shaken[by].chains[k];
                    return (object)new { name = c.Name, by = Impulses[by].Name, lag = R(c.Lag), swings = c.Swings, settle = c.Settle == null ? (float?)null : R(c.Settle.Value) };
                }).ToArray(),
                notWorn = still, foldsWhenShaken = !swinging ? new object[0] : shaken.SelectMany((r, i) => r.folds.Select(f => (object)new { by = Impulses[i].Name, layer = f.Key, triangles = f.Value.bad, at = R(f.Value.t), near = new[] { MathF.Round(f.Value.x), MathF.Round(f.Value.y) } })).ToArray()
            });
            return 0;
        }
    }
}
