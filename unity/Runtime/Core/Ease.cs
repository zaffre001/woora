// Easings: how a value gets from one key to the next, and playing the keys of a track several times.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Woora
{
    /// <summary>A way from 0 to 1, by the names that tween libraries use. Both ends are met exactly. It may go past them in between (Back, Elastic, bezier).</summary>
    public sealed class Easing
    {
        enum Way { In, Out, InOut }
        enum Family { Sine, Quad, Cubic, Quart, Quint, Expo, Circ, Back, Elastic, Bounce, Smooth, Linear, Step, Bezier }

        public readonly string Name;
        /// <summary>How Track reads it: 0 smooth, 1 linear, 2 step, 3 ask At.</summary>
        internal readonly byte Kind;
        readonly Family family; readonly Way way;
        readonly float a, b, c, d; // Back: overshoot. Elastic: amplitude, period, shift. bezier: x1, y1, x2, y2

        Easing(string name, Family f, Way w = Way.In, float a = 0, float b = 0, float c = 0, float d = 0)
        { Name = name; family = f; way = w; this.a = a; this.b = b; this.c = c; this.d = d; Kind = (byte)(f >= Family.Smooth && f <= Family.Step ? f - Family.Smooth : 3); }

        public static readonly Easing Smooth = new Easing("smooth", Family.Smooth), Linear = new Easing("linear", Family.Linear), Step = new Easing("step", Family.Step);
        static readonly Dictionary<string, Easing> all = All();
        static Dictionary<string, Easing> All()
        {
            var o = new Dictionary<string, Easing> { ["smooth"] = Smooth, ["linear"] = Linear, ["step"] = Step };
            for (var f = Family.Sine; f <= Family.Bounce; f++) for (var w = Way.In; w <= Way.InOut; w++)
                { string n = (w == Way.In ? "in" : w == Way.Out ? "out" : "inOut") + f; o[n] = f == Family.Back ? Back(n, w, Overshoot) : f == Family.Elastic ? Elastic(n, w, 1, Period(w)) : new Easing(n, f, w); }
            return o;
        }
        public static IEnumerable<string> Names => all.Keys;
        /// <summary>The easing of that name, or null.</summary>
        public static Easing Find(string name) => name != null && all.TryGetValue(name, out var e) ? e : null;
        internal static string Hint(string name) => name.EndsWith("ezier") ? "{ \"bezier\": [0.2, 0, 0, 1] }" : Woora.Names.Hint(name, Names) ?? "use smooth, linear, step, or in, out or inOut with " + string.Join(", ", Enumerable.Range(0, (int)Family.Bounce + 1).Select(f => (Family)f)) + ", as in outBack";

        // ---- with parameters ----

        const float Overshoot = 1.70158f; // goes 10% past
        static float Period(Way w) => w == Way.InOut ? 0.45f : 0.3f;
        static Easing Back(string n, Way w, float over) => new Easing(n, Family.Back, w, w == Way.InOut ? over * 1.525f : over);
        static Easing Elastic(string n, Way w, float size, float period) => new Easing(n, Family.Elastic, w, size, period, MathF.Asin(1 / size));

        /// <summary>A name, or { name: parameters }.</summary>
        internal static Easing Read(Node n, Easing otherwise)
        {
            if (!n.Exists) return otherwise;
            if (!n.IsObj) { string s = n.Str(); var e = Find(s); if (e == null && s != null) n.Error($"unknown ease \"{s}\"", Hint(s)); return e ?? otherwise; }
            var f = n.Fields().ToList(); n.Done(); if (f.Count != 1) { n.Error($"expected one ease with its parameters, got {f.Count}", "{ \"outBack\": { \"overshoot\": 3 } }"); return otherwise; }
            string name = f[0].Key; var p = f[0].Value;
            if (name == "bezier")
            {
                var q = p.Nums(4, "the curve [x1, y1, x2, y2], as in CSS"); if (q == null) { if (!p.Exists) p.Error("the curve [x1, y1, x2, y2] is required"); return otherwise; }
                if (q[0] < 0 || q[0] > 1 || q[2] < 0 || q[2] > 1) { p.Error("x1 and x2 must be in 0..1", "x is time and cannot turn back; y1 and y2 may be anything"); return otherwise; }
                return new Easing(name, Family.Bezier, Way.In, q[0], q[1], q[2], q[3]);
            }
            var known = Find(name); if (known == null) { p.Error($"unknown ease \"{name}\"", Hint(name)); return otherwise; }
            if (!p.IsObj) { p.Fields().Any(); if (p.Exists) return known; } // Fields says that it is no object
            if (known.family == Family.Back) known = Back(name, known.way, p["overshoot"].Num(Overshoot, 0, 100));
            else if (known.family == Family.Elastic) known = Elastic(name, known.way, p["amplitude"].Num(1, 1, 100), p["period"].Num(Period(known.way), 0.01f, 10));
            else { p.Error($"{name} has no parameters", $"write just \"{name}\""); return known; }
            p.Done(); return known;
        }

        /// <summary>The same way with time running backwards.</summary>
        internal Easing Reverse()
        {
            if (family == Family.Bezier) return new Easing(Name, family, way, 1 - c, 1 - d, 1 - a, 1 - b);
            return Kind < 3 || way == Way.InOut ? this : new Easing(Name, family, way == Way.In ? Way.Out : Way.In, a, b, c, d);
        }

        // ---- the curves ----

        /// <summary>How far along at u of the time. Both run from 0 to 1.</summary>
        public float At(float u)
        {
            if (!(u > 0)) return 0; if (u >= 1) return 1;
            switch (family)
            {
                case Family.Smooth: return u * u * (3 - 2 * u);
                case Family.Linear: return u;
                case Family.Step: return 0;
                case Family.Bezier: return Bezier(u);
            }
            return way == Way.In ? In(u) : way == Way.Out ? 1 - In(1 - u) : u < 0.5f ? In(2 * u) / 2 : 1 - In(2 - 2 * u) / 2;
        }
        float In(float u)
        {
            switch (family)
            {
                case Family.Sine: return 1 - MathF.Cos(u * MathF.PI / 2);
                case Family.Quad: return u * u;
                case Family.Cubic: return u * u * u;
                case Family.Quart: return u * u * u * u;
                case Family.Quint: return u * u * u * u * u;
                case Family.Expo: return Rise(u);
                case Family.Circ: return 1 - MathF.Sqrt(1 - u * u);
                case Family.Back: return u * u * ((a + 1) * u - a);
                case Family.Elastic: return a * Rise(u) * MathF.Sin(c - (1 - u) * 2 * MathF.PI / b);
                default: return 1 - Bounce(1 - u);
            }
        }
        /// <summary>The usual 2^(10u - 10) starts at 0.001 and would jump there; this starts at 0.</summary>
        static float Rise(float u) => (MathF.Pow(2, 10 * u) - 1) / 1023;
        static float Bounce(float u)
        {
            const float n = 7.5625f, w = 2.75f;
            if (u < 1 / w) return n * u * u;
            if (u < 2 / w) { u -= 1.5f / w; return n * u * u + 0.75f; }
            if (u < 2.5f / w) { u -= 2.25f / w; return n * u * u + 0.9375f; }
            u -= 2.625f / w; return n * u * u + 0.984375f;
        }
        /// <summary>Find where on the curve x is u, by Newton's steps kept inside a shrinking bracket; y there is the answer.</summary>
        float Bezier(float u)
        {
            float lo = 0, hi = 1, s = u;
            for (int i = 0; i < 40; i++)
            {
                float x = Cubic(a, c, s) - u; if (x == 0) break; if (x < 0) lo = s; else hi = s;
                float r = 1 - s, slope = 3 * r * r * a + 6 * r * s * (c - a) + 3 * s * s * (1 - c), next = s - x / slope;
                if (!(next > lo && next < hi)) next = (lo + hi) / 2; if (Math.Abs(next - s) < 1e-7f) break; s = next;
            }
            return Cubic(b, d, s);
        }
        static float Cubic(float p, float q, float s) { float r = 1 - s; return 3 * r * r * s * p + 3 * r * s * s * q + s * s * s; }
    }

    public sealed partial class Rig
    {
        /// <summary>repeat, yoyo and pause: write the plays out one after another, so that tangents and loops see plain keys.</summary>
        static void Repeat(List<float> T, List<float> V, List<Easing> E, Node track, Clip c)
        {
            Node again = track["repeat"], pause = track["pause"]; bool yoyo = track["yoyo"].Bool(false); int m = T.Count;
            float count = again.Num(yoyo ? 2 : 1, 1, 1000), wait = pause.Num(0, 0, c.Length); int plays = (int)count;
            if (plays != count) { again.Error($"repeat must be a whole number, got {count}", "it counts every play, also the first one and the way back"); return; }
            if (plays == 1) { if (yoyo) again.Error("yoyo needs at least 2 plays", "the way back counts as one"); else if (wait > 0) pause.Error("pause is the time between two plays", "add repeat or yoyo"); return; }
            var at = again.Exists ? again : track["yoyo"]; if (m < 2) { at.Error("one key cannot be repeated", "a play goes from the first key to the last"); return; }
            if (!yoyo && V[0] != V[m - 1]) { at.Error($"the value jumps between plays: the first key is {V[0]}, the last {V[m - 1]}", "end on the first value, or add \"yoyo\": true"); return; }
            double span = (double)T[m - 1] - T[0], end = T[0] + plays * span + (plays - 1) * (double)wait, near = Clip.Early + 1e-6 * c.Length;
            if (end > c.Length + near) { at.Error($"{plays} plays end at {end:0.###}s, but the clip ends at {c.Length}s", "a play goes from the first key to the last"); return; }

            float[] t = T.ToArray(), v = V.ToArray(); var e = E.ToArray(); var back = e.Select(x => x.Reverse()).ToArray(); T.Clear(); V.Clear(); E.Clear();
            for (int k = 0; k < plays; k++)
                for (int i = 0; i < m; i++)
                {
                    bool turned = yoyo && k % 2 == 1; int from = turned ? m - 1 - i : i; var leave = i < m - 1 ? turned ? back[from - 1] : e[i] : k < plays - 1 ? Easing.Linear : e[i]; // the pause goes from a value to the same one
                    if (i == 0 && k > 0 && wait == 0) { E[E.Count - 1] = leave; continue; } // this key is the last one of the play before
                    T.Add((float)(T0(k) + (turned ? (double)t[m - 1] - t[from] : (double)t[from] - t[0]))); V.Add(v[from]); E.Add(leave);
                }
            if (end > c.Length - near) T[T.Count - 1] = c.Length; // rounding must not open the loop
            double T0(int k) => t[0] + k * (span + wait);
        }
    }
}
