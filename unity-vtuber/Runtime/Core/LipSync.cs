using System;
using System.Collections.Generic;
using System.Linq;

namespace Woora.Vtuber
{
    /// <summary>Listens to a voice and says how the mouth stands.</summary>
    public sealed class LipSync
    {
        // Every number is judged per 10 ms window, so that how the samples are cut into blocks cannot matter.
        const double Window = 0.010;
        const double Quiet = -65;                            // dB: the noise floor is never taken lower, so that the hiss of a good microphone opens nothing
        const double GateOpen = 6, GateShut = 3;             // dB above the noise floor: opens above the first, shuts below the second, so a level on the edge does not flutter
        const double Span = 10;                              // dB: the loud level is never taken nearer the floor than this, so a whisper is not scaled up to full
        const double FloorDown = 0.1, FloorUp = 4;           // seconds, and dB per second: the floor falls at once and rises slowly, so that a long note does not become the floor
        const double Deep = 24;                              // dB: this far below the loud level the mouth is shut, so that it shuts between syllables and not only in silence
        const double LoudFall = 8;                           // dB per second: the loud level falls back this fast, so a quieter speaker is scaled up within a couple of seconds
        const double Attack = 0.03, Release = 0.09, Shape = 0.1; // seconds: how fast Open rises, falls, and how fast Form follows a loud sound. A soft one moves it less, as it says little about the mouth
        const double Ah = -10.6, Per = 4;                      // dB: the band ratio that means "ah" (0), and how many dB make a full step to "ee" (1) or "oo" (-1). Measured on the synthetic vowels of the tests

        readonly int n; readonly double dt, aDown, aAttack, aRelease, aShape;
        readonly Band speech, first, second;                 // the speech band, and the bands around the first and second formant
        const double Known = 10, Sharp = 2;                  // a sound this far from all vowels moves the mouth half as much as a clear one, as it is a consonant. And how much faster a vowel that is told shapes the mouth than a guessed one
        const int Enough = 80, Onset = 10;                   // windows: how much of a vowel is learned, and how much of its beginning is left out
        readonly Timbre timbre; readonly double[] colour = new double[Timbre.Size], likely = new double[Voice.Vowels.Length]; readonly List<double[]>[] heard = new List<double[]>[Voice.Vowels.Length];
        Voice voice; int learning = -1, steady; double wide = 1;
        int count, channelsSeen; double acc, sumSpeech, sumFirst, sumSecond;
        double floor = Quiet, loud = Quiet, open, form; bool gate;

        /// <summary>0 shut to 1 wide open.</summary>
        public float Open { get; private set; }
        /// <summary>-1 round as in "oo" to 1 wide as in "ee".</summary>
        public float Form { get; private set; }

        /// <summary>How the vowels of the one who speaks sound. With it the five vowels are told apart; without it, as at the start, only round from wide, by a rule that has to fit everybody.</summary>
        public Voice Voice { get => voice; set { if (value != null && !value.Ok) throw new ArgumentException("the voice has errors:\n" + string.Join("\n", value.Issues)); voice = value; wide = 1; } }

        /// <summary>From now on what is heard is this vowel, by its number in Voice.Vowels, until Learned is 1. What was learned of it before is forgotten. -1: learn no more.</summary>
        public void Learn(int vowel)
        {
            if (vowel < -1 || vowel >= heard.Length) throw new ArgumentException($"vowels are numbered 0 to {heard.Length - 1}, not {vowel}", nameof(vowel));
            learning = vowel; steady = 0; if (vowel >= 0) heard[vowel] = new List<double[]>();
        }
        /// <summary>How much of the vowel that is being learned has been heard, 0 to 1.</summary>
        public float Learned => learning < 0 ? 0 : Math.Min(1, heard[learning].Count / (float)Enough);
        /// <summary>Ends the learning and gives the voice, which is also used from now on. Throws when a vowel has not been heard long enough.</summary>
        public Voice Finish()
        {
            learning = -1; var missing = Voice.Vowels.Where((v, i) => heard[i] == null || heard[i].Count < Enough).ToArray();
            if (missing.Length > 0) throw new InvalidOperationException("not heard long enough: " + string.Join(", ", missing)); return Voice = new Voice(heard);
        }

        public LipSync(int sampleRate)
        {
            if (sampleRate < 8000 || sampleRate > 96000) throw new ArgumentException("the sample rate must be 8000 to 96000 Hz, not " + sampleRate, nameof(sampleRate));
            double fs = sampleRate, top = Math.Min(4000, 0.45 * fs); // the lowpass stays clear of the Nyquist frequency at 8 kHz
            n = (int)Math.Round(Window * fs); dt = n / fs;
            aDown = Share(FloorDown); aAttack = Share(Attack); aRelease = Share(Release); aShape = Share(Shape);
            timbre = new Timbre(fs); speech = new Band(fs, 150, top);
            first = new Band(fs, 500, 1200);                 // the first formant of "ah", "oo" and "ee" sits here
            second = new Band(fs, 1700, 3000);               // the second formant: high for "ee", low for "oo"
            double Share(double seconds) => 1 - Math.Exp(-dt / seconds); // the share of the way to go in one window
        }

