// Lip sync on synthesized voices and noise: a pulse train through formant resonators, syllables, and steady room noise.
using System;
using System.Linq;
using Woora.Vtuber;

namespace Woora.Tests
{
    static partial class Tests
    {
        static readonly double[] AhF = { 730, 1090, 2440 }, EeF = { 270, 2290, 3010 }, OoF = { 300, 870, 2240 };

        // a pulse train at f0 through resonators at the formants, scaled so that its highest sample is peak
        static float[] Vowel(int fs, double f0, double[] formants, double seconds, double peak)
        {
            var x = new double[(int)(seconds * fs)]; double phase = 0;
            for (int i = 0; i < x.Length; i++) { phase += f0 / fs; if (phase >= 1) { phase -= 1; x[i] = 1; } }
            for (int k = 0; k < formants.Length; k++)
            {
                double r = Math.Exp(-Math.PI * 80 * (k + 1) / fs), b = 2 * r * Math.Cos(2 * Math.PI * formants[k] / fs), c = -r * r, a = 1 - b - c, y1 = 0, y2 = 0; // unity gain at 0 Hz, bandwidth 80, 160, 240 Hz
                for (int i = 0; i < x.Length; i++) { double y = a * x[i] + b * y1 + c * y2; y2 = y1; y1 = y; x[i] = y; }
            }
            double top = x.Max(v => Math.Abs(v)); var o = new float[x.Length];
            for (int i = 0; i < x.Length; i++) o[i] = (float)(x[i] * peak / top);
            return o;
        }

        // the voice switched on for on seconds of every 1 / rate seconds, with 10 ms ramps so that it does not click
        static float[] Syllables(float[] v, int fs, double rate, double on)
        {
            double period = 1 / rate; var o = new float[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                double t = i / (double)fs % period, ramp = Math.Min(t, on - t) / 0.01;
                o[i] = t < on ? v[i] * (float)Math.Min(1, ramp) : 0;
            }
            return o;
        }

        // white noise at a level in dBFS, as RMS
        static float[] Noise(int count, double db, int seed)
        {
            var r = new Random(seed); double a = Math.Pow(10, db / 20) * Math.Sqrt(3); var o = new float[count]; // uniform noise: RMS is the peak over root three
            for (int i = 0; i < count; i++) o[i] = (float)(a * (2 * r.NextDouble() - 1));
            return o;
        }

        static float[] Silence(int fs, double seconds) => new float[(int)(seconds * fs)];
        static float[] Join(params float[][] parts) => parts.SelectMany(p => p).ToArray();
        static float[] Mix(float[] a, float[] b) => a.Zip(b, (p, q) => p + q).ToArray();
        static float[] Quieter(float[] a, double db) => a.Select(v => (float)(v * Math.Pow(10, db / 20))).ToArray();
        static bool Throws<T>(Action a) where T : Exception { try { a(); } catch (T) { return true; } return false; }

        // feeds the signal to a listener in blocks of this many frames, and gives Open and Form after each block
        static (float[] open, float[] form) Listen(LipSync ls, float[] x, int block = 160, int channels = 1)
        {
            int step = block * channels, blocks = (x.Length + step - 1) / step; var o = new float[blocks]; var f = new float[blocks];
            for (int k = 0, i = 0; i < x.Length; k++, i += step)
            {
                int len = Math.Min(step, x.Length - i); var b = new float[len]; Array.Copy(x, i, b, 0, len);
                ls.Add(b, len, channels); o[k] = ls.Open; f[k] = ls.Form;
            }
            return (o, f);
        }

        static float Mean(float[] a, int from) => (float)a.Skip(from).Average();

        // the five vowels of a mouth: 1 for a man's, about 1.17 for a woman's, whose throat is shorter
        static readonly double[][] Five = { AhF, EeF, OoF, new double[] { 530, 1840, 2480 }, new double[] { 500, 800, 2500 } };
        static float[] Say(int fs, double f0, int vowel, double mouth, double seconds, double peak = 0.4) => Vowel(fs, f0, Five[vowel].Select(v => v * mouth).ToArray(), seconds, peak);

