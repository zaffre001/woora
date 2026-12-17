// Helper joints: bones that nobody animates. They work out their own place from what the other bones do.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Skel2D
{
    public sealed class Helper
    {
        public int Bone; // index
        /// <summary>Share of the way the pivot goes along with other bones' pivots, and of the turn it takes over from them. The rest is the parent's.</summary>
        public List<(int bone, float share)> Place = new List<(int, float)>(), Rotate = new List<(int, float)>();
        /// <summary>Bone whose pivot it keeps pointing at, or -1. Stretch: share of the change in distance; Bulge: how much wider it gets as it shortens, 1 keeps the area.</summary>
        public int Aim = -1; public float AimMix = 1, Stretch, Bulge = 0.5f;
        public List<Reaction> React = new List<Reaction>();
        public SoftSpring Spring;
        /// <summary>Bone whose fold it rounds off, or -1. From the limb it is bound to: the width of the joint, the way the limb runs there, and from the pivot to the middle of the limb.</summary>
        public int Bend = -1; public float Fade, Dx, Dy, Mx, My;
        /// <summary>Every bone that has to be posed before this one, apart from its parent.</summary>
        public int[] Needs = new int[0];
        internal Node Node;
    }

    /// <summary>A mass on a spring at the pivot. Max: px it never passes. Sag: px it drops when its weight doubles.</summary>
    public sealed class SoftSpring { public float Freq, Damping, Swing, Max, Sag; }

    public enum Measure { Rot, X, Y, Turn, Nod, Distance }

    /// <summary>What a bone does, measured from the picture, decides one channel of the helper.</summary>
    public sealed class Reaction
    {
        public Measure From; public int A, B = -1; public int To; // To: 0 rot, 1 x, 2 y, 3 sx, 4 sy
        public float[] In, Out, Slope;

        /// <summary>Through the keys without overshoot; flat past both ends.</summary>
        public float Eval(float v)
        {
            int n = In.Length; if (!(v > In[0])) return Out[0]; if (v >= In[n - 1]) return Out[n - 1];
            int i = 0; while (In[i + 1] < v) i++;
            float h = In[i + 1] - In[i], u = (v - In[i]) / h, u2 = u * u, u3 = u2 * u;
            return Out[i] * (2 * u3 - 3 * u2 + 1) + Out[i + 1] * (3 * u2 - 2 * u3) + h * (Slope[i] * (u3 - 2 * u2 + u) + Slope[i + 1] * (u3 - u2));
        }
    }

    /// <summary>One picture across the joints of a limb. Past each joint the next bone takes over, and a helper on the joint carries the middle.</summary>
    sealed class Limb
    {
        public Chain Line; public int Base; public float Fade;
        public List<(int bone, int helper, float at)> Joints = new List<(int, int, float)>(); // helper -1: none; at: how far along the line

        public void Split(float x, float y, float share, Action<int, float> add)
        {
            Line.Nearest(x, y, out var s, out _); int from = Base;
            foreach (var (bone, helper, at) in Joints)
            {
                float u = Math.Min(1, Math.Max(0, 0.5f + (s - at) / Fade)), next = helper < 0 ? u * u * (3 - 2 * u) : u * u, middle = helper < 0 ? 0 : 2 * u * (1 - u);
                add(from, share * (1 - next - middle)); if (helper >= 0) add(helper, share * middle);
                share *= next; from = bone;
            }
            add(from, share);
        }
    }

    public sealed partial class Rig
    {
        public readonly List<Helper> Helpers = new List<Helper>();
        internal const int HelperMix = 5, HelperSwing = 6; // the slots of turn and nod, which a bone without volume has no use for

        public static IEnumerable<string> HelperChannels(Helper h) => BoneChannels.Take(5).Concat(h.Spring == null ? new[] { "mix" } : new[] { "mix", "swing" });

        void ReadHelpers()
        {
            foreach (var h in Helpers)
            {
                var n = h.Node; var needs = new List<int>();
                int Need(string s, Node at)
                {
                    int i = s == null ? -1 : Bones.FindIndex(x => x.Name == s); if (i >= 0) { if (!needs.Contains(i)) needs.Add(i); return i; }
                    var ch = Chains.Find(c => c.Name == s);
                    if (ch != null) at.Error($"\"{s}\" is a chain of {ch.Count} bones", $"name one of them, like \"{s}_1\"");
                    else at.Error(s == null ? "a bone name is required" : $"no bone named \"{s}\"", s == null ? null : Names.Hint(s, Bones.Select(x => x.Name)));
                    return -1;
                }
                float sum = 0;
                foreach (var f in n["place"].Fields()) { int i = Need(f.Key, f.Value); float w = f.Value.Num(0, 0, 1); sum += w; if (i >= 0) h.Place.Add((i, w)); }
                if (sum > 1.0001f) n["place"].Error($"the shares add up to {sum:0.###}, more than 1", "what is left below 1 stays with the parent");
                foreach (var f in n["rotate"].Fields()) { int i = Need(f.Key, f.Value); float w = f.Value.Num(0, -2, 2); if (i >= 0) h.Rotate.Add((i, w)); }
                ReadAim(h, n["aim"], Need); ReadBend(h, n["bend"], Need);
                foreach (var r in n["react"].Items()) ReadReaction(h, r, Need);
                var s = n["spring"];
                if (s.Exists)
                {
                    if (!s.IsObj) s.Error("expected an object", "{} takes every default");
                    h.Spring = new SoftSpring { Freq = s["freq"].Num(2.5f, 0.25f, 12), Damping = s["damping"].Num(0.25f, 0, 3), Swing = s["swing"].Num(1, 0, 20), Max = s["max"].Num(30, 0.5f, 1e5f), Sag = s["sag"].Num(0, 0, 1e4f) };
                    s.Done();
                }
                if (new[] { "place", "rotate", "aim", "bend", "react", "spring" }.All(k => !n[k].Exists)) n.Warn("nothing moves this helper, so it only goes along with its parent", "give it place, rotate, aim, bend, react or spring, or list it under bones");
                n.Done(); h.Needs = needs.ToArray();
            }
        }

        void ReadBend(Helper h, Node n, Func<string, Node, int> need)
        {
            if (!n.Exists) return;
            int t = need(n.Str(), n); if (t < 0 || t == h.Bone) return; Bone a = Bones[h.Bone], b = Bones[t];
            if (h.Aim >= 0 || h.Rotate.Count > 0) n.Error("bend already turns the helper, so it goes without rotate and aim", "take them out");
            else if (b.Parent != a.Parent) n.Error($"\"{a.Name}\" and \"{b.Name}\" need the same parent", b.Parent < 0 ? null : $"set the parent of \"{a.Name}\" to \"{Bones[b.Parent].Name}\"");
            else if (Sq(a.X - b.X) + Sq(a.Y - b.Y) > 0.25f) n.Error($"\"{a.Name}\" has to be on the pivot of \"{b.Name}\"", $"set its at to [{b.X:0.##}, {b.Y:0.##}]");
            else h.Bend = t;
        }

        /// <summary>The curve of a fold fits the weights of one limb, so it takes its size from there.</summary>
        void FitBends()
        {
            foreach (var h in Helpers) if (h.Bend >= 0 && h.Fade == 0) h.Node["bend"].Warn("bend does nothing until a layer has this helper in its limb", $"\"limb\": [\"{Bones[h.Bone].Name}\", \"{Bones[h.Bend].Name}\"]");
        }

        /// <summary>fits: the curve of a fold takes its size from this limb. Not from an area's, which must not change how the figure moves.</summary>
        Limb ReadLimbBind(Node n, int first, float fade, bool fits)
        {
            var r = new Limb { Base = first, Fade = fade }; var path = new List<float[]> { new[] { Bones[first].X, Bones[first].Y } }; var arc = new List<float> { 0 }; int helper = -1, last = -1; Node end = n;
            void To(float x, float y) { var p = path[path.Count - 1]; arc.Add(arc[arc.Count - 1] + MathF.Sqrt(Sq(x - p[0]) + Sq(y - p[1]))); path.Add(new[] { x, y }); }
            foreach (var item in n.Items())
            {
                string s = item.Str(); int i = s == null ? -1 : Bones.FindIndex(x => x.Name == s); end = item;
                if (i < 0 || Bones[i].Chain != null) { item.Error(s == null ? "a bone name is required" : i < 0 && !Chains.Any(c => c.Name == s) ? $"no bone named \"{s}\"" : $"\"{s}\" is a chain", s == null ? null : Names.Hint(s, Bones.Where(x => x.Chain == null).Select(x => x.Name))); return null; }
                if (Bones[i].Helper != null)
                {
                    if (helper >= 0) { item.Error($"\"{Bones[helper].Name}\" is already on this joint", "a joint has room for one helper; add others under zones"); return null; }
                    helper = i; continue;
                }
                // the line runs through the middle of the limb, from tip to tip; the pivot itself may sit on the side where the limb folds
                var before = Bones[last < 0 ? first : last]; if (before.Pointed) To(before.TipX, before.TipY); else To(Bones[i].X, Bones[i].Y);
                if (arc[arc.Count - 1] - arc[arc.Count - 2] < 1) { item.Error($"the joint of \"{s}\" is on the joint before it", "list the bones after base, from the body outward"); return null; }
                r.Joints.Add((i, helper, arc[arc.Count - 1])); helper = -1; last = i;
            }
            if (last < 0 || helper >= 0) { if (n.IsArr) end.Error("a limb ends with a bone, not with a helper", "list the helper before the bone whose joint it sits on, like [\"elbow\", \"forearm\"]"); return null; }
            if (!Bones[last].Pointed) { end.Error($"\"{Bones[last].Name}\" needs a tip", "the limb runs on to the tip of its last bone"); return null; }
            To(Bones[last].TipX, Bones[last].TipY); r.Line = new Chain { Path = path, Arc = arc.ToArray() };
            for (int j = 0; j < r.Joints.Count; j++)
            {
                var h = r.Joints[j].helper < 0 ? null : Bones[r.Joints[j].helper].Helper; if (h == null || h.Bend < 0) continue;
                if (h.Bend != r.Joints[j].bone) { n.Error($"\"{Bones[h.Bone].Name}\" bends with \"{Bones[h.Bend].Name}\", but here it is on the joint of \"{Bones[r.Joints[j].bone].Name}\""); continue; }
                if (h.Fade > 0 && h.Fade != fade) n.Warn($"\"{Bones[h.Bone].Name}\" is bound with fade {h.Fade:0.##} elsewhere, and its curve fits only that", "use the same fade");
                if (h.Fade > 0 || !fits) continue; float[] a = path[j], b = path[j + 1], c = path[j + 2];
                float u = arc[j + 1] - arc[j], v = Math.Max(1e-3f, arc[j + 2] - arc[j + 1]), dx = (b[0] - a[0]) / u + (c[0] - b[0]) / v, dy = (b[1] - a[1]) / u + (c[1] - b[1]) / v, d = MathF.Sqrt(dx * dx + dy * dy);
                if (d < 1e-3f) continue; h.Fade = fade; h.Dx = dx / d; h.Dy = dy / d; h.Mx = b[0] - Bones[h.Bone].X; h.My = b[1] - Bones[h.Bone].Y;
            }
            return r;
        }

        void ReadAim(Helper h, Node n, Func<string, Node, int> need)
        {
            if (!n.Exists) return;
            var at = n.IsObj ? n["target"] : n;
            if (n.IsObj) { h.AimMix = n["mix"].Num(1, 0, 1); h.Stretch = n["stretch"].Num(0, 0, 1); h.Bulge = n["bulge"].Num(0.5f, 0, 1); n.Done(); }
            if (!at.Exists) { at.Error("target is required: the bone whose pivot the helper points at"); return; }
            int t = need(at.Str(), at); if (t < 0) return;
            Bone a = Bones[h.Bone], b = Bones[t];
            if (t != h.Bone && Sq(a.X - b.X) + Sq(a.Y - b.Y) < 0.25f) { at.Error($"\"{b.Name}\" is on the pivot of \"{a.Name}\", so there is no direction to aim in", "put the helper elsewhere, or use rotate"); return; }
            if (n["bulge"].Exists && h.Stretch == 0) n["bulge"].Warn("bulge does nothing without stretch");
            h.Aim = t;
        }

        void ReadReaction(Helper h, Node n, Func<string, Node, int> need)
        {
            if (!n.IsObj) { n.Error("expected { from, to, keys }"); return; }
            var r = new Reaction(); Node from = n["from"], to = n["to"], keys = n["keys"]; var k = keys.Points(2); string want = to.Str(); n.Done(); bool ok = true;
            if (from.IsArr)
            {
                var two = from.Items(); r.From = Measure.Distance;
                if (two.Count != 2) { from.Error($"a distance is measured between two bones, got {two.Count}"); ok = false; }
                else { r.A = need(two[0].Str(), two[0]); r.B = need(two[1].Str(), two[1]); ok = r.A >= 0 && r.B >= 0; if (ok && r.A == r.B) { from.Error("the two bones are the same"); ok = false; } }
            }
            else
            {
                string s = from.Str(); int dot = s == null ? -1 : s.IndexOf('.'); const string How = "use \"bone.rot\", .x, .y, .turn or .nod, or [\"bone\", \"bone\"] for the distance between two pivots";
                int what = dot < 0 ? -1 : Array.IndexOf(new[] { "rot", "x", "y", "turn", "nod" }, s.Substring(dot + 1));
                if (what < 0) { from.Error(s == null ? "from is required: what to measure" : $"\"{s}\" cannot be measured", How); ok = false; }
                else
                {
                    r.From = (Measure)what; r.A = need(s.Substring(0, dot), from); ok = r.A >= 0;
                    if (ok && r.From >= Measure.Turn && Bones[r.A].Volume == null) { from.Error($"bone \"{Bones[r.A].Name}\" has no volume"); ok = false; }
                }
            }
            r.To = Array.IndexOf(BoneChannels, want, 0, 5);
            if (r.To < 0) { to.Error(want == null ? "to is required: the channel of this helper to change" : $"\"{want}\" is not a channel of a helper", "use rot, x, y, sx or sy"); ok = false; }
            if (!keys.Exists) keys.Error("keys is required: [[measured, value], ...]");
            for (int i = 1; i < k.Count; i++) if (k[i][0] <= k[i - 1][0]) { keys.Error("measured values must increase"); ok = false; break; }
            if (!ok || k.Count < 2) return;
            r.In = k.Select(p => p[0]).ToArray(); r.Out = k.Select(p => p[1]).ToArray(); int m = k.Count; r.Slope = new float[m];
            for (int i = 1; i + 1 < m; i++) // Fritsch-Carlson, as in clips
            {
                float h0 = r.In[i] - r.In[i - 1], h1 = r.In[i + 1] - r.In[i], d0 = (r.Out[i] - r.Out[i - 1]) / h0, d1 = (r.Out[i + 1] - r.Out[i]) / h1; if (d0 * d1 <= 0) continue;
                float w0 = 2 * h1 + h0, w1 = h1 + 2 * h0; r.Slope[i] = (w0 + w1) / (w0 / d0 + w1 / d1);
            }
            float rest = r.Eval(0); if (Math.Abs(rest) > 1e-4f) { keys.Error($"the value at 0 is {rest:0.###}, but 0 is the original picture", "add the key [0, 0]"); return; }
            h.React.Add(r);
        }
    }
}
