// Masses of hair or cloth: chains that move as one body, described by words, by numbers, or by both.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Woora
{
    public sealed class Mass
    {
        /// <summary>The shapes a mass swings in: the whole length to one side, an S, and a ripple.</summary>
        internal const int Shapes = 3;
        /// <summary>How much of each shape makes every link but the root turn alike.</summary>
        internal static float Even(int k) => 4 / (MathF.PI * (2 * k + 1));
        public string Name; public int Index;
        public readonly List<Chain> Chains = new List<Chain>();
        /// <summary>Freq in Hz, Reach and Wind in radians, Length the chains' mean length. The others are shares.</summary>
        public float Freq, Damping, Swing, Hang, Together, Open, Reach, Wind, Air, Length;
        /// <summary>Ellipses x, y, rx, ry on the parent that the chains do not come over further than they are drawn.</summary>
        public readonly List<float[]> Avoid = new List<float[]>();

        // By strand: one for each chain, and last the whole mass as if it were one chain
        internal float[] Dx, Dy, Tempo;        // the way it is drawn from root to tip, and how much faster than Freq it swings
        internal float[] Side;                 // by chain, from -1 to 1: where it lies across the mass
        internal float[][] Shape;              // by chain, then link and shape: how much of the shape's angle the link has
    }

    public sealed partial class Rig
    {
        public readonly List<Mass> Hair = new List<Mass>();
        static readonly string[] Feels = { "long", "short", "heavy", "light", "silky", "stiff", "bouncy", "calm", "tight", "loose", "cloth" };
        readonly Dictionary<Chain, Node> given = new Dictionary<Chain, Node>(); // the spring of each chain as it is written

        void ReadHair(Node all)
        {
            foreach (var f in all.Fields())
            {
                var n = f.Value; var m = new Mass { Name = f.Key };
                foreach (var c in n["chains"].Items())
                {
                    string name = c.Str(); var ch = Chains.Find(x => x.Name == name);
                    if (ch == null) { c.Error($"no chain named \"{name}\"", Names.Hint(name ?? "", Chains.Select(x => x.Name))); continue; }
                    if (m.Chains.Contains(ch) || ch.Mass != null) { c.Error($"\"{name}\" is already in {(ch.Mass == null ? "this mass" : $"\"{ch.Mass.Name}\"")}"); continue; }
                    if (m.Chains.Count > 0 && Bones[ch.First].Parent != Bones[m.Chains[0].First].Parent) { c.Error($"\"{name}\" hangs from \"{Bones[Bones[ch.First].Parent].Name}\", the others from \"{Bones[Bones[m.Chains[0].First].Parent].Name}\"", "the chains of one mass have one parent"); continue; }
                    m.Chains.Add(ch);
                    var unused = new[] { "freq", "soft", "damping", "hang", "swing", "wind", "limit", "root" }.Where(k => given[ch][k].Exists).ToArray();
                    if (unused.Length > 0) given[ch].Warn($"{string.Join(", ", unused)} {(unused.Length == 1 ? "is" : "are")} not used: the mass \"{f.Key}\" moves this chain", "a chain in a mass keeps only gravity and stretch of its spring");
                }
                ReadFeel(n, m); n.Done();
                if (m.Chains.Count == 0) { if (!n["chains"].Items().Any()) n["chains"].Error("at least one chain is required"); continue; }
                foreach (var c in m.Chains) c.Mass = m;
                m.Chains.Sort((a, b) => a.First - b.First); m.Index = Hair.Count; Hair.Add(m); Shape(m);
            }
            all.Done();
        }

        /// <summary>The words give every number, and a number that is written beside them wins.</summary>
        void ReadFeel(Node n, Mass m)
        {
            // A pendulum swings slower the longer it is. Measured in lengths of the parent, so that the size of the picture does not matter
            float length = m.Length = m.Chains.Count == 0 ? 1 : m.Chains.Average(c => c.Length), heads = m.Chains.Count == 0 ? 1 : length / Bones[Bones[m.Chains[0].First].Parent].Length;
            float freq = 1.35f / MathF.Sqrt(Math.Max(0.1f, heads)), damping = 0.3f, swing = 0.85f, hang = Math.Min(0.85f, 0.35f + 0.25f * heads), together = 0.75f, open = 0.3f, reach = 50, wind = 8, air = 1;
            var words = (n["feel"].Str("") ?? "").Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var w in words) if (!Feels.Contains(w)) n["feel"].Error($"unknown word \"{w}\"", Names.Hint(w, Feels) ?? "words: " + string.Join(", ", Feels));
            foreach (var w in Feels.Where(words.Contains)) // always in this order, so that theirs does not matter
                switch (w)
                {
                    case "long": freq *= 0.85f; break;
                    case "short": freq *= 1.2f; reach *= 0.7f; break;
                    case "heavy": freq *= 0.9f; swing *= 0.8f; damping += 0.06f; wind *= 0.6f; open *= 0.6f; hang = Math.Min(0.95f, hang + 0.1f); break;
                    case "light": swing *= 1.15f; wind *= 1.7f; air *= 1.5f; open *= 1.5f; break;
                    case "silky": damping -= 0.06f; together += 0.13f; break;
                    case "stiff": freq *= 1.5f; swing *= 0.6f; hang *= 0.3f; reach *= 0.5f; open *= 0.5f; break;
                    case "bouncy": freq *= 1.15f; damping *= 0.55f; open *= 1.4f; break;
                    case "calm": damping += 0.2f; swing *= 0.8f; break;
                    case "tight": together += 0.2f; open *= 0.4f; break;
                    case "loose": together -= 0.3f; open *= 1.3f; break;
                    case "cloth": together += 0.15f; damping += 0.08f; air *= 1.6f; open *= 1.6f; break;
                }
            float Clamp(float v, float lo, float hi) => Math.Min(hi, Math.Max(lo, v)); const float Rad = MathF.PI / 180;
            m.Freq = n["freq"].Num(Clamp(freq, 0.05f, 12), 0.05f, 12); m.Damping = n["damping"].Num(Math.Max(0.02f, damping), 0, 3); m.Swing = n["swing"].Num(swing, 0, 20); m.Hang = n["hang"].Num(hang, 0, 1);
            m.Together = n["together"].Num(Clamp(together, 0, 1), 0, 1); m.Open = n["open"].Num(Math.Min(4, open), 0, 4); m.Reach = n["reach"].Num(reach, 1, 80) * Rad; m.Wind = n["wind"].Num(Math.Min(90, wind), -90, 90) * Rad; m.Air = n["air"].Num(Math.Min(4, air), 0, 4);
            foreach (var e in n["avoid"].Items()) { var q = e.Nums(4, "an ellipse [x, y, rx, ry]"); if (q == null) continue; if (q[2] <= 0 || q[3] <= 0) e.Error("the radii must be positive"); else m.Avoid.Add(q); }
        }

        void Shape(Mass m)
        {
            int n = m.Chains.Count, links = 0; foreach (var c in m.Chains) { c.After = links; links += c.Count; }
            m.Dx = new float[n + 1]; m.Dy = new float[n + 1]; m.Tempo = new float[n + 1]; m.Side = new float[n];
            for (int c = 0; c < n; c++)
            {
                var ch = m.Chains[c]; var a = Bones[ch.First]; var b = Bones[ch.First + ch.Count - 1]; float x = b.TipX - a.X, y = b.TipY - a.Y, l = Math.Max(1e-3f, MathF.Sqrt(x * x + y * y));
                m.Dx[c] = x / l; m.Dy[c] = y / l; m.Dx[n] += m.Dx[c] / n; m.Dy[n] += m.Dy[c] / n;
                // neighbours differ a little, so that they drift apart and come together again
                m.Tempo[c] = MathF.Sqrt(m.Length / ch.Length) * (1 + 0.07f * ((c & 1) == 0 ? -1 : 1) * (1 + 0.3f * (c % 5)));
            }
            float all = MathF.Sqrt(Sq(m.Dx[n]) + Sq(m.Dy[n])); if (all < 0.1f) { m.Dx[n] = 0; m.Dy[n] = 1; } else { m.Dx[n] /= all; m.Dy[n] /= all; } // a star of chains has no way of its own
            m.Tempo[n] = 1;
            for (int c = 0; c < n; c++) { var p = m.Chains[c].PointAt(m.Chains[c].Length / 2); m.Side[c] = p[0] * m.Dy[n] - p[1] * m.Dx[n]; }
            float mid = m.Side.Average(), wide = Math.Max(1, m.Side.Max(s => Math.Abs(s - mid))); for (int c = 0; c < n; c++) m.Side[c] = (m.Side[c] - mid) / wide;
            m.Shape = new float[n][];
            for (int c = 0; c < n; c++)
            {
                var ch = m.Chains[c]; var s = m.Shape[c] = new float[ch.Count * Mass.Shapes];
                for (int i = 0; i < ch.Count; i++)
                {
                    var b = Bones[ch.First + i]; b.Lags = 0;
                    for (int k = 0; k < Mass.Shapes; k++) { s[i * Mass.Shapes + k] = MathF.Sin((2 * k + 1) * MathF.PI / 2 * (i + 0.5f) / ch.Count); b.Lags += s[i * Mass.Shapes + k] * Mass.Even(k); }
                }
            }
        }
    }
}