        static void VoiceTests()
        {
            foreach (var (who, f0, mouth) in new[] { ("a man", 120.0, 1.0), ("a woman", 210.0, 1.17) })
            {
                var ls = new LipSync(48000); Ok("nothing is learned before Learn", ls.Learned == 0 && ls.Voice == null);
                for (int v = 0; v < 5; v++) { ls.Learn(v); var x = Join(Silence(48000, 0.3), Mix(Say(48000, f0, v, mouth, 1.2), Noise(57600, -60, v))); ls.Add(x, x.Length); Ok($"{who}: {Voice.Vowels[v]} is learned in 1.2 s", ls.Learned == 1, $"{ls.Learned}"); }
                var voice = ls.Finish(); Ok($"{who}: the vowels are told apart", voice.Told.Min() > 0.95f, string.Join(" ", voice.Told)); Ok("the learned voice is used at once", ls.Voice == voice);
                var read = Voice.Load(voice.ToString()); Ok("a voice reads back", read.Ok && read.ToString() == voice.ToString(), string.Join(" | ", read.Issues));
                foreach (int fs in new[] { 16000, 44100, 48000 }) // with another pitch, loudness and sample rate than it was learned with
                {
                    var open = new float[5]; var form = new float[5];
                    for (int v = 0; v < 5; v++) { var r = Listen(new LipSync(fs) { Voice = read }, Join(Silence(fs, 0.3), Mix(Say(fs, f0 * 1.12, v, mouth, 1, 0.15), Noise(fs, -60, 9))), fs / 100); open[v] = Mean(r.open, r.open.Length - 40); form[v] = Mean(r.form, r.form.Length - 40); }
                    string all = string.Join("  ", Enumerable.Range(0, 5).Select(v => $"{Voice.Vowels[v]} {open[v]:0.00} {form[v]:0.00}"));
                    Ok($"{who} at {fs} Hz: a is wide open", open[0] > 0.8f && Math.Abs(form[0]) < 0.2f, all); Ok($"{who} at {fs} Hz: i is wide and nearly shut", form[1] > 0.75f && open[1] < 0.55f, all); Ok($"{who} at {fs} Hz: u is round and nearly shut", form[2] < -0.7f && open[2] < 0.5f, all);
                    Ok($"{who} at {fs} Hz: e is between a and i", form[3] > 0.35f && form[3] < 0.85f && open[3] > open[1], all); Ok($"{who} at {fs} Hz: o is round, and more open than u", form[4] < -0.4f && open[4] > open[2] + 0.1f, all);
                }
            }
            // what can go wrong
            var part = new LipSync(16000); part.Learn(0); var some = Join(Silence(16000, 0.3), Say(16000, 120, 0, 1, 1.2)); part.Add(some, some.Length); string said = null; try { part.Finish(); } catch (InvalidOperationException e) { said = e.Message; }
            Ok("vowels that were not heard are named", said != null && said.EndsWith("i, u, e, o"), said ?? "no exception"); Ok("a vowel that is none is refused", Throws<ArgumentException>(() => part.Learn(5)));
            part.Learn(1); part.Add(Silence(16000, 2), 32000); Ok("silence teaches nothing", part.Learned == 0);
            var same = new LipSync(16000); for (int v = 0; v < 5; v++) { same.Learn(v); var x = Join(Silence(16000, 0.3), Mix(Say(16000, 120, v == 4 ? 2 : v, 1, 1.5), Noise(24000, -45, v))); same.Add(x, x.Length); } var alike = same.Finish();
            Ok("two vowels said alike are noticed", Math.Min(alike.Told[2], alike.Told[4]) < 0.9f && alike.Told[0] > 0.95f, string.Join(" ", alike.Told));
            foreach (var (bad, about) in new[] { ("{}", "wooraVoice"), ("{\"wooraVoice\":1,\"a\":[1,2]}", "expected 10 numbers"), ("{\"wooraVoice\":1,\"x\":1}", "unknown key") }) { var v = Voice.Load(bad); Ok($"a wrong voice file names its mistake: {about}", !v.Ok && v.Issues.Any(i => i.ToString().Contains(about)), string.Join(" | ", v.Issues)); Ok("and is not taken", Throws<ArgumentException>(() => part.Voice = v)); }
        }

