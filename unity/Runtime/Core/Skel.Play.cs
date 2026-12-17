// Which clips are playing, how much each one counts, and what they tell the game.
using System;
using System.Collections.Generic;

namespace Woora
{
    /// <summary>A moment written in a clip that is playing has come.</summary>
    public readonly struct SkelEvent
    {
        public readonly string Name, Clip; public readonly int Lane;
        /// <summary>Seconds from the start of the clip, as written in the rig.</summary>
        public readonly float Time;
        /// <summary>What was written next to the time: a number, or a text. 0 and null if nothing was.</summary>
        public readonly float Number; public readonly string Text;
        internal SkelEvent(ClipEvent e, string clip, int lane) { Name = e.Name; Clip = clip; Lane = lane; Time = e.Time; Number = e.Number; Text = e.Text; }
        public override string ToString() => $"{Name} {Time}";
    }

    public sealed partial class Skel
    {
        /// <summary>Clips on different lanes play at the same time. 0 is the lowest.</summary>
        public const int Lanes = 16;

        /// <summary>One clip being played. A clip that is fading out stays here until the one after it has fully taken over.</summary>
        sealed class Voice
        {
            public Clip Clip; public int Lane; public bool Add; public float Time;
            public float Fade, FadeLength;                     // seconds left until this one has fully come in, and how long that takes
            public Easing Curve;                               // how it comes in; null is smooth
            public float Weight;                               // share of its lane, set by Weigh
            public Track Wind;                                 // the one that blows, if the clip has any
            public int Next, Pass;                             // what to tell next: an event of the clip, so many loops from now
            public float Goal;                                 // the time Settle ends at
        }
        /// <summary>Lowest lane first; inside a lane the newest first.</summary>
        readonly List<Voice> voices = new List<Voice>();
        /// <summary>Stop plays this: it takes its share like any clip, and gives nothing for it.</summary>
        static readonly Clip Silence = new Clip { Length = 1, Loop = true };
        readonly float[] strength = new float[Lanes];
        float[] cover, mixed;                                  // per target: how much the lane being mixed hides of what is below, and what it puts there

        struct Told { public Voice Voice; public int Index; }  // Index past the last event: the clip has ended
        Told[] queue = new Told[64]; int heard, told; bool telling;
        const float Early = Clip.Early;

        /// <summary>Called at the end of Update for every event the playing clips have passed, in the order of time. Any method may be called from here.</summary>
        public event Action<SkelEvent> Event;
        /// <summary>Called like Event, with clip and lane, once when a clip that does not loop has reached its end. It holds its last pose until it is stopped or replaced.</summary>
        public event Action<string, int> Ended;

        void StartPlay() { cover = new float[manual.Length]; mixed = new float[manual.Length]; for (int i = 0; i < Lanes; i++) strength[i] = 1; }

        /// <summary>The newest clip of a lane, or null if it has none or is being stopped.</summary>
        Voice Newest(int lane) { foreach (var v in voices) if (v.Lane == lane) return v; return null; }
        Voice On(int lane) { var v = Newest(lane); return v == null || v.Clip == Silence ? null : v; }
        static int Checked(int lane) => lane >= 0 && lane < Lanes ? lane : throw new ArgumentException($"lane must be 0..{Lanes - 1}, got {lane}");

        /// <summary>The clip on lane 0.</summary>
        public string Playing => On(0)?.Clip.Name;
        /// <summary>Where the clip on lane 0 is, in seconds.</summary>
        public float Time => On(0)?.Time ?? 0;
        /// <summary>The clip on a lane, or null.</summary>
        public string PlayingOn(int lane) => On(Checked(lane))?.Clip.Name;

        /// <summary>Start a clip, blending over fade seconds from what its lane is playing. A lane above 0 covers the channels that its clip has tracks for
        /// and leaves the rest to the lanes below; with add it adds to them instead. ease: how the fade runs, by a name that keys use.</summary>
        public void Play(string name, float fade = 0, int lane = 0, bool add = false, string ease = null)
        {
            if (!Rig.Clips.TryGetValue(name, out var c)) throw new ArgumentException($"no clip named \"{name}\". {Names.Hint(name, Rig.Clips.Keys)}");
            Enter(new Voice { Clip = c, Lane = Checked(lane), Add = add, Curve = FadeCurve(ease), Wind = c.Tracks.Find(t => t.Target == Rig.WindChannel) }, fade);
        }

