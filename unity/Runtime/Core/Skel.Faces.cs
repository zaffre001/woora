// The expression of the figure. The game's choice covers what the clips ask for, and that covers the default of the rig.
using System;
using System.Linq;

namespace Woora
{
    public sealed partial class Skel
    {
        // While drawings change, the eyes close up to the middle of the fade, stay shut this long and open again. Seconds.
        internal const float Closing = 0.1f, ShutFor = 0.05f, Opening = 0.2f;

        /// <summary>One group. Numbers of expressions are places in Group.All; -1 is none, so what the clips ask for counts.</summary>
        sealed class FaceState
        {
            public FaceGroup Group; public Face Now; public int Drawn;
            public int Held = -1, Was = -1;                    // the game's choice, and the one whose drawings show until half way through the change
            public float Since = 1, Fade; public bool Blink;   // seconds since the choice
            public float[] From, Own, Share, Put; public float ShutFrom; // how much each expression counted at the choice, counts for the game, and in all
        }
        FaceState[] faces;

        void StartFaces()
        {
            faces = Rig.FaceGroups.Select(g => { int n = g.All.Length; return new FaceState { Group = g, Drawn = g.Start, Now = g.All[g.Start], From = new float[n], Own = new float[n], Share = new float[n], Put = new float[n] }; }).ToArray();
            foreach (var g in Rig.FaceGroups) foreach (var o in g.Options) foreach (int i in o.Show) onlyWorn[i] = true;
        }

