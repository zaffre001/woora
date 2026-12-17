// Turns what moves in a Spine clip into keys of a rig: the keys of the source where they mean the same here, or else samples with the needless ones left out.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Woora.Cli
{
    static partial class Spine
    {
        /// <summary>The moments at which a clip is looked at. One at which something jumps comes twice, first just before the jump.</summary>
        internal sealed class Moments
        {
            public double[] T; public bool[] Before; public HashSet<double> Jumps = new HashSet<double>(); public int Count => T.Length;
            public Moments(Anim a, double length, double rate)
            {
                var all = new SortedSet<double>(); for (int i = 0; i <= length * rate + 1e-6; i++) all.Add(Math.Min(length, i / rate)); all.Add(length);
                foreach (var l in a.Lines) { Keys(l.T, l.Ease); if (l.Of == Of.Ik) for (int i = 1; i < l.T.Length; i++) for (int p = 2; p < 5; p++) if (l.V[i][p] != l.V[i - 1][p]) Jumps.Add(l.T[i]); if (l.T[0] > 0) Jumps.Add(l.T[0]); }
                foreach (var l in a.Deforms) { Keys(l.T, l.Ease); if (l.T[0] > 0) Jumps.Add(l.T[0]); } foreach (var t in a.Swaps.SelectMany(s => s.T).Concat(a.Turns.SelectMany(s => s.T))) if (t > 0) Jumps.Add(t);
                void Keys(double[] T, byte[] ease) { for (int i = 0; i < T.Length; i++) { all.Add(T[i]); if (i > 0 && (ease[i - 1] == 1 || T[i] == T[i - 1]) && T[i] > 0) Jumps.Add(T[i]); } }
                var t2 = new List<double>(); var b = new List<bool>(); double last = -1; foreach (double t in all.Concat(Jumps).Distinct().OrderBy(t => t)) { if (t > length || t - last < 1e-7 && !Jumps.Contains(t)) continue; if (Jumps.Contains(t)) { t2.Add(t); b.Add(true); } t2.Add(t); b.Add(false); last = t; } T = t2.ToArray(); Before = b.ToArray();
            }
            public void Add(HashSet<int> after) { var t = new List<double>(); var b = new List<bool>(); for (int i = 0; i < Count; i++) { t.Add(T[i]); b.Add(Before[i]); if (after.Contains(i)) { t.Add((T[i] + T[i + 1]) / 2); b.Add(false); } } T = t.ToArray(); Before = b.ToArray(); }
        }

        /// <summary>Ease: 0 linear, 1 step, 2 the Bezier curve X1, Y1, X2, Y2 from 0 to 1.</summary>
        internal struct Key { public double T, V, X1, Y1, X2, Y2; public byte Ease; public Key(double t, double v, byte ease = 0) { T = t; V = v; Ease = ease; X1 = Y1 = X2 = Y2 = 0; } }

        /// <summary>How long before a jump the old value is written once more.</summary>
        const double Just = 2e-4;

        internal static class Track
        {
            public static double Value(List<Key> k, double t, bool before)
            {
                int i = -1; while (i + 1 < k.Count && (before ? k[i + 1].T < t : k[i + 1].T <= t)) i++; if (i < 0) return k[0].V; if (i == k.Count - 1 || k[i].Ease == 1) return k[i].V;
                double u = (t - k[i].T) / (k[i + 1].T - k[i].T); if (k[i].Ease == 2) u = Bezier(0, 0, k[i].X1, k[i].Y1, k[i].X2, k[i].Y2, 1, 1, u); return k[i].V + (k[i + 1].V - k[i].V) * u;
            }

            /// <summary>The keys of the source for value = plus + the sum of gain x number, or null where that is no curve between two values. start: what counts before the first key.</summary>
            public static List<Key> Exact(Timeline l, double[] gain, double plus, double start)
            {
                var r = new List<Key>(); int n = l.T.Length; double V(int i) { double v = plus; for (int p = 0; p < gain.Length; p++) if (gain[p] != 0) v += gain[p] * l.V[i][p]; return v; } if (l.T[0] > 0) r.Add(new Key(0, start, 1));
                for (int i = 0; i < n; i++)
                {
                    var k = new Key(l.T[i], V(i), l.Ease[i]); if (i + 1 < n && l.T[i + 1] - l.T[i] < 1e-5) return null;
                    if (i + 1 < n && l.Ease[i] == 2)
                    {
                        double span = l.T[i + 1] - l.T[i], rise = V(i + 1) - k.V, y1 = plus - k.V, y2 = y1, most = 0; int first = -1; var c = l.Curve[i];
                        for (int p = 0; p < gain.Length; p++)
                        {
                            if (gain[p] == 0) continue; int o = 4 * p; y1 += gain[p] * c[o + 1]; y2 += gain[p] * c[o + 3]; double flat = Math.Abs(gain[p]) * new[] { c[o + 1], c[o + 3], l.V[i + 1][p] }.Max(v => Math.Abs(v - l.V[i][p])); if (flat < 1e-6) continue; most = Math.Max(most, flat);
                            if (first < 0) first = o; else if (Math.Abs(c[o] - c[first]) > 1e-5 || Math.Abs(c[o + 2] - c[first + 2]) > 1e-5) return null;
                        }
                        if (first < 0) k.Ease = 0; else if (Math.Abs(rise) < 1e-3 * most || Math.Abs(rise) < 1e-5) return null; else { k.X1 = (c[first] - l.T[i]) / span; k.X2 = (c[first + 2] - l.T[i]) / span; k.Y1 = y1 / rise; k.Y2 = y2 / rise; if (k.X1 == k.Y1 && k.X2 == k.Y2) k.Ease = 0; }
                    }
                    r.Add(k);
                }
                return r;
            }

            /// <summary>Straight lines through samples that stay within tol of all of them.</summary>
            public static List<Key> Sampled(Moments m, double[] v, double tol)
            {
                var r = new List<Key>(); int from = 0;
                for (int i = 1; i <= v.Length; i++)
                {
                    if (i < v.Length && !(m.Before[i - 1] && Math.Abs(v[i] - v[i - 1]) > tol)) continue; // a run goes on until the next jump
                    Run(m, v, from, i - 1, tol, r, i < v.Length); from = i;
                }
                return r;
            }
            static void Run(Moments m, double[] v, int a, int b, double tol, List<Key> r, bool jumps)
            {
                bool flat = true; for (int i = a + 1; i <= b && flat; i++) flat = Math.Abs(v[i] - v[a]) <= Math.Min(tol, 1e-3); if (flat) { r.Add(new Key(m.T[a], v[a], 1)); return; }
                int at = a; r.Add(new Key(m.T[a], v[a])); double lo = double.MinValue, hi = double.MaxValue; int good = a;
                for (int i = a + 1; i <= b; i++)
                {
                    double dt = m.T[i] - m.T[at]; if (dt <= 0) continue; double s = (v[i] - v[at]) / dt;
                    if (good > at && (s < lo || s > hi)) { at = good; r.Add(new Key(m.T[at], v[at])); lo = double.MinValue; hi = double.MaxValue; i = at; continue; }
                    good = i; lo = Math.Max(lo, s - tol / dt); hi = Math.Min(hi, s + tol / dt);
                }
                if (good > at) r.Add(new Key(m.T[good], v[good])); if (!jumps) return;
                var end = r[r.Count - 1]; r.RemoveAt(r.Count - 1); if (r.Count == 0 || end.T - Just > r[r.Count - 1].T + 1e-5) end.T -= Just; end.Ease = 1; r.Add(end);
            }

            /// <summary>What to write: null for nothing, a number, or keys. A loop must end on its first value; what does not, such as a wheel after a whole turn, jumps there in the last moment.</summary>
            public static object Write(List<Key> k, double length, bool loop, double near, double still = 2e-5)
            {
                k = new List<Key>(k); double first = k[0].V; if (k.All(x => Math.Abs(x.V - first) < still) && !k.Any(x => x.Ease == 2)) return Math.Abs(first) < still ? null : (object)N(first);
                if (loop)
                {
                    var end = k[k.Count - 1]; bool same = Math.Abs(end.V - first) <= near;
                    if (same) { if (end.T > length - 1e-5) { end.T = length; end.V = first; k[k.Count - 1] = end; } else if (Math.Abs(end.V - first) < 1e-4) { end.V = first; end.Ease = 0; k[k.Count - 1] = end; } else { end.Ease = 0; k[k.Count - 1] = end; } }
                    else { k.RemoveAt(k.Count - 1); if (end.T > length - 2 * Just) end.T = k.Count > 0 ? Math.Max(k[k.Count - 1].T + 2e-5, length - Just) : length - Just; end.Ease = 1; k.Add(end); if (end.T < length - 1e-5) k.Add(new Key(length, first)); }
                }
                var list = new List<object>(); double last = -1;
                for (int i = 0; i < k.Count; i++)
                {
                    var q = k[i]; if (q.T - last < 1e-5 && i > 0) continue; last = q.T; bool final = i == k.Count - 1; object t = N(q.T, 6), v = N(q.V); if (final || q.Ease == 0) list.Add(new[] { t, v });
                    else if (q.Ease == 1) list.Add(new[] { t, v, "step" }); else list.Add(new[] { t, v, new Map().Put("bezier", new object[] { N(Math.Min(1, Math.Max(0, q.X1)), 5), N(q.Y1, 5), N(Math.Min(1, Math.Max(0, q.X2)), 5), N(q.Y2, 5) }) });
                }
                return new Map().Put("ease", "linear").Put("keys", list);
            }
            /// <summary>A number with so many digits after the point. Times need more than places do.</summary>
            public static object N(double v, int digits = 5) { if (!(Math.Abs(v) < 1e9)) throw Bad("a value runs out of bounds in a clip"); decimal d = Math.Round((decimal)v, digits); return d == 0 ? 0 : d / 1.000000000000000000000000000000000m; }
        }

        // ---- a matrix as the turn and the scale of one bone, or of two on the same place ----

        /// <summary>What is left when a bone is turned by Rot and then scaled along x and y of the picture. Inner: the turn of a second bone, inside the first, that comes before the scale.</summary>
        internal sealed class Parts { public double[] Rot, Sx, Sy, Inner; public bool Two; }
        static double Off(Place a) { double x = a.WideX, y = a.WideY, m = Math.Max(x, y); return m < 1e-9 ? 0 : Math.Abs(a.A * a.B + a.C * a.D) / m; }

        internal static Parts Split(Place[] a, double own, double tol, bool[] before)
        {
            var r = new Parts(); if (a.All(m => Off(m) <= tol)) { One(a, 0, r, before); return r; }
            r.Two = true; var slant = Enumerable.Repeat(own, a.Length).ToArray(); bool Fits() { for (int i = 0; i < a.Length; i++) if (Off(a[i] * Place.Turn(slant[i])) > tol) return false; return true; }
            double Axis(Place m) => 0.5 * Math.Atan2(2 * (m.A * m.B + m.C * m.D), m.A * m.A + m.C * m.C - m.B * m.B - m.D * m.D) / Rad; double Uneven(Place m) { double p = m.A * m.A + m.C * m.C, q = m.B * m.B + m.D * m.D; return Math.Sqrt(Sq(p - q) + 4 * Sq(m.A * m.B + m.C * m.D)) / Math.Max(1e-9, Math.Sqrt(p + q)); }
            if (!Fits())
            {
                var most = a.OrderByDescending(Uneven).First(); double one = Near(Axis(most), own, 90); for (int i = 0; i < a.Length; i++) slant[i] = one;
                if (!Fits()) { int at = Array.FindIndex(a, m => Uneven(m) > tol); double last = at < 0 ? own : Near(Axis(a[at]), own, 90); for (int i = 0; i < a.Length; i++) { if (Uneven(a[i]) > tol) last = Near(Axis(a[i]), last, 90); slant[i] = last; } }
            }
            r.Inner = slant.Select(s => -s).ToArray(); One(a.Select((m, i) => m * Place.Turn(slant[i])).ToArray(), slant[0], r, before); return r;
        }
        static double Sq(double v) => v * v;
        static double Near(double v, double to, double step) => v + step * Math.Round((to - v) / step);

        static void One(Place[] a, double near, Parts r, bool[] before)
        {
            int n = a.Length; r.Rot = new double[n]; r.Sx = new double[n]; r.Sy = new double[n]; double last = near, size = a.Max(m => Math.Max(m.WideX, m.WideY)), was = 0; int signX = 1, signY = 1; bool begun = false;
            for (int i = 0; i < n; i++)
            {
                var m = a[i]; double x = m.WideX, y = m.WideY, now = Math.Max(x, y); if (now < 1e-9) { r.Rot[i] = last; was = 0; continue; } bool byX = x >= y; double angle = byX ? Math.Atan2(m.C, m.A) / Rad : Math.Atan2(-m.B, m.D) / Rad; bool mirrored = m.Det < 0;
                int sign = byX ? signX : signY; double keep = Near(angle + (sign < 0 ? 180 : 0), last, 360), flip = Near(keep + 180, last, 360);
                if (!begun ? mirrored && Math.Abs(flip - last) < Math.Abs(keep - last) : Math.Abs(keep - last) > 100 && Math.Min(was, now) < 0.3 * size && !before[i - 1]) { keep = flip; sign = -sign; } // through nothing to the other side
                begun = true; was = now; last = r.Rot[i] = keep; if (byX) { signX = sign; signY = mirrored ? -sign : sign; } else { signY = sign; signX = mirrored ? -sign : sign; } r.Sx[i] = signX * x; r.Sy[i] = signY * y;
            }
        }
    }
}
