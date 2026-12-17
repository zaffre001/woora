// Faces: named expressions in groups, as outfits are. Each shows and hides drawings and holds channels at values, and a clip can change them too.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Woora
{
    /// <summary>One expression: the drawings to show and hide, and what it adds to controls and channels while it is there.</summary>
    public sealed class Face : Skin { public Hold[] Holds = new Hold[0]; }
    public struct Hold { public string Name; public int Target; public float Value; }

    /// <summary>Expressions of which one shows at a time. The picture as drawn is called neutral, and an expression of that name takes its place.</summary>
    public sealed class FaceGroup : SkinGroup
    {
        public const string Neutral = "neutral";
        public int Index; public float Fade = 0.2f;
        /// <summary>The control that shuts the eyes while drawings change, or null.</summary>
        public Control Blink; internal int BlinkTarget;
        /// <summary>What shows for each number: the expressions as in Options, and after them the picture as drawn.</summary>
        internal Face[] All; internal int Start; internal bool[] Differ;

        /// <summary>The number of an expression, or -1.</summary>
        internal int Find(string name)
        {
            for (int i = 0; i < All.Length - 1; i++) if (All[i].Name == name) return i;
            return name == Neutral ? All.Length - 1 : -1;
        }
        /// <summary>Whether other layers show.</summary>
        internal bool Redraws(int a, int b) => Differ[a * All.Length + b];
    }

    /// <summary>What a clip does with one group: from each time on this expression, as its number, or -1 for whatever shows without the clip.</summary>
    public sealed class FaceTrack
    {
        public float[] Time, Fade; public int[] Face; internal bool[] Blink;

        /// <summary>The last key that has come, and how long ago. -1 before the first key of a clip that does not loop.</summary>
        int Key(Clip c, float t, out float since)
        {
            if (c.Loop) t -= c.Length * MathF.Floor(t / c.Length); // past the end of one that does not loop, its last change still comes to an end
            int i = Time.Length - 1; while (i >= 0 && Time[i] > t) i--;
            since = 0; if (i >= 0) since = t - Time[i]; else if (c.Loop) { i = Time.Length - 1; since = t + c.Length - Time[i]; }
            return i;
        }
        int Before(Clip c, int i) => i > 0 ? Face[i - 1] : c.Loop ? Face[Face.Length - 1] : -1;

        /// <summary>The expression that is drawn at a time: it changes half way through the fade.</summary>
        internal int Drawn(Clip c, float t)
        {
            int i = Key(c, t + Clip.Early, out float since); return i < 0 ? -1 : since >= 0.5f * Fade[i] ? Face[i] : Before(c, i);
        }
        /// <summary>Adds the share w of this clip. Everything follows from the time alone, so that a jump to it and playing up to it give the same.</summary>
        internal void Mix(Clip c, float t, float w, float[] put, ref float cover, ref float shut)
        {
            int i = Key(c, t, out float since); if (i < 0) return;
            float e = Fade[i] > 0 ? Skel.Ease(since / Fade[i]) : 1; int from = Before(c, i), to = Face[i];
            if (to >= 0) { put[to] += w * e; cover += w * e; }
            if (from >= 0) { put[from] += w * (1 - e); cover += w * (1 - e); }
            float most = 0;
            for (int k = 0; k < Time.Length; k++)
            {
                if (!Blink[k]) continue; float d = t - Time[k], half = 0.5f * Fade[k]; if (c.Loop) d -= c.Length * MathF.Floor(d / c.Length); else if (d < 0) continue;
                for (; d < half + Skel.ShutFor + Skel.Opening; d += c.Length) { most = Math.Max(most, Skel.Shut(d, half)); if (!c.Loop) break; }
            }
            shut += w * most;
        }
    }

    public sealed partial class Clip
    {
        /// <summary>For each group of faces its keys or null. Null when the clip changes none.</summary>
        public FaceTrack[] Faces;
    }

    public sealed partial class Rig
    {
        public readonly List<FaceGroup> FaceGroups = new List<FaceGroup>();

        void ReadFaces(Node n)
        {
            foreach (var f in n.Fields())
            {
                var m = f.Value; if (!FaceName(f.Key, m)) continue; var options = m["options"]; var g = new FaceGroup { Name = f.Key, Index = FaceGroups.Count }; FaceGroups.Add(g);
                if (!options.Exists) options.Error("options is required: { name: [layer, ...] }", "faces holds groups: { \"mouth\": { \"options\": { \"smile\": { \"show\": [...], \"set\": {...} } } } }");
                else if (options.V is JObj o && o.Keys.Count == 0) options.Error("options is empty", "a group needs at least one expression");
                foreach (var p in options.Fields()) if (FaceName(p.Key, p.Value)) g.Options.Add(ReadFace(p.Key, p.Value));
                options.Done();
                var all = g.Options.Cast<Face>().ToList(); all.Add(new Face { Name = FaceGroup.Neutral }); g.All = all.ToArray(); int count = g.All.Length; g.Differ = new bool[count * count];
                for (int a = 0; a < count; a++) for (int b = 0; b < count; b++) g.Differ[a * count + b] = !Alike(all[a].Show, all[b].Show) || !Alike(all[a].Hide, all[b].Hide);
                var d = m["default"]; string want = d.Str(FaceGroup.Neutral); g.Start = g.Find(want);
                if (g.Start < 0) { d.Error($"no expression named \"{want}\"", Names.Hint(want, all.Select(x => x.Name))); g.Start = count - 1; }
                g.Default = g.Start < count - 1 ? g.Start : -1;
                g.Fade = m["fade"].Num(0.2f, 0, 60); var blink = m["blink"]; string by = blink.Str();
                if (by != null)
                {
                    g.Blink = Controls.Find(x => x.Name == by && !by.Contains("."));
                    if (g.Blink == null) blink.Error($"no control named \"{by}\"", Names.Hint(by, Controls.Where(x => !x.Name.Contains(".")).Select(x => x.Name)) ?? "name the control that shuts the eyes when it is at its highest value");
                    else if (g.Blink.Max <= 0) blink.Error($"the control \"{by}\" does not go above 0", "name the control that shuts the eyes when it is at its highest value"); else g.BlinkTarget = Targets[by];
                }
                m.Done();
            }
            n.Done(); // every name was read, so this only finds one that is there twice
        }
        static bool Alike(int[] a, int[] b) => a.Length == b.Length && !a.Except(b).Any();
        static bool FaceName(string name, Node at)
        {
            if (name.Length > 0 && !name.Contains(".")) return true; at.Error($"name \"{name}\" must not be empty or contain a dot"); return false;
        }

        Face ReadFace(string name, Node n)
        {
            var s = new Face { Name = name }; if (n.IsArr) { s.Show = LayerSet(n); return s; }
            if (!n.IsObj) { n.Error("expected the layers to show: [layer, ...] or { show: [...], hide: [...], set: {...} }"); return s; }
            s.Show = LayerSet(n["show"]); s.Hide = LayerSet(n["hide"]); var holds = new List<Hold>();
            foreach (var f in n["set"].Fields())
            {
                int t = Target(f.Key, f.Value); if (!f.Value.Exists) f.Value.Error("a value is required"); float v = f.Value.Num(0); if (t >= 0 && v != 0) holds.Add(new Hold { Name = f.Key, Target = t, Value = v });
            }
            n["set"].Done(); n.Done(); s.Holds = holds.ToArray();
            foreach (int i in s.Hide) if (s.Show.Contains(i)) n["hide"].Error($"layer \"{Layers[i].Name}\" is both shown and hidden by this expression", "hide wins, so take it out of one of the two lists");
            return s;
        }

        void ReadFaceKeys(Clip c, Node n)
        {
            if (!n.Exists) return; if (FaceGroups.Count == 0) { n.Error("the rig has no faces", "write them under \"faces\" at the top of the rig"); return; }
            var all = FaceGroups.Select(_ => new List<(float t, int face, float fade, Node at)>()).ToArray(); float last = -1;
            foreach (var k in n.Items())
            {
                var p = k.IsArr ? k.Items() : null;
                if (p == null || p.Count < 2 || p.Count > 3 || !p[0].IsNum) { k.Error("expected a key [time, expression] or [time, expression, fade]", "such as [0.4, \"smile\"], or [0.4, { \"eyes\": \"wink\" }] for one group"); continue; }
                float t = p[0].Num(0, 0, c.Length), fade = p.Count == 3 ? p[2].Num(0, 0, 60) : -1; if (t <= last) { k.Error("key times must increase"); continue; } last = t;
                void Key(FaceGroup g, int face) => all[g.Index].Add((t, face, fade < 0 ? g.Fade : fade, k));
                if (p[1].IsObj)
                {
                    foreach (var f in p[1].Fields())
                    {
                        var g = FaceGroups.Find(x => x.Name == f.Key); if (g == null) { f.Value.Error($"no group of faces named \"{f.Key}\"", Names.Hint(f.Key, FaceGroups.Select(x => x.Name))); continue; }
                        string s = f.Value.Str(); int face = s == null ? -1 : g.Find(s); if (s != null && face < 0) { f.Value.Error($"\"{g.Name}\" has no expression named \"{s}\"", Names.Hint(s, g.All.Select(x => x.Name))); continue; }
                        if (s != null || !f.Value.Exists) Key(g, face);
                    }
                    p[1].Done();
                }
                else
                {
                    string s = p[1].Str(); if (s == null) { if (!p[1].Exists) foreach (var g in FaceGroups) Key(g, -1); continue; }
                    if (!FaceGroups.Exists(g => g.Find(s) >= 0)) { p[1].Error($"no expression named \"{s}\"", Names.Hint(s, FaceGroups.SelectMany(g => g.All).Select(x => x.Name))); continue; }
                    foreach (var g in FaceGroups) if (g.Find(s) >= 0) Key(g, g.Find(s));
                }
            }
            if (n.IsArr && n.Items().Count == 0) n.Error("faces is empty", "leave it out, and the clip changes no expression"); if (all.All(l => l.Count == 0)) return;
            c.Faces = new FaceTrack[all.Length];
            foreach (var g in FaceGroups)
            {
                var keys = all[g.Index]; if (keys.Count == 0) continue; int m = keys.Count;
                if (c.Loop && m > 1 && keys[0].t == 0 && keys[m - 1].t == c.Length)
                {
                    if (keys[0].face != keys[m - 1].face) keys[m - 1].at.Error("this key is never used: at this moment the loop is back at the key at 0", "leave out the last key; the clip returns to the first key by itself");
                    keys.RemoveAt(--m);
                }
                var tr = c.Faces[g.Index] = new FaceTrack { Time = keys.Select(k => k.t).ToArray(), Face = keys.Select(k => k.face).ToArray(), Fade = new float[m], Blink = new bool[m] };
                for (int i = 0; i < m; i++)
                {
                    float next = i + 1 < m ? keys[i + 1].t : c.Loop ? keys[0].t + c.Length : float.MaxValue; tr.Fade[i] = Math.Min(keys[i].fade, next - keys[i].t); // done before the next one begins
                    int from = i > 0 ? keys[i - 1].face : c.Loop ? keys[m - 1].face : -1, to = keys[i].face; tr.Blink[i] = g.Blink != null && tr.Fade[i] > 0 && g.Redraws(from < 0 ? g.Start : from, to < 0 ? g.Start : to);
                }
            }
        }
    }
}
