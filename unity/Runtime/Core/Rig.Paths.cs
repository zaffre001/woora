// Paths: curves that bones follow, like a tail, a snake, the links of a track or a cart on a rail.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Woora
{
    /// <summary>Along: each bone turns with the direction of the curve at its place. Chain: each points at the place of the next. Keep: they turn only by their own channels.</summary>
    public enum PathTurn { Along, Chain, Keep }

    /// <summary>A curve that is carried by bones, and the bones that follow it.</summary>
    public sealed class BonePath
    {
        public string Name; public int Index;
        /// <summary>One bone, or a run of them, each the child of the one before.</summary>
        public int[] Bones = new int[0];
        public bool Closed; public PathTurn Turn; public float Mix = 1, Stretch; public int SlideChannel, MixChannel, SpacingChannel = -1; // spacing only for a run
        /// <summary>The points of the curve in the picture, as x, y pairs, and what carries them: four bones for each point, as in a layer.</summary>
        public int Count; public float[] Rest; public int[] BoneIx; public float[] Weight, Z; public Depth Depth;
        /// <summary>Every bone that carries the curve. They are posed before the bones that follow it.</summary>
        public int[] Needs = new int[0];
        /// <summary>Length of the curve in the picture.</summary>
        public float Length => Line == null ? 0 : (float)Line.Length;
        internal Spline Line; internal PathPlace[] Places = new PathPlace[0]; // one for each bone, and one for the tip of the last when that is what it points at
        internal Node Node;
    }

    /// <summary>Where something lies by the curve in the picture. (X, Y): the place itself. First + Way: how far along the curve, beyond its ends too. Side: how far beside it, Ahead: what is left along it.
    /// (Fx, Fy), (Tx, Ty): what that comes to on the curve as drawn, and the direction there.</summary>
    struct PathPlace { public double X, Y, First, Way, Side, Ahead, Fx, Fy, Tx, Ty; public double S => First + Way; }

    /// <summary>A smooth curve through points, on which places are told by the distance along it. Every step through the points is a cubic; the points may be near or far from each other (centripetal Catmull-Rom).</summary>
    sealed class Spline
    {
        const int Parts = 16;
        public readonly int Count; public readonly bool Closed; public readonly double[] X, Y;
        readonly int pieces; readonly double[] mx, my, h, arc, speed; // the way the curve runs at each point; by piece the width of its parameter; at each part of a piece the distance so far, and how fast it goes there
        public double Length => arc[arc.Length - 1];

        public Spline(int count, bool closed)
        {
            Count = count; Closed = closed; pieces = closed ? count : count - 1; X = new double[count]; Y = new double[count]; mx = new double[count]; my = new double[count]; h = new double[pieces];
            arc = new double[pieces * Parts + 1]; speed = new double[arc.Length];
        }

        /// <summary>After X and Y have changed.</summary>
        public void Fit()
        {
            for (int k = 0; k < pieces; k++) { int n = k + 1 == Count ? 0 : k + 1; double dx = X[n] - X[k], dy = Y[n] - Y[k]; h[k] = Math.Max(1e-3, Math.Sqrt(Math.Sqrt(dx * dx + dy * dy))); }
            for (int k = 0; k < Count; k++)
            {
                if (!Closed && (k == 0 || k == Count - 1)) continue;
                int a = k == 0 ? Count - 1 : k - 1, b = k + 1 == Count ? 0 : k + 1; double p = h[a], q = h[k];
                mx[k] = (X[k] - X[a]) / p - (X[b] - X[a]) / (p + q) + (X[b] - X[k]) / q; my[k] = (Y[k] - Y[a]) / p - (Y[b] - Y[a]) / (p + q) + (Y[b] - Y[k]) / q;
            }
            if (!Closed) { End(0, 1, h[0]); End(Count - 1, Count - 2, -h[pieces - 1]); }
            double sum = 0; speed[0] = Math.Sqrt(mx[0] * mx[0] + my[0] * my[0]);
            for (int k = 0; k < pieces; k++)
                for (int i = 0; i < Parts; i++) // Simpson's rule
                {
                    int at = k * Parts + i; double half = Speed(k, (i + 0.5) / Parts), end = Speed(k, (i + 1.0) / Parts);
                    sum += h[k] / Parts / 6 * (speed[at] + 4 * half + end); arc[at + 1] = sum; speed[at + 1] = end;
                }
        }

        /// <summary>An open curve leaves its ends without bending there. Two points are joined by a straight line.</summary>
        void End(int k, int next, double width)
        {
            double cx = (X[next] - X[k]) / width, cy = (Y[next] - Y[k]) / width; if (Count == 2) { mx[k] = cx; my[k] = cy; return; }
            mx[k] = 1.5 * cx - 0.5 * mx[next]; my[k] = 1.5 * cy - 0.5 * my[next];
        }

        double Speed(int k, double u) { Slope(k, u, out double x, out double y); return Math.Sqrt(x * x + y * y); }
        void Slope(int k, double u, out double x, out double y)
        {
            int n = k + 1 == Count ? 0 : k + 1; double p = 6 * u * (u - 1) / h[k], a = (3 * u - 4) * u + 1, b = (3 * u - 2) * u;
            x = p * (X[k] - X[n]) + a * mx[k] + b * mx[n]; y = p * (Y[k] - Y[n]) + a * my[k] + b * my[n];
        }

        /// <summary>The place at distance s along the curve and the direction there, of length 1. A closed curve goes round again; beyond the ends of an open one it goes straight on.</summary>
        public void At(double s, out double x, out double y, out double tx, out double ty)
        {
            double beyond = 0, all = Length;
            if (Closed) { if (all > 0) s -= all * Math.Floor(s / all); } else if (s < 0) { beyond = s; s = 0; } else if (s > all) { beyond = s - all; s = all; }
            int i = 0, j = arc.Length - 1; while (j - i > 1) { int m = (i + j) / 2; if (arc[m] <= s) i = m; else j = m; }
            // within a part the parameter follows the distance as a cubic with the right slope at both ends, which keeps equal distances equal
            double d = arc[j] - arc[i], q = d > 1e-12 ? Math.Min(1, Math.Max(0, (s - arc[i]) / d)) : 0; int k = i / Parts, n = k + 1 == Count ? 0 : k + 1;
            double step = h[k] / Parts, a = Math.Min(3, d / Math.Max(1e-12, speed[i] * step)), b = Math.Min(3, d / Math.Max(1e-12, speed[j] * step));
            double u = (i % Parts + q * ((1 - q) * (1 - q) * a + q * (3 - 2 * q) + q * (q - 1) * b)) / Parts, u2 = u * u, u3 = u2 * u;
            double p0 = 2 * u3 - 3 * u2 + 1, p1 = 3 * u2 - 2 * u3, m0 = h[k] * (u3 - 2 * u2 + u), m1 = h[k] * (u3 - u2);
            x = p0 * X[k] + p1 * X[n] + m0 * mx[k] + m1 * mx[n]; y = p0 * Y[k] + p1 * Y[n] + m0 * my[k] + m1 * my[n];
            Slope(k, u, out tx, out ty); double l = Math.Sqrt(tx * tx + ty * ty); if (l < 1e-9) { tx = X[n] - X[k]; ty = Y[n] - Y[k]; l = Math.Sqrt(tx * tx + ty * ty); }
            if (l < 1e-9) { tx = 1; ty = 0; } else { tx /= l; ty /= l; }
            x += beyond * tx; y += beyond * ty;
        }

        /// <summary>The distance along the curve of the place nearest to a point. Where the curve comes by more than once, it is the place that is about apart from the one before.</summary>
        public double Nearest(double px, double py, double before, double apart)
        {
            double Off(double s) { At(s, out double x, out double y, out _, out _); return Math.Sqrt((x - px) * (x - px) + (y - py) * (y - py)); }
            int n = 4 * arc.Length; double all = Length, step = all / n, best = double.MaxValue, at = 0;
            for (int i = 0; i <= n; i++)
            {
                double s = i * step, way = Math.Abs(s - before); if (Closed) way = Math.Min(way, all - way);
                double o = Off(s) + (apart > 0 ? 0.1 * Math.Abs(way - apart) : 0); if (o < best) { best = o; at = s; }
            }
            double In(double s) => Closed ? s : Math.Min(all, Math.Max(0, s));
            for (; step > 1e-10 * all; step /= 2) for (int i = 0; i < n; i++) { double less = In(at - step), more = In(at + step), o = Off(at); if (Off(less) < o) at = less; else if (Off(more) < o) at = more; else break; }
            return at;
        }
    }

    public sealed partial class Rig
    {
        public readonly List<BonePath> Paths = new List<BonePath>();
        const int MaxPathPoints = 64;

        public static IEnumerable<string> PathChannels(BonePath p) => p.Bones.Length > 1 ? new[] { "slide", "spacing", "mix" } : new[] { "slide", "mix" };

        void ReadPaths(Node all)
        {
            foreach (var f in all.Fields())
            {
                if (!Name(f.Key, f.Value)) continue;
                var p = new BonePath { Name = f.Key, Index = Paths.Count, Node = f.Value }; Paths.Add(p); // also when broken, as with limbs
                ReadPath(p, f.Value);
            }
            all.Done();
        }

        void ReadPath(BonePath p, Node n)
        {
            if (!n.IsObj) { n.Error("expected { points, bind, bones }"); return; }
            Node points = n["points"], bind = n["bind"], bones = n["bones"], turn = n["rotate"]; p.Closed = n["closed"].Bool(false); p.Stretch = n["stretch"].Num(0, 0, 2); p.Mix = n["mix"].Num(1, 0, 1); p.Depth = ReadDepth(n["depth"], 1);
            var at = points.Points(p.Closed ? 3 : 2); string way = turn.Str(); n.Done(); bool ok = at.Count >= (p.Closed ? 3 : 2);
            if (!points.Exists) points.Error("points is required: places of the picture that the curve goes through, [[x, y], ...]");
            if (at.Count > MaxPathPoints) { points.Error($"{at.Count} points are too many", $"a curve takes up to {MaxPathPoints}; it is smooth between them"); ok = false; }
            for (int i = 1; ok && i < at.Count + (p.Closed ? 1 : 0); i++)
            {
                var a = at[i - 1]; var b = at[i % at.Count]; if (Sq(a[0] - b[0]) + Sq(a[1] - b[1]) >= 0.25f) continue; ok = false; // the loop ends here
                points.Error(i == at.Count ? "the last point is on the first" : $"points {i} and {i + 1} are on the same place", i == at.Count ? "leave it out: a closed curve goes back to the first point by itself" : "leave one of them out");
            }

            var run = new List<int>(); var list = bones.Items(); bool good = true;
            if (!bones.Exists || bones.IsArr && list.Count == 0) bones.Error("bones is required: the bones that follow the curve, each the child of the one before, or one bone that slides");
            foreach (var item in list) { int b = Follower(p, item, run); if (b < 0) { good = false; break; } run.Add(b); }
            foreach (int b in run) if (good) { Bones[b].Path = p; Bones[b].PathLink = run.IndexOf(b); }
            good &= run.Count > 0; if (good) p.Bones = run.ToArray();

            p.Turn = run.Count > 1 ? PathTurn.Chain : PathTurn.Along;
            if (way != null)
            {
                int t = Array.IndexOf(new[] { "along", "chain", "keep" }, way); if (t < 0) { turn.Error($"\"{way}\" is not a way to turn", "use along (with the curve), chain (each bone at the next) or keep (by their own rot)"); ok = false; } else p.Turn = (PathTurn)t;
                if (good && p.Turn == PathTurn.Chain && run.Count == 1 && !Bones[run[0]].Pointed) { turn.Error($"\"{Bones[run[0]].Name}\" has no next bone and no tip to point at", $"give \"{Bones[run[0]].Name}\" a tip, or use along"); ok = false; }
            }

            var held = PathBind(p, bind, at, ref ok); if (!ok || !good || held == null) return;
            p.Count = at.Count; p.Rest = at.SelectMany(q => q).ToArray(); held(p); p.Needs = Enumerable.Range(0, p.Weight.Length).Where(i => p.Weight[i] > 0).Select(i => p.BoneIx[i]).Distinct().ToArray();
            foreach (int c in p.Needs)
            {
                int up = c; while (up >= 0 && up != run[0]) up = Bones[up].Parent; if (up < 0) continue; string carrier = Bones[c].Name;
                bind.Error(run.Contains(c) ? $"\"{carrier}\" follows the curve, so it cannot carry it" : $"\"{carrier}\" moves with the bones that follow the curve, because it hangs from \"{Bones[Bones[c].Parent].Name}\", so it cannot carry it",
                    "the curve needs bones that it does not move" + (Bones[run[0]].Parent < 0 ? "" : $", like \"{Bones[Bones[run[0]].Parent].Name}\"")); p.Needs = new int[0]; return;
            }
            RestPath(p);
        }

        /// <summary>A bone that may follow the curve after those in the run. Returns -1 when it may not.</summary>
        int Follower(BonePath p, Node n, List<int> run)
        {
            string s = n.Str(); if (s == null) { if (!n.Exists) n.Error("a bone name is required"); return -1; }
            int i = Bones.FindIndex(x => x.Name == s); bool chain = i >= 0 && Bones[i].Chain != null || Chains.Any(c => c.Name == s);
            if (chain) { n.Error($"\"{s}\" is a chain, which moves by physics and cannot follow a path", "use bones from \"bones\"; a chain can hang from them, or carry the curve"); return -1; }
            if (i < 0) { n.Error($"no bone named \"{s}\"", Names.Hint(s, Bones.Where(x => x.Chain == null && x.Helper == null).Select(x => x.Name))); return -1; }
            if (Bones[i].Helper != null) { n.Error($"\"{s}\" is a helper, which finds its own place", "use a bone from \"bones\"; a helper can follow it, or carry the curve"); return -1; }
            if (Bones[i].Path != null) { n.Error($"\"{s}\" already follows the path \"{Bones[i].Path.Name}\"", "a bone can follow only one curve"); return -1; }
            var k = Iks.Find(x => Bones[x.First].Ik == x && (x.First == i || x.Second == i)); if (k != null) { n.Error($"\"{s}\" belongs to the limb \"{k.Name}\", which places it already", "take it out of one of the two; a limb can hang from a bone that follows a path"); return -1; }
            if (run.Count > 0 && Bones[i].Parent != run[run.Count - 1])
            {
                var last = Bones[run[run.Count - 1]]; int up = Bones[i].Parent;
                n.Error($"\"{s}\" is not a child of \"{last.Name}\"", last.Parent == i ? "list them from the parent on" : up < 0 ? $"\"{s}\" has no parent; things that slide by themselves need a path each" : $"its parent is \"{Bones[up].Name}\""); return -1;
            }
            return i;
        }

        /// <summary>What carries the curve: one bone, a bone for each point, or a bind as of an area. Gives what fills it in, or null.</summary>
        Action<BonePath> PathBind(BonePath p, Node bind, List<float[]> at, ref bool ok)
        {
            if (!bind.Exists) { bind.Error("bind is required: what carries the curve", "a bone name, a list with a bone for each point, or { base, chains, limb, zones }"); return null; }
            if (!bind.IsArr) { int errors = Issues.Count(i => i.Level == "error"); var b = ReadBind(bind, false); if (Issues.Count(i => i.Level == "error") > errors) return null; return q => BuildWeights(q.Rest, q.Depth, b, out q.BoneIx, out q.Weight, out q.Z); }
            var each = new List<int>(); var list = bind.Items();
            foreach (var item in list)
            {
                string s = item.Str(); int i = s == null ? -1 : Bones.FindIndex(x => x.Name == s); each.Add(i); if (i >= 0) continue; var ch = Chains.Find(c => c.Name == s); ok = false;
                if (ch != null) item.Error($"\"{s}\" is a chain of {ch.Count} bones", $"name one of them, like \"{s}_{ch.Count}\""); else if (s != null || !item.Exists) item.Error(s == null ? "a bone name is required" : $"no bone named \"{s}\"", s == null ? null : Names.Hint(s, Bones.Select(x => x.Name)));
            }
            if (list.Count != at.Count) { if (at.Count > 0) bind.Error($"bind names {list.Count} bones for {at.Count} points", "name one for each point, in the same order, or one bone for all of them as \"bind\": \"body\""); ok = false; }
            return q =>
            {
                q.BoneIx = new int[4 * q.Count]; q.Weight = new float[4 * q.Count]; q.Z = new float[4 * q.Count];
                for (int i = 0; i < q.Count; i++) { var v = Bones[each[i]].Volume; q.BoneIx[4 * i] = each[i]; q.Weight[4 * i] = 1; if (v != null) q.Z[4 * i] = q.Depth.At(v, q.Rest[2 * i], q.Rest[2 * i + 1]); }
            };
        }

        /// <summary>Where the bones lie by the curve in the picture.</summary>
        void RestPath(BonePath p)
        {
            var line = p.Line = new Spline(p.Count, p.Closed); for (int i = 0; i < p.Count; i++) { line.X[i] = p.Rest[2 * i]; line.Y[i] = p.Rest[2 * i + 1]; } line.Fit();
            var last = Bones[p.Bones[p.Bones.Length - 1]]; var at = p.Bones.Select(b => (Bones[b].X, Bones[b].Y)).ToList(); if (p.Turn == PathTurn.Chain && last.Pointed) at.Add((last.TipX, last.TipY));
            p.Places = new PathPlace[at.Count];
            for (int i = 0; i < at.Count; i++)
            {
                ref var o = ref p.Places[i]; o.X = at[i].Item1; o.Y = at[i].Item2; double was = i == 0 ? 0 : p.Places[i - 1].S, all = line.Length, apart = i == 0 ? 0 : Math.Sqrt((o.X - at[i - 1].Item1) * (o.X - at[i - 1].Item1) + (o.Y - at[i - 1].Item2) * (o.Y - at[i - 1].Item2));
                double s = line.Nearest(o.X, o.Y, p.Closed ? was - all * Math.Floor(was / all) : Math.Min(all, Math.Max(0, was)), apart); line.At(s, out double x, out double y, out double tx, out double ty);
                if (p.Closed) { if (i > 0) s -= all * Math.Round((s - was) / all); } // the run goes on over the place where the curve begins
                else { double on = (o.X - x) * tx + (o.Y - y) * ty; if (s <= 0 && on < 0) s = on; else if (s >= all && on > 0) s = all + on; }
                o.First = i == 0 ? s : p.Places[0].First; o.Way = s - o.First; line.At(o.S, out x, out y, out o.Tx, out o.Ty); // as it is worked out in every frame, so that the difference is exactly 0 in the picture
                o.Ahead = (o.X - x) * o.Tx + (o.Y - y) * o.Ty; o.Side = (o.Y - y) * o.Tx - (o.X - x) * o.Ty; Beside(ref o, x, y, o.Tx, o.Ty, out o.Fx, out o.Fy);
            }
        }
        internal static void Beside(ref PathPlace o, double x, double y, double tx, double ty, out double px, out double py) { px = x + o.Ahead * tx - o.Side * ty; py = y + o.Ahead * ty + o.Side * tx; }

        /// <summary>Told when bones wait for each other and a path is one of the reasons. loop: the bones, each needing the next, the first one again at the end.</summary>
        bool PathLoop(List<int> loop)
        {
            bool Carries(int q) { var b = Bones[loop[q]]; return b.Path != null && b.PathLink == 0 && b.Parent != loop[q + 1] && Array.IndexOf(b.Path.Needs, loop[q + 1]) >= 0; }
            int n = loop.Count - 1, first = Enumerable.Range(0, n).Where(Carries).DefaultIfEmpty(-1).First(); if (first < 0) return false;
            string Who(int q) => Carries(q) ? Bones[loop[q]].Path.Name : Bones[loop[q]].Name; var p = Bones[loop[first]].Path;
            p.Node["bind"].Error("this path waits for itself: " + string.Join(", ", Enumerable.Range(0, n).Select(i => (first + i) % n).Select(q => $"\"{Who(q)}\" needs \"{Who((q + 1) % n)}\"")),
                "let bones carry the curve that neither hang from the bones on it nor follow them"); return true;
        }

        int PathTargets(int at)
        {
            foreach (var p in Paths)
            {
                p.SlideChannel = at; Targets[p.Name + ".slide"] = at++; p.MixChannel = at; Targets[p.Name + ".mix"] = at++;
                if (p.Bones.Length > 1) { p.SpacingChannel = at; Targets[p.Name + ".spacing"] = at++; }
            }
            return at;
        }
        /// <summary>Whether a whole number more or less is the same place: the slide of a closed curve.</summary>
        bool GoesRound(int target) => Paths.Exists(p => p.Closed && p.SlideChannel == target);
    }
}