        /// <summary>The next samples, -1..1. count: how many numbers of the array to take, all channels together.</summary>
        public void Add(float[] samples, int count, int channels = 1)
        {
            if (channels < 1) throw new ArgumentException("at least one channel", nameof(channels));
            if (count < 0 || count > samples.Length) throw new ArgumentException("count is more than the array holds", nameof(count));
            for (int i = 0; i < count; i++)
            {
                double x = samples[i]; x = double.IsNaN(x) ? 0 : Math.Max(-1, Math.Min(1, x)); // a broken number is silence, a too big one is full scale
                acc += x; if (++channelsSeen < channels) continue;
                Frame(acc / channels); acc = 0; channelsSeen = 0; // channels are averaged; a frame split between two calls waits for the rest
            }
        }

        void Frame(double x)
        {
            double s = speech.Next(x), a = first.Next(x), b = second.Next(x);
            if (voice != null || learning >= 0) timbre.Next(x);
            sumSpeech += s * s; sumFirst += a * a; sumSecond += b * b;
            if (++count < n) return;
            Judge(); count = 0; sumSpeech = sumFirst = sumSecond = 0;
        }

        void Judge()
        {
            double level = 10 * Math.Log10(Math.Max(sumSpeech / n, 1e-12)); // dB of the speech band in this window
            floor = Math.Max(Quiet, level < floor ? floor + (level - floor) * aDown : Math.Min(level, floor + FloorUp * dt)); // the floor is the quiet between syllables
            loud = level > loud ? level : Math.Max(level, loud - LoudFall * dt); // the loud level is the top of the speech, and drifts down slowly
            double above = level - floor;
            if (above > GateOpen) gate = true; else if (above < GateShut) gate = false;
            double scale = Math.Max(loud - floor, Span), from = Math.Max(GateOpen, scale - Deep);
            double target = gate ? Math.Max(0, Math.Min(1, (above - from) / (scale - from))) : 0; // up to the loud level: the same in a loud voice and a quiet one
            open += (target - open) * (target > open ? aAttack : aRelease);

            steady = target > 0.4 ? steady + 1 : 0; double shape, stand = 1, go = aShape * target; bool learn = learning >= 0 && steady > Onset && heard[learning].Count < Enough;
            if (learn || voice != null && gate) timbre.Read(colour); if (learn) heard[learning].Add((double[])colour.Clone());
            if (voice != null && gate) { double far = voice.Tell(colour, likely) / Known; go = Math.Min(1, go * Sharp / (1 + far * far)); shape = stand = 0; for (int i = 0; i < likely.Length; i++) { shape += likely[i] * Voice.Form[i]; stand += likely[i] * Voice.Wide[i]; } }
            else
            {
                double ratio = 10 * Math.Log10((sumSecond + 1e-14) / (sumFirst + 1e-14)); // of energy around the second formant to that around the first: high for "ee", low for "oo"
                shape = Math.Max(-1, Math.Min(1, (ratio - Ah) / Per));
            }
            form += gate ? (shape - form) * go : -form * aShape; // with the mouth shut the form drifts back to 0
            if (gate) wide += (stand - wide) * go; // an "ee" is as loud as an "ah", with the mouth less open

            Open = (float)(open * wide); Form = (float)form;
        }

        /// <summary>Two filters in a row: a band from lo to hi Hz, run one sample at a time.</summary>
        sealed class Band
        {
            readonly Biquad low, high;
            public Band(double fs, double lo, double hi) { low = Biquad.HighPass(lo, fs); high = Biquad.LowPass(hi, fs); }
            public double Next(double x) => high.Next(low.Next(x));
        }

        /// <summary>A second order filter, the RBJ cookbook form.</summary>
        internal sealed class Biquad
        {
            readonly double b0, b1, b2, a1, a2; double x1, x2, y1, y2;
            Biquad(double b0, double b1, double b2, double a0, double a1, double a2) { this.b0 = b0 / a0; this.b1 = b1 / a0; this.b2 = b2 / a0; this.a1 = a1 / a0; this.a2 = a2 / a0; }
            public static Biquad HighPass(double hz, double fs, double q = 0.707) { double w = 2 * Math.PI * hz / fs, c = Math.Cos(w), al = Math.Sin(w) / (2 * q); return new Biquad((1 + c) / 2, -(1 + c), (1 + c) / 2, 1 + al, -2 * c, 1 - al); }
            public static Biquad LowPass(double hz, double fs, double q = 0.707) { double w = 2 * Math.PI * hz / fs, c = Math.Cos(w), al = Math.Sin(w) / (2 * q); return new Biquad((1 - c) / 2, 1 - c, (1 - c) / 2, 1 + al, -2 * c, 1 - al); }
            public double Next(double x)
            {
                double y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
                x2 = x1; x1 = x; y2 = y1; y1 = y; return y;
            }
        }
    }
}
