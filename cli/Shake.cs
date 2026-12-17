// woora shake: how hair and cloth answer when the whole figure is moved, as numbers and as pictures.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Woora.Cli
{
    static partial class Program
    {
        /// <summary>A movement of the whole figure. At gives how far it has gone by u = 0..1: canvas heights right and down, degrees clockwise about the feet.</summary>
        internal sealed class Impulse { public string Name, Does; public float Seconds; public Func<float, (float x, float y, float turn)> At; }
        internal static readonly Impulse[] Impulses =
        {
            new Impulse { Name = "step", Does = "right by 10% of the canvas height in 0.2s", Seconds = 0.2f, At = u => (0.1f * u * u * (3 - 2 * u), 0, 0) },
            new Impulse { Name = "hop", Does = "up by 10% of the canvas height and down to a dead stop, 0.4s", Seconds = 0.4f, At = u => (0, -0.4f * u * (1 - u), 0) },
            new Impulse { Name = "tilt", Does = "15 degrees clockwise about the feet and back, 0.8s", Seconds = 0.8f, At = u => (0, 0, 7.5f * (1 - MathF.Cos(2 * MathF.PI * u))) }
        };
        const float Watched = 10; // seconds after the impulse

        internal sealed class Shaken
        {
            public string Name; public float Lag, PeakAt, Short, Long; public int Swings; public float? Settle;
            internal (float x, float y)[] Away; // where the tip is at every step, seen from where it would be without the impulse
        }

        /// <summary>One step of the impulse, then of the springs. n counts from 1. Gives the angle of the figure.</summary>
        static float Push(Skel s, Impulse p, int n)
        {
            float T = p.Seconds / Skel.Step, h = s.Rig.Height; var a = p.At(Math.Min(1, (n - 1) / T)); var b = p.At(Math.Min(1, n / T));
            if (b.turn != a.turn) s.Turned(b.turn - a.turn, s.Rig.Width * 0.5f, h); if (b.x != a.x || b.y != a.y) s.Moved((b.x - a.x) * h, (b.y - a.y) * h);
            s.Update(Skel.Step); return b.turn;
        }

        /// <summary>Closer to its place than this, in px, a tip counts as settled.</summary>
        internal static float Near(Rig r) => Math.Max(1, 0.002f * r.Height);

        /// <summary>Everything on a spring in the current outfit: the chains, and the helpers that have one.</summary>
        static List<(string name, int first, int count)> Swinging(Skel s) => Swinging(s.Rig).Where(c => s.Active(s.Rig.Bones[c.first])).ToList();
        static List<(string name, int first, int count)> Swinging(Rig r) => r.Chains.Select(c => (c.Name, c.First, c.Count)).Concat(r.Helpers.Where(h => h.Spring != null).Select(h => (r.Bones[h.Bone].Name, h.Bone, 1))).ToList();

        /// <summary>make gives a settled figure, the same each time.</summary>
        internal static List<Shaken> Shake(Func<Skel> make, Impulse p, Action<Skel, float> look = null)
        {
            Skel s = make(), still = make(), off = make(); off.Physics = SkelPhysics.Off; off.Update(0); var r = s.Rig; float near = Near(r);
            int hit = (int)MathF.Round(p.Seconds / Skel.Step), all = hit + (int)(Watched / Skel.Step); var parts = Swinging(s); var o = parts.Select(c => new Shaken { Name = c.name, Away = new (float, float)[all + 1] }).ToList();
            float[] End(Skel q, int i, bool tip) { var b = r.Bones[i]; q.BonePoint(i, tip ? b.TipX : b.X, tip ? b.TipY : b.Y, out var x, out var y); return new[] { x, y }; }
            for (int n = 0; n <= all; n++)
            {
                if (n > 0) { Push(s, p, n); still.Update(Skel.Step); off.Update(Skel.Step); }
                for (int k = 0; k < o.Count; k++)
                {
                    var c = parts[k]; var e = o[k]; int last = c.first + c.count - 1; var tip = End(s, last, true); var w = End(still, last, true); e.Away[n] = (tip[0] - w[0], tip[1] - w[1]); float d = Dist(tip, End(off, last, true)); if (d > e.Lag) { e.Lag = d; e.PeakAt = n * Skel.Step; }
                    for (int i = c.first; i <= last; i++) { float q = Dist(End(s, i, false), End(s, i, true)) / r.Bones[i].Length - 1; e.Short = Math.Min(e.Short, q); e.Long = Math.Max(e.Long, q); }
                }
                if (n % 4 == 0) look?.Invoke(s, n * Skel.Step);
            }
            foreach (var e in o)
            {
                var after = e.Away.Skip(hit).ToList(); int late = after.FindLastIndex(d => Size(d) > near); e.Settle = late == after.Count - 1 ? (float?)null : (late + 1) * Skel.Step; if (late < 0) continue;
                var far = after.OrderByDescending(Size).First(); float size = Size(far); int side = 0;
                foreach (var d in after) { float u = (d.x * far.x + d.y * far.y) / size; if (Math.Abs(u) <= near || Math.Sign(u) == side) continue; if (side != 0) e.Swings++; side = Math.Sign(u); }
            }
            return o;
        }

        static float Size((float x, float y) d) => MathF.Sqrt(d.x * d.x + d.y * d.y);

        /// <summary>When to look: at rest, then until little is left of the swing, closer together at first, with one picture at its very peak.</summary>
        internal static int[] Moments(List<Shaken> chains, int frames)
        {
            int n = chains[0].Away.Length, peak = 0, end = 0; var all = Enumerable.Range(0, n).Select(i => chains.Sum(c => Size(c.Away[i]))).ToArray();
            for (int i = 0; i < n; i++) if (all[i] > all[peak]) peak = i; for (int i = 0; i < n; i++) if (all[i] >= 0.15f * all[peak]) end = i;
            if (frames == 1) return new[] { peak }; end = Math.Max(end, frames - 1);
            var t = Enumerable.Range(0, frames).Select(i => (int)MathF.Round(end * MathF.Pow(i / (frames - 1f), 1.5f))).ToArray(); int at = 1; for (int i = 1; i < frames; i++) if (Math.Abs(t[i] - peak) < Math.Abs(t[at] - peak)) at = i;
            if (peak > 0) t[at] = peak; return t;
        }

        /// <summary>Shakes the figure, and finds the layers that fold or tear meanwhile, each at its worst moment.</summary>
        static (List<Shaken> chains, Dictionary<string, (int bad, float x, float y, float t)> folds) ShakeAndLook(Func<Skel> make, Impulse p)
        {
            var folds = new Dictionary<string, (int bad, float x, float y, float t)>();
            return (Shake(make, p, (q, t) => { if (t <= p.Seconds + 3) foreach (var (l, bad, x, y) in Folded(q)) if (!folds.TryGetValue(l.Name, out var old) || bad > old.bad) folds[l.Name] = (bad, x, y, t); }), folds);
        }

        static int ShakeCmd(string path)
        {
            Load(path); if (Swinging(rig).Count == 0) throw new Fail("the rig has no chains and no helpers with a spring, so nothing swings"); if (Swinging(Posed(false)).Count == 0) MustMove(Posed(false), Swinging(rig)[0].name, "shake"); int frames = (int)Num("frames", 6, 1, 60);
            float start = Num("t", 0, 0, 3600); Skel Make() { var q = Posed(false); q.Settle(start); return q; }
            var v = Frame(300); int w = v.PxW, h = v.PxH; var sheet = new Picture(frames * (w + 6) - 6, Impulses.Length * (h + 24)); var pen = new Pen(sheet); pen.Fill(0x303030); var rows = new List<object>(); var shaken = Together(Impulses, p => ShakeAndLook(Make, p));
            for (int r = 0; r < Impulses.Length; r++)
            {
                var p = Impulses[r]; var (chains, folds) = shaken[r];
                var at = Moments(chains, frames); var s = Make(); int n = 0; float turn = 0;
                for (int i = 0; i < frames; i++)
                {
                    while (n < at[i]) turn = Push(s, p, ++n); v.Turn = turn * MathF.PI / 180; int x = i * (w + 6), y = r * (h + 24); // the camera goes along with the figure, but does not turn
                    pen.Paste(raster.Draw(s, v, Bg()), x, y + 20); pen.Text(x + 4, y + 4, $"{p.Name} {n * Skel.Step:0.00}s", 0xFFFFFF, 2);
                }
                rows.Add(new
                {
                    name = p.Name, does = p.Does, frames = at.Select(i => R(i * Skel.Step)), folds = folds.Select(f => new { layer = f.Key, triangles = f.Value.bad, at = R(f.Value.t), near = new[] { MathF.Round(f.Value.x), MathF.Round(f.Value.y) } }),
                    chains = chains.Select(c => new { name = c.Name, lag = R(c.Lag), peakAt = R(c.PeakAt), stretch = new[] { 0 + R(100 * c.Short), 0 + R(100 * c.Long) }, swings = c.Swings, settle = c.Settle == null ? (float?)null : R(c.Settle.Value) })
                });
            }
            Out(new
            {
                image = Save(sheet, "shake.png"), size = new[] { sheet.W, sheet.H }, units = "canvas px, seconds, percent",
                note = $"lag: farthest the tip gets from where it would be without physics, at peakAt; stretch: shortest and longest any link gets; swings: times the tip passes its place after the impulse; settle: from the end of the impulse until it stays within {Near(rig):0.#}px, null if not in {Watched}s",
                impulses = rows
            });
            return 0;
        }
    }
}