        static partial void LipSyncTests()
        {
            VoiceTests();
            const int fs = 16000;

            // the sample rates it takes
            Ok("a rate below 8000 is refused", Throws<ArgumentException>(() => new LipSync(7999)));
            Ok("a rate above 96000 is refused", Throws<ArgumentException>(() => new LipSync(96001)));
            new LipSync(8000); new LipSync(96000);

            // digital silence and steady noise give no mouth
            var (o, f) = Listen(new LipSync(fs), Silence(fs, 2));
            Ok("silence gives Open 0 and Form 0", o.All(v => v == 0) && f.All(v => v == 0));
            (o, f) = Listen(new LipSync(fs), Noise(4 * fs, -50, 1));
            Ok("steady noise at -50 dBFS settles to Open 0", o.Skip(o.Length - 100).Max() < 0.05f, $"last second up to {o.Skip(o.Length - 100).Max()}");

            // the vowel "a" opens within 100 ms of its onset, and shuts within 300 ms of its end
            (o, f) = Listen(new LipSync(fs), Join(Silence(fs, 0.3), Vowel(fs, 120, AhF, 1, 0.5), Silence(fs, 0.5)));
            int first = Array.FindIndex(o, v => v > 0.5f); double onset = (first + 1) * 160.0 / fs - 0.3;
            Ok("a opens above 0.5 within 100 ms", first >= 0 && onset <= 0.1, $"at {onset * 1000:0} ms");
            int shut = Array.FindIndex(o, 100, v => v < 0.1f); double after = (shut + 1) * 160.0 / fs - 1.3;
            Ok("a shuts below 0.1 within 300 ms after the voice stops", shut >= 0 && after <= 0.3, $"after {after * 1000:0} ms");

            // a long note does not become room noise
            (o, f) = Listen(new LipSync(fs), Join(Silence(fs, 0.3), Mix(Vowel(fs, 220, AhF, 6, 0.3), Noise(6 * fs, -55, 6))));
            Ok("a note held for 6 s stays open", o.Skip(50).Min() > 0.5f, $"down to {o.Skip(50).Min()}");

            // Form: "ee" above "ah" above "oo", for both pitches, and "ah" near 0
            foreach (int pitch in new[] { 120, 220 })
            {
                float fi = Mean(Listen(new LipSync(fs), Vowel(fs, pitch, EeF, 1, 0.5)).form, 60), fa = Mean(Listen(new LipSync(fs), Vowel(fs, pitch, AhF, 1, 0.5)).form, 60), fu = Mean(Listen(new LipSync(fs), Vowel(fs, pitch, OoF, 1, 0.5)).form, 60);
                Ok($"ee above 0.3 at {pitch} Hz", fi > 0.3f, $"{fi}");
                Ok($"oo below -0.3 at {pitch} Hz", fu < -0.3f, $"{fu}");
                Ok($"ee clearly above ah at {pitch} Hz", fi - fa > 0.15f, $"{fi} vs {fa}");
                Ok($"ah clearly above oo at {pitch} Hz", fa - fu > 0.15f, $"{fa} vs {fu}");
                Ok($"ah near 0 at {pitch} Hz", Math.Abs(fa) < 0.25f, $"{fa}");
            }

            // Form drifts to 0 while the mouth is shut
            (o, f) = Listen(new LipSync(fs), Join(Vowel(fs, 120, EeF, 1, 0.5), Silence(fs, 1)));
            Ok("form drifts to 0 when shut", Math.Abs(f.Last()) < 0.02f, $"{f.Last()}");

            // a quiet microphone, 20 dB down, opens as far as a loud one after 3 s of syllables
            var speech = Syllables(Vowel(fs, 120, AhF, 3, 0.3), fs, 4, 0.15);
            var loud = Mix(speech, Noise(speech.Length, -55, 2)); var quiet = Mix(Quieter(speech, -20), Noise(speech.Length, -60, 5)); // a mic 20 dB down: its voice is 20 dB down, its own hiss is not
            var lo = Listen(new LipSync(fs), loud).open; var qu = Listen(new LipSync(fs), quiet).open;
            float lm = Mean(lo, lo.Length - 100), qm = Mean(qu, qu.Length - 100);
            Ok("a microphone 20 dB quieter gives the same Open", Math.Abs(lm - qm) < 0.25f, $"loud {lm}, quiet {qm}");

            // the block size does not matter: blocks of 1, 160 and 4800 frames agree at every 4800th frame
            var mix = Join(Syllables(Vowel(fs, 220, EeF, 2, 0.4), fs, 4, 0.15), Noise(2 * fs, -60, 3));
            var b1 = Listen(new LipSync(fs), mix, 1); var b160 = Listen(new LipSync(fs), mix, 160); var b4800 = Listen(new LipSync(fs), mix, 4800);
            bool same = true;
            for (int j = 1; j * 4800 <= mix.Length; j++)
                same &= b1.open[4800 * j - 1] == b4800.open[j - 1] && b160.open[30 * j - 1] == b4800.open[j - 1] && b1.form[4800 * j - 1] == b4800.form[j - 1] && b160.form[30 * j - 1] == b4800.form[j - 1];
            Ok("blocks of 1, 160 and 4800 give the same numbers", same);

            // the sample rate does not matter
            float[] Lead(int rate) => Join(Syllables(Vowel(rate, 120, EeF, 2, 0.3), rate, 4, 0.15), Noise(2 * rate, -55, 4));
            var r16 = Listen(new LipSync(16000), Lead(16000)); var r44 = Listen(new LipSync(44100), Lead(44100)); var r48 = Listen(new LipSync(48000), Lead(48000));
            foreach (var (name, r) in new[] { ("44100", r44), ("48000", r48) })
            {
                float a = Mean(r16.open, r16.open.Length - 100), b = Mean(r.open, r.open.Length - 100), c = Mean(r16.form, r16.form.Length - 100), d = Mean(r.form, r.form.Length - 100);
                Ok($"{name} Hz agrees with 16000 Hz", Math.Abs(a - b) < 0.2f && Math.Abs(c - d) < 0.2f, $"open {a} vs {b}, form {c} vs {d}");
            }

            // stereo of the same signal is the same as mono
            var st = new float[2 * speech.Length]; for (int i = 0; i < speech.Length; i++) st[2 * i] = st[2 * i + 1] = speech[i];
            var mono = Listen(new LipSync(fs), speech); var stereo = Listen(new LipSync(fs), st, 160, 2);
            Ok("stereo of one signal equals mono", mono.open.Zip(stereo.open, (p, q) => Math.Abs(p - q)).Max() < 1e-6f && mono.form.Zip(stereo.form, (p, q) => Math.Abs(p - q)).Max() < 1e-6f);

            // bad numbers in the samples do no harm
            var bad = Vowel(fs, 120, AhF, 1, 0.5); bad[100] = float.NaN; bad[200] = float.PositiveInfinity; bad[300] = float.NegativeInfinity;
            (o, f) = Listen(new LipSync(fs), bad);
            Ok("NaN and infinity give finite numbers", o.All(v => !float.IsNaN(v) && v >= 0 && v <= 1) && f.All(v => !float.IsNaN(v) && v >= -1 && v <= 1));
            Ok("and the voice after them still opens", o.Max() > 0.5f);

            // syllables at 4 a second: each gap between two syllables dips below half of the peaks either side of it
            (o, _) = Listen(new LipSync(fs), Syllables(Vowel(fs, 120, AhF, 2.5, 0.3), fs, 4, 0.15));
            int good = 0, gaps = 0;
            for (int s = 1; s < 9; s++)
            {
                int on = s * 25, off = on + 15; // 10 ms windows: a syllable is 15 of them, then 10 of silence
                float prev = o.Skip(on - 25).Take(15).Max(), next = o.Skip(on).Take(15).Max(), dip = o.Skip(off).Take(10).Min();
                gaps++; if (dip < 0.5f * Math.Min(prev, next)) good++;
            }
            Ok("syllables at 4 a second show as separate openings", good == gaps, $"{good} of {gaps} gaps dip");
        }
    }
}
