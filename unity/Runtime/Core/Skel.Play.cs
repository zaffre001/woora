// Which clips are playing, and how much each one counts.
using System;
using System.Collections.Generic;

namespace Skel2D
{
    public sealed partial class Skel
    {
        /// <summary>One clip being played. A clip that is fading out stays here until the one after it has fully taken over.</summary>
        sealed class Voice
        {
            public Clip Clip; public int Lane; public float Time;
            public float Fade, FadeLength;                     // seconds left until this one has fully come in, and how long that takes
            public float Weight;                               // share of its lane, set by Weigh
        }
        /// <summary>Lowest lane first; inside a lane the newest first.</summary>
        readonly List<Voice> voices = new List<Voice>();
        Voice Lead => voices.Count == 0 ? null : voices[0];    // the newest clip of lane 0

        public string Playing => Lead?.Clip.Name;
        public float Time => Lead == null ? 0 : Lead.Time;

        /// <summary>Start a clip, blending from the current one over fadeSeconds.</summary>
        public void Play(string name, float fadeSeconds = 0)
        {
            if (!Rig.Clips.TryGetValue(name, out var c)) throw new ArgumentException($"no clip named \"{name}\". {Names.Hint(name, Rig.Clips.Keys)}");
            if (fadeSeconds <= 0) voices.Clear();
            voices.Insert(0, new Voice { Clip = c, Lane = 0, Fade = voices.Count == 0 ? 0 : fadeSeconds, FadeLength = fadeSeconds });
        }

        void StepVoices()
        {
            for (int i = 0; i < voices.Count; i++)
            {
                var v = voices[i]; v.Time += Step; if (v.Fade > 0) v.Fade -= Step;
                if (v.Fade <= 0 && voices.Count > i + 1) voices.RemoveRange(i + 1, voices.Count - i - 1); // what it has replaced
            }
        }

        /// <summary>Shares at a moment a little ahead of the last step. The newest takes its share first, the older ones split the rest.</summary>
        void Weigh(float ahead)
        {
            float rest = 1;
            foreach (var v in voices) { float w = v.Fade <= 0 ? 1 : 1 - Ease(Math.Max(0, v.Fade - ahead) / v.FadeLength); v.Weight = rest * w; rest -= v.Weight; }
        }

        void MixVoices(float ahead)
        {
            Weigh(ahead);
            foreach (var v in voices) if (v.Weight > 0) foreach (var tr in v.Clip.Tracks) Put(tr.Target, v.Weight * tr.Eval(v.Time + ahead, v.Clip.Length, v.Clip.Loop));
        }

        /// <summary>The wind that the clips make at a place. Uses the shares of the last Weigh.</summary>
        float WindOfVoices(float x, float lag)
        {
            float sum = 0;
            foreach (var p in voices)
            {
                float v = 0, t = p.Time - (p.Clip.WindTravel * (x / Rig.Width - 0.5f) + lag);
                foreach (var tr in p.Clip.Tracks) if (tr.Target == Rig.WindChannel) v += tr.Eval(t, p.Clip.Length, p.Clip.Loop);
                sum += p.Weight * v;
            }
            return sum;
        }
    }
}