        /// <summary>Take a lane's clip away, over fade seconds. What is below comes back, and under lane 0 that is the original picture.</summary>
        public void Stop(int lane = 0, float fade = 0, string ease = null)
        {
            var v = Newest(Checked(lane)); var curve = FadeCurve(ease);
            if (fade > 0 && (v == null || v.Clip == Silence && v.Fade <= fade)) return; // nothing there, or gone sooner already
            Enter(new Voice { Clip = Silence, Lane = lane, Curve = curve }, fade);
        }
        static Easing FadeCurve(string ease)
        {
            if (ease == null) return null; var e = Easing.Find(ease) ?? throw new ArgumentException($"unknown ease \"{ease}\". {Easing.Hint(ease)}"); return e == Easing.Smooth ? null : e;
        }

        /// <summary>How much a whole lane counts, 0..1. It stays until it is changed, whatever the lane plays.</summary>
        public void Strength(int lane, float value) { strength[Checked(lane)] = value > 0 ? Math.Min(1, value) : 0; }

        void Enter(Voice v, float fade)
        {
            int at = 0; while (at < voices.Count && voices[at].Lane < v.Lane) at++;
            int end = LaneEnd(at, v.Lane); fade = Math.Min(fade, 1e6f); if (!(fade > 0)) { fade = 0; voices.RemoveRange(at, end - at); if (v.Clip == Silence) return; }
            v.Fade = end == at && v.Lane == 0 ? 0 : v.FadeLength = fade; voices.Insert(at, v); // nothing is below lane 0 to come in from
        }
        int LaneEnd(int i, int lane) { while (i < voices.Count && voices[i].Lane == lane) i++; return i; }

        void StepVoices()
        {
            for (int i = 0; i < voices.Count; i++)
            {
                var v = voices[i]; v.Time += Step; if (v.Fade > 0) v.Fade -= Step;
                if (v.Fade <= 0) i = Alone(i);
            }
        }
        /// <summary>This one has fully come in: what it has replaced goes, and so does it if it was only a stop. Gives the last place that is done.</summary>
        int Alone(int i)
        {
            var v = voices[i]; int end = LaneEnd(i + 1, v.Lane); if (end > i + 1) voices.RemoveRange(i + 1, end - i - 1);
            if (v.Clip != Silence) return i; voices.RemoveAt(i); return i - 1;
        }

        void WrapVoices()
        {
            foreach (var v in voices)
            {
                float L = v.Clip.Length; if (!v.Clip.Loop || v.Time < L) continue;
                float n = MathF.Floor(v.Time / L); v.Time -= L * n; if (v.Clip.Events.Length > 0) v.Pass -= (int)n;
            }
        }

        // ---- settling ----

        /// <summary>A jump does not stop half way between two clips: every fade ends. Lane 0 is to arrive at a time, the others where they are. Gives how long the springs need.</summary>
        float EndFades(float at)
        {
            for (int i = 0; i < voices.Count; i++) { var v = voices[i]; v.Fade = 0; v.Goal = v.Time; i = Alone(i); }
            told = heard; var lead = On(0); if (lead != null) Aim(lead, at);
            float seconds = lead == null ? 6 : lead.Clip.Loop ? lead.Clip.Length * MathF.Ceiling(Math.Max(8, 2 * lead.Clip.Length) / lead.Clip.Length) : 4;
            foreach (var v in voices) if (v.Lane > 0 && v.Clip.Loop) seconds = Math.Max(seconds, Math.Max(8, 2 * v.Clip.Length));
            return seconds;
        }
        /// <summary>Every clip so long before its goal. One that does not loop waits there, so the springs come to rest.</summary>
        void Rewind(float before) { foreach (var v in voices) v.Time = v.Clip.Loop ? v.Goal - before : v.Goal; }

        // ---- mixing ----

        /// <summary>Shares at a moment a little ahead of the last step. In each lane the newest takes its share first, the older ones split the rest.</summary>
        void Weigh(float ahead)
        {
            float rest = 1; int lane = 0;
            foreach (var v in voices)
            {
                if (v.Lane != lane) { lane = v.Lane; rest = 1; }
                float left = v.Fade <= 0 ? 0 : Math.Max(0, v.Fade - ahead) / v.FadeLength, w = v.Curve == null ? 1 - Ease(left) : Math.Min(1, Math.Max(0, v.Curve.At(1 - left))); // a share stays in 0..1, whatever the ease
                v.Weight = rest * w; rest -= v.Weight;
            }
        }