        /// <summary>Change the expression: in every group that has one of this name, or in one group. "neutral" is the picture as drawn, in every group, and null leaves it to the clips again.
        /// Values change over fade seconds, or as long as the rig says when it is left out; drawings change at once, half way. It is seen from the next Update, and stays until it is changed.</summary>
        public void Face(string name, string group = null, float fade = -1)
        {
            int only = group == null ? -1 : FacesAt(group); bool any = false;
            foreach (var f in faces)
            {
                if (only >= 0 && f.Group.Index != only) continue; int to = name == null ? -1 : f.Group.Find(name); if (name != null && to < 0) continue;
                any = true; Change(f, to, fade >= 0 ? Math.Min(fade, 3600) : f.Group.Fade);
            }
            if (!any) throw NoFace(name, group);
        }
        ArgumentException NoFace(string name, string group) // apart, or its lambdas would cost memory at every change
        {
            if (faces.Length == 0) return new ArgumentException("this rig has no faces");
            return new ArgumentException($"{(group == null ? "no face is" : $"\"{group}\" has no face")} named \"{name}\". {Suggest(name, Rig.FaceGroups.Where(g => group == null || g.Name == group).SelectMany(g => g.All).Select(x => x.Name).Distinct().ToArray(), "faces")}");
        }

        /// <summary>The expression that is drawn now, whoever chose it. A rig with several groups needs the name of one.</summary>
        public string FaceNow(string group = null) => faces[group == null && faces.Length == 1 ? 0 : FacesAt(group)].Now.Name;
        int FacesAt(string group)
        {
            foreach (var f in faces) if (f.Group.Name == group) return f.Group.Index;
            throw new ArgumentException(faces.Length == 0 ? "this rig has no faces" : $"{(group == null ? "name one of the groups of faces." : $"no group of faces named \"{group}\".")} {Suggest(group ?? "", Rig.FaceGroups.Select(x => x.Name).ToArray(), "groups")}");
        }

        void Change(FaceState f, int to, float fade)
        {
            if (to == f.Held) { if (fade == 0) Finish(f); return; }
            int was = Chosen(f), before = was >= 0 ? was : OfClips(f), after = to >= 0 ? to : OfClips(f);
            Own(f, carry); Array.Copy(f.Own, f.From, f.Own.Length); f.ShutFrom = OwnShut(f, carry); f.Was = was; f.Held = to; f.Since = 0; f.Fade = fade;
            f.Blink = f.Group.Blink != null && f.Group.Redraws(before, after); if (fade == 0) Finish(f);
        }
        static void Finish(FaceState f) { f.Since = f.Fade + 1; f.Blink = false; f.ShutFrom = 0; }
        void EndFaces() { foreach (var f in faces) Finish(f); }
        void StepFaces() { foreach (var f in faces) if (f.Since < f.Fade + 1) f.Since += Step; }

        /// <summary>How much each expression counts because the game chose it. Less than 1 in all while it takes over from the clips or gives back to them.</summary>
        static void Own(FaceState f, float ahead)
        {
            float e = f.Fade > 0 ? Ease((f.Since + ahead) / f.Fade) : 1; for (int i = 0; i < f.Own.Length; i++) f.Own[i] = f.From[i] * (1 - e) + (i == f.Held ? e : 0);
        }
        static float OwnShut(FaceState f, float ahead)
        {
            float t = f.Since + ahead, open = f.ShutFrom * (1 - Ease(t / Opening)); return f.Blink ? Math.Max(open, Shut(t, 0.5f * f.Fade)) : open;
        }
        /// <summary>How far the eyes are shut at a time from the start of a change whose drawings change at half.</summary>
        internal static float Shut(float t, float half)
        {
            float close = Math.Min(Closing, half); if (t < half) return Ease((t - half + close) / close);
            return t <= half + ShutFor ? 1 : 1 - Ease((t - half - ShutFor) / Opening);
        }

        /// <summary>Adds what the expressions hold to the channels and controls, like Set. Uses the shares of the last Weigh.</summary>
        void MixFaces(float ahead)
        {
            foreach (var f in faces)
            {
                var g = f.Group; var share = f.Share; Array.Clear(share, 0, share.Length); share[g.Start] = 1; float shut = 0;
                for (int i = 0, end; i < voices.Count; i = end)
                {
                    int lane = voices[i].Lane; end = LaneEnd(i, lane); float cover = 0, by = 0; Array.Clear(f.Put, 0, f.Put.Length);
                    for (int k = i; k < end; k++)
                    {
                        var v = voices[k]; float w = v.Weight * strength[lane]; if (w > 0 && v.Clip.Faces?[g.Index] is FaceTrack tr) tr.Mix(v.Clip, v.Time + ahead, w, f.Put, ref cover, ref by);
                    }
                    for (int s = 0; s < share.Length; s++) share[s] = share[s] * (1 - cover) + f.Put[s]; shut = shut * (1 - cover) + by;
                }
                Own(f, ahead); float own = 0; foreach (float o in f.Own) own += o;
                shut = Math.Min(1, shut * (1 - own) + OwnShut(f, ahead));
                for (int s = 0; s < share.Length; s++) { float w = share[s] * (1 - own) + f.Own[s]; if (w > 0) foreach (var h in g.All[s].Holds) { Put(h.Target, w * h.Value); if (h.Target == Rig.WindChannel) driven += w * h.Value; } }
                if (shut > 0 && g.Blink != null) Put(g.BlinkTarget, shut * g.Blink.Max);
            }
        }

        // ---- drawings: one expression at a time ----

        int Chosen(FaceState f) => f.Since + carry + Early >= 0.5f * f.Fade ? f.Held : f.Was;

        /// <summary>As with the draw order, the clip with the largest share decides, in the highest lane that has a say and counts at least half.</summary>
        int OfClips(FaceState f)
        {
            int now = f.Group.Start;
            for (int i = 0; i < voices.Count;)
            {
                Voice most = null; int lane = voices[i].Lane; float sum = 0;
                for (; i < voices.Count && voices[i].Lane == lane; i++) { var v = voices[i]; if (v.Clip == Silence) continue; sum += v.Weight; if (most == null || v.Weight > most.Weight) most = v; }
                if (most?.Clip.Faces?[f.Group.Index] is FaceTrack tr && sum * strength[lane] >= 0.4999f) { int to = tr.Drawn(most.Clip, most.Time + carry); if (to >= 0) now = to; }
            }
            return now;
        }

        /// <summary>Called at the end of every Refresh, when the voices have their shares.</summary>
        void PickFaces()
        {
            bool other = false;
            foreach (var f in faces) { int to = Chosen(f); if (to < 0) to = OfClips(f); if (to == f.Drawn) continue; f.Drawn = to; f.Now = f.Group.All[to]; other = true; }
            if (other) LookAgain();
        }
    }
}
