// How the vowels of one person sound through one microphone, so that LipSync can tell them apart. Numbers only: no sound can be made from them again.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Woora.Vtuber
{
    /// <summary>{ "wooraVoice": 1, "a": [...], "i": [...], "u": [...], "e": [...], "o": [...], "spread": [...] }. Made by LipSync.Learn and Finish, and given to LipSync.Voice.</summary>
    public sealed class Voice
    {
        /// <summary>The vowels, as in "ah", "ee", "oo", "eh" and "oh", in the order in which they are numbered.</summary>
        public static readonly string[] Vowels = { "a", "i", "u", "e", "o" };
        // how the mouth stands for each of them: how far open at full loudness, and from round (-1) to wide (1)
        internal static readonly double[] Wide = { 1, 0.4, 0.35, 0.65, 0.7 }, Form = { 0, 1, -1, 0.6, -0.65 };
        const double Doubt = 0.12;                           // a sung vowel is steadier than one in a word, so this share of how far the vowels are apart counts as spread too

        public readonly List<Issue> Issues = new List<Issue>(); public bool Ok => !Issues.Any(i => i.Level == "error");
        /// <summary>For each vowel, the share of what was learned that is told from the other vowels: 1 is well, near 0.5 two of them sound alike. Not kept in the file, and 1 after Load.</summary>
        public readonly float[] Told = { 1, 1, 1, 1, 1 };
        double[][] middle; double[] spread;

        /// <summary>Reads the text that ToString gave.</summary>
        public static Voice Load(string json)
        {
            var v = new Voice(); object doc; try { doc = Json.Parse(json); } catch (FormatException e) { v.Issues.Add(new Issue { Level = "error", Path = "", Message = e.Message }); return v; }
            var n = new Node(doc, "", v.Issues); if (n["wooraVoice"].Num(0) != 1) n["wooraVoice"].Error("a voice begins with \"wooraVoice\": 1"); var _ = n["notes"];
            double[] Read(string name)
            {
                var all = n[name].Items(); if (all.Count != Timbre.Size) { n[name].Error($"expected {Timbre.Size} numbers, got {all.Count}"); return new double[Timbre.Size]; }
                return all.Select(x => (double)x.Num(0, name == "spread" ? 1e-4f : -1000, 1000)).ToArray();
            }
            v.middle = Vowels.Select(Read).ToArray(); v.spread = Read("spread"); n.Done(); return v;
        }

        /// <summary>From what was heard of each vowel.</summary>
        internal Voice(List<double[]>[] heard)
        {
            middle = heard.Select(h => Enumerable.Range(0, Timbre.Size).Select(d => { var s = h.Select(x => x[d]).OrderBy(x => x).ToArray(); return s[s.Length / 2]; }).ToArray()).ToArray(); // the median: a cough does not shift it
            spread = new double[Timbre.Size];
            for (int d = 0; d < spread.Length; d++)
            {
                double mean = middle.Average(m => m[d]), apart = middle.Average(m => (m[d] - mean) * (m[d] - mean)), within = 0;
                for (int k = 0; k < heard.Length; k++) within += heard[k].Average(x => (x[d] - middle[k][d]) * (x[d] - middle[k][d])) / heard.Length;
                spread[d] = Math.Max(1e-3, within + Doubt * apart);
            }
            var p = new double[Vowels.Length]; for (int k = 0; k < heard.Length; k++) Told[k] = heard[k].Count(x => { Tell(x, p); return Array.IndexOf(p, p.Max()) == k; }) / (float)heard[k].Count;
        }
        Voice() { }

        /// <summary>How likely each vowel is, all together 1. Gives how far the sound is from the nearest of them: up to about 7 it is nearly always told rightly, above 30 it is mostly a consonant.</summary>
        internal double Tell(double[] x, double[] p)
        {
            double best = double.MaxValue, sum = 0;
            for (int k = 0; k < p.Length; k++) { double s = 0; for (int d = 0; d < x.Length; d++) { double g = x[d] - middle[k][d]; s += g * g / spread[d]; } p[k] = s / 2; best = Math.Min(best, p[k]); }
            for (int k = 0; k < p.Length; k++) sum += p[k] = Math.Exp(best - p[k]); for (int k = 0; k < p.Length; k++) p[k] /= sum; return best;
        }

        /// <summary>The text of a file, for Load.</summary>
        public override string ToString()
        {
            string Row(double[] v) => "[" + string.Join(", ", v.Select(x => Math.Round(x, 4).ToString(CultureInfo.InvariantCulture))) + "]"; var s = new StringBuilder("{ \"wooraVoice\": 1");
            for (int k = 0; k < Vowels.Length; k++) s.Append(",\n  \"").Append(Vowels[k]).Append("\": ").Append(Row(middle[k])); return s.Append(",\n  \"spread\": ").Append(Row(spread)).Append(" }\n").ToString();
        }
    }

    /// <summary>The colour of a sound, whatever its loudness and pitch: the first cepstral numbers of its bands from 100 to 3800 Hz. The same at every sample rate.</summary>
    sealed class Timbre
    {
        public const int Size = 10; const int Bands = 20; const double Low = 100, High = 3800, Length = 0.032, Faint = 1e-4; // seconds it listens back, and how much weaker than the strongest band still counts: -40 dB
        readonly int every, n; readonly double[] past, shape, re, im, bands = new double[Bands]; readonly double[][] weight; readonly int[] from; readonly double[,] wave; readonly LipSync.Biquad one, two; int skip, at;

        public Timbre(double fs)
        {
            every = Math.Max(1, (int)(fs / 10000)); double rate = fs / every; n = (int)(Length * rate); int size = 256; while (size < n) size *= 2; // fewer samples say the same up to 3800 Hz, for a fraction of the work
            one = LipSync.Biquad.LowPass(Math.Min(4200, 0.45 * fs), fs, 0.541); two = LipSync.Biquad.LowPass(Math.Min(4200, 0.45 * fs), fs, 1.307); // together a Butterworth filter of the fourth order
            past = new double[n]; re = new double[size]; im = new double[size]; shape = new double[n]; for (int i = 0; i < n; i++) shape[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * (i + 0.5) / n);
            double Mel(double hz) => 2595 * Math.Log10(1 + hz / 700); double Hz(double mel) => 700 * (Math.Pow(10, mel / 2595) - 1);
            weight = new double[Bands][]; from = new int[Bands]; double lo = Mel(Low), step = (Mel(Math.Min(High, 0.475 * rate)) - lo) / (Bands + 1);
            for (int b = 0; b < Bands; b++)
            {
                double l = Hz(lo + b * step), m = Hz(lo + (b + 1) * step), h = Hz(lo + (b + 2) * step), hz = rate / size; from[b] = (int)Math.Floor(l / hz) + 1; int to = Math.Max(from[b], (int)Math.Ceiling(h / hz) - 1);
                weight[b] = new double[to - from[b] + 1]; double sum = 0; for (int i = 0; i < weight[b].Length; i++) { double f = (from[b] + i) * hz; sum += weight[b][i] = Math.Max(1e-3, f < m ? (f - l) / (m - l) : (h - f) / (h - m)); }
                for (int i = 0; i < weight[b].Length; i++) weight[b][i] /= sum;
            }
            wave = new double[Size, Bands]; for (int c = 0; c < Size; c++) for (int b = 0; b < Bands; b++) wave[c, b] = Math.Cos(Math.PI * (c + 1) * (b + 0.5) / Bands) * Math.Sqrt(2.0 / Bands);
        }

        public void Next(double x) { double y = two.Next(one.Next(x)); if (++skip < every) return; skip = 0; past[at] = y; at = (at + 1) % n; }

        /// <summary>The colour of the last 32 ms.</summary>
        public void Read(double[] into)
        {
            Array.Clear(re, 0, re.Length); Array.Clear(im, 0, im.Length); for (int i = 0; i < n; i++) re[i] = past[(at + i) % n] * shape[i]; Fourier(re, im); double most = 1e-30;
            for (int b = 0; b < Bands; b++) { double s = 0; for (int i = 0; i < weight[b].Length; i++) { int k = from[b] + i; s += weight[b][i] * (re[k] * re[k] + im[k] * im[k]); } bands[b] = s; most = Math.Max(most, s); }
            for (int b = 0; b < Bands; b++) bands[b] = Math.Log(bands[b] + Faint * most);
            for (int c = 0; c < Size; c++) { double s = 0; for (int b = 0; b < Bands; b++) s += wave[c, b] * bands[b]; into[c] = s; } // the sum of all bands, which is the loudness, is left out
        }

        static void Fourier(double[] re, double[] im)
        {
            int n = re.Length;
            for (int i = 1, j = 0; i < n; i++) { int bit = n >> 1; for (; (j & bit) != 0; bit >>= 1) j ^= bit; j ^= bit; if (i < j) { double t = re[i]; re[i] = re[j]; re[j] = t; t = im[i]; im[i] = im[j]; im[j] = t; } }
            for (int len = 2; len <= n; len *= 2)
            {
                double a = -2 * Math.PI / len, wr = Math.Cos(a), wi = Math.Sin(a); int half = len / 2;
                for (int i = 0; i < n; i += len)
                {
                    double cr = 1, ci = 0;
                    for (int k = i; k < i + half; k++)
                    {
                        double xr = re[k + half] * cr - im[k + half] * ci, xi = re[k + half] * ci + im[k + half] * cr; re[k + half] = re[k] - xr; im[k + half] = im[k] - xi; re[k] += xr; im[k] += xi;
                        double t = cr * wr - ci * wi; ci = cr * wi + ci * wr; cr = t;
                    }
                }
            }
        }
    }
}