        void MixVoices(float ahead)
        {
            Weigh(ahead);
            for (int i = 0, end; i < voices.Count; i = end)
            {
                int lane = voices[i].Lane; end = LaneEnd(i, lane);
                for (int k = i; k < end; k++)
                {
                    var v = voices[k]; float w = v.Weight * strength[lane]; if (w <= 0) continue;
                    foreach (var tr in v.Clip.Tracks) { mixed[tr.Target] += w * tr.Eval(v.Time + ahead, v.Clip.Length, v.Clip.Loop); if (!v.Add) cover[tr.Target] += w; }
                }
                for (int k = i; k < end; k++)
                    foreach (var tr in voices[k].Clip.Tracks) // a target that two clips share is done at the first
                    {
                        int t = tr.Target; ref float to = ref t < Rig.ChannelCount ? ref Channels[t] : ref controls[t - Rig.ChannelCount];
                        to = to * (1 - cover[t]) + mixed[t]; cover[t] = mixed[t] = 0;
                    }
            }
        }

        /// <summary>The wind that the clips make at a place, mixed like any channel but each at the time its gust gets there. Uses the shares of the last Weigh.</summary>
        float WindOfVoices(float x, float lag)
        {
            float sum = 0, hide = 0, put = 0; int lane = 0;
            foreach (var v in voices)
            {
                if (v.Lane != lane) { sum = sum * (1 - hide) + put; hide = put = 0; lane = v.Lane; }
                if (v.Wind == null) continue;
                float w = v.Weight * strength[lane], t = v.Time - (v.Clip.WindTravel * (x / Rig.Width - 0.5f) + lag);
                put += w * v.Wind.Eval(t, v.Clip.Length, v.Clip.Loop); if (!v.Add) hide += w;
            }
            return sum * (1 - hide) + put;
        }

        // ---- events ----

        /// <summary>When the next thing to tell comes, on the clock of v.Time.</summary>
        static float Due(Voice v)
        {
            var c = v.Clip; if (v.Next < c.Events.Length) return v.Pass * c.Length + c.Events[v.Next].Time;
            return !c.Loop && v.Next == c.Events.Length ? c.Length : float.PositiveInfinity;
        }
        static void Past(Voice v) { if (++v.Next >= v.Clip.Events.Length && v.Clip.Loop) { v.Next = 0; v.Pass++; } }

        /// <summary>Make a time the goal. What is written at that very moment is still to come.</summary>
        static void Aim(Voice v, float at)
        {
            at = float.IsNaN(at) ? 0 : Math.Min(1e6f, Math.Max(-1e6f, at)); v.Goal = at; v.Next = 0; v.Pass = v.Clip.Loop ? (int)MathF.Floor((at - Early) / v.Clip.Length) : 0;
            while (Due(v) < at - Early) Past(v);
        }

        /// <summary>Put the clip of a lane at a time. The springs do not follow until Settle.</summary>
        internal void Seek(int lane, float at) { var v = On(lane); if (v != null) { Aim(v, at); v.Time = v.Goal; } }

        /// <summary>Queue what has come up to the moment that is drawn, the earliest first, and of one moment the lowest lane first.
        /// Each clip remembers what is next, so however time is cut into frames, nothing is told twice or left out.</summary>
        void Listen()
        {
            while (true)
            {
                Voice next = null; float first = 0; int lane = -1;
                foreach (var v in voices)
                {
                    if (v.Lane == lane) continue; lane = v.Lane; // only the newest of a lane: the others are fading out
                    float wait = Due(v) - v.Time - carry; if (wait <= Early && (next == null || wait < first - Early)) { next = v; first = wait; }
                }
                if (next == null) return;
                if (strength[next.Lane] > 0) { if (heard == queue.Length) Array.Resize(ref queue, 2 * heard); queue[heard++] = new Told { Voice = next, Index = next.Next }; }
                Past(next);
            }
        }

        /// <summary>Tell the game. A listener may play, stop or settle: what a clip still had to say is dropped once it is no longer the one its lane plays.</summary>
        void Tell()
        {
            if (telling) return; // a listener called Update: the loop below will get to what that found
            telling = true;
            try
            {
                while (told < heard)
                {
                    var q = queue[told++]; var v = q.Voice; if (On(v.Lane) != v || strength[v.Lane] <= 0) continue;
                    if (q.Index < v.Clip.Events.Length) Event?.Invoke(new SkelEvent(v.Clip.Events[q.Index], v.Clip.Name, v.Lane)); else Ended?.Invoke(v.Clip.Name, v.Lane);
                }
                told = heard = 0;
            }
            finally { telling = false; }
        }
    }
}
