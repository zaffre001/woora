// Limbs that reach for a target bone.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Woora
{
    /// <summary>One or two bones that turn so that their end reaches the target bone's pivot.</summary>
    public sealed class Ik
    {
        public string Name; public int First, Second = -1, Target; // bone indices; Second is -1 for a one-bone limb
        /// <summary>Bend 1: the second bone turns clockwise as the limb folds. Soft never reaches into the rest pose, which must stay the picture.
        /// Stretch: the share by which the bones may lengthen when the target is too far away, 0.3 for up to 30%.</summary>
        public float Mix = 1, Soft, Stretch; public int Bend = 1, MixChannel;
        internal Node Node;
    }

    public sealed partial class Rig
    {
        public readonly List<Ik> Iks = new List<Ik>();

        void ReadIk(Node n)
        {
            var owner = new Dictionary<int, string>();
            foreach (var f in n.Fields())
            {
                if (!Name(f.Key, f.Value)) continue;
                var k = new Ik { Name = f.Key, Node = f.Value }; Iks.Add(k); // also when broken, so that tracks on its .mix do not add more errors
                ReadLimb(k, f.Value, owner);
            }
        }

        void ReadLimb(Ik k, Node n, Dictionary<int, string> owner)
        {
            Node bones = n["bones"], target = n["target"], bend = n["bend"]; var list = bones.Items();
            float soft = n["soft"].Num(0, 0, 10000), side = bend.Num(0); k.Mix = n["mix"].Num(1, 0, 1); k.Stretch = n["stretch"].Num(0, 0, 2); n.Done();
            if (bend.IsNum && side != 1 && side != -1) { bend.Error($"bend must be 1 or -1, got {side}", "1 turns the second bone clockwise as the limb folds; leave bend out to keep the side in the picture"); side = 0; }
            if (!bones.Exists || bones.IsArr && list.Count == 0) bones.Error("bones is required: one or two bone names, the one nearest the body first");
            if (list.Count > 2) bones.Error($"a limb has one or two bones, got {list.Count}", "use the two bones around the joint that bends, or a chain for a tail or a rope");
            if (!target.Exists) target.Error("target is required: the bone whose pivot the limb reaches for");
            if (list.Count == 0 || list.Count > 2) return;

            int a = IkBone(list[0]), b = list.Count == 2 ? IkBone(list[1]) : -1, t = target.Exists ? IkBone(target) : -1;
            if (a < 0 || list.Count == 2 && b < 0) return;
            if (b >= 0 && Bones[b].Parent != a)
            {
                int p = Bones[b].Parent; string an = Bones[a].Name, bn = Bones[b].Name;
                list[1].Error($"\"{bn}\" is not a child of \"{an}\"", Bones[a].Parent == b ? $"the bone nearest the body comes first: [\"{bn}\", \"{an}\"]" : p < 0 ? $"\"{bn}\" has no parent" : $"its parent is \"{Bones[p].Name}\""); return;
            }
            bool ok = true;
            foreach (var (i, at) in new[] { (a, list[0]), (b, list[list.Count - 1]) })
            {
                if (i < 0) continue;
                if (Bones[i].Volume != null) { at.Error($"\"{Bones[i].Name}\" has a volume, and IK cannot turn a bone with volume", "give the volume to the limb's parent, or leave it out"); ok = false; }
                if (Bones[i].Helper != null) { at.Error($"\"{Bones[i].Name}\" is a helper, which moves by itself", "use a bone from \"bones\" for the limb; a helper can be its target"); ok = false; }
                if (owner.TryGetValue(i, out var other)) { at.Error($"\"{Bones[i].Name}\" already belongs to the limb \"{other}\"", "a bone can follow only one target"); ok = false; } else owner[i] = k.Name;
            }
            if (t < 0 || !ok) return;
            for (int p = t; p >= 0; p = Bones[p].Parent)
            {
                if (p != a) continue;
                int top = a; while (Bones[top].Parent >= 0) top = Bones[top].Parent;
                target.Error(t == a || t == b ? $"\"{Bones[t].Name}\" is part of the limb itself" : $"\"{Bones[t].Name}\" moves with the limb, because it hangs from \"{Bones[Bones[t].Parent].Name}\"",
                    "the target needs a parent that the limb does not move" + (top == a ? ", or none" : $", like \"{Bones[top].Name}\"")); return;
            }
            k.First = a; k.Second = b; k.Target = t; Bones[a].Ik = k;
            RestLimb(k, n, (int)side, soft);
        }

        int IkBone(Node n)
        {
            string s = n.Str(); if (s == null) { if (!n.Exists) n.Error("a bone name is required"); return -1; }
            int i = Bones.FindIndex(x => x.Name == s); if (i >= 0 && Bones[i].Chain == null) return i;
            if (i >= 0 || Chains.Any(c => c.Name == s)) n.Error($"\"{s}\" is a chain, which moves by physics and cannot be used for IK", "use a bone from \"bones\"");
            else n.Error($"no bone named \"{s}\"", Names.Hint(s, Bones.Where(x => x.Chain == null).Select(x => x.Name)));
            return -1;
        }

        /// <summary>Which side the joint is on in the picture, and how much room soft has before the limb is straight.</summary>
        void RestLimb(Ik k, Node n, int bend, float soft)
        {
            var a = Bones[k.First]; var t = Bones[k.Target]; double dx = t.X - a.X, dy = t.Y - a.Y, d = Math.Sqrt(dx * dx + dy * dy);
            if (k.Second < 0)
            {
                if (d < 0.5) n["target"].Error($"\"{t.Name}\" is on the pivot of \"{a.Name}\", so there is no direction to aim in", "put the target where the bone points in the picture");
                if (bend != 0 || soft > 0) n.Warn("bend and soft do nothing on a limb with one bone");
                return;
            }
            var b = Bones[k.Second]; double ux = b.X - a.X, uy = b.Y - a.Y, vx = t.X - b.X, vy = t.Y - b.Y, u = Math.Sqrt(ux * ux + uy * uy), v = Math.Sqrt(vx * vx + vy * vy);
            k.Bend = bend == 0 ? 1 : bend;
            if (u < 0.5 || v < 0.5) { n.Warn(u < 0.5 ? $"\"{a.Name}\" and \"{b.Name}\" have the same pivot, so the limb cannot bend" : $"the target \"{t.Name}\" is on the pivot of \"{b.Name}\", so the limb cannot bend", "the target goes at the end of the limb: the wrist or the ankle"); return; }

            // the other side would move the joint in the picture itself, so a visible bend decides
            double cross = ux * vy - uy * vx, off = d < 0.01 ? 0 : Math.Abs(cross) / d; int seen = off < 0.005 ? 0 : cross > 0 ? 1 : -1;
            string Way(int side) { double x = side * dy, y = -side * dx; return Math.Abs(x) >= Math.Abs(y) ? x > 0 ? "right" : "left" : y > 0 ? "down" : "up"; }
            string Flip(int side) // a joint position that does bend to this side
            {
                double q = (ux * dx + uy * dy) / (d * d), o = side * Math.Max(off, 0.03 * d) / d;
                return $"\"{b.Name}\".at to about [{a.X + q * dx + o * dy:0.#}, {a.Y + q * dy - o * dx:0.#}]";
            }
            if (bend != 0 && seen != 0 && bend != seen)
                n["bend"].Error($"bend {bend} points the joint {Way(bend)}, but in the picture it is {off:0.##}px to the {Way(-bend)}", $"move {Flip(bend)}, or use bend {-bend}");
            if (bend == 0)
            {
                if (seen != 0) k.Bend = seen;
                if (seen == 0 || Math.Abs(Math.Atan2(cross, ux * vx + uy * vy)) < 3 * Math.PI / 180)
                    n.Warn($"the limb is almost straight in the picture, so the side it bends to is a guess: {k.Bend}, the joint points {Way(k.Bend)}",
                        $"set bend to {k.Bend}" + (d < 0.01 ? "" : seen == 0 ? $", or to {-k.Bend} for {Way(-k.Bend)}" : $"; for {Way(-k.Bend)}, move {Flip(-k.Bend)} and set bend to {-k.Bend}"));
            }
            double room = Math.Max(0, u + v - d); k.Soft = (float)Math.Min(soft, room);
            if (soft > 0 && room < 0.9 * soft) n["soft"].Warn($"soft is cut to {room:0.##}px: the limb is that close to straight in the picture, which must not change", $"move \"{b.Name}\".at further {Way(k.Bend)} for more");
        }

        /// <summary>Parents first, a target with everything above it before the limb that reaches for it, what carries a path before the first bone on it, and what a helper follows before the helper.</summary>
        void OrderBones()
        {
            var order = new List<int>(); var done = new bool[Bones.Count]; var path = new List<int>();
            bool Visit(int i)
            {
                if (done[i]) return true;
                int loop = path.IndexOf(i); path.Add(i);
                if (loop >= 0)
                {
                    for (int q = loop; q + 1 < path.Count; q++)
                    {
                        var h = Bones[path[q]].Helper; if (h == null || Bones[path[q]].Parent == path[q + 1]) continue;
                        h.Node.Error(path.Count - loop == 2 ? "a helper cannot follow itself" : "this helper waits for itself: " + string.Join(", ", Enumerable.Range(loop, path.Count - loop - 1).Select(e => $"\"{Bones[path[e]].Name}\" needs \"{Bones[path[e + 1]].Name}\"")),
                            "follow only bones that neither hang from this helper nor follow it"); return false;
                    }
                    if (PathLoop(path.GetRange(loop, path.Count - loop))) return false;
                    var limbs = new List<Ik>(); for (int q = loop; q + 1 < path.Count; q++) { var k = Bones[path[q]].Ik; if (k != null && k.Target == path[q + 1]) limbs.Add(k); }
                    limbs[0].Node["target"].Error("limbs wait for each other: " + string.Join(", ", limbs.Select((k, q) => $"\"{k.Name}\" reaches for \"{Bones[k.Target].Name}\", which moves with \"{limbs[(q + 1) % limbs.Count].Name}\"")),
                        "put one of these targets under a bone that none of these limbs moves"); return false;
                }
                if (Bones[i].Parent >= 0 && !Visit(Bones[i].Parent) || Bones[i].Ik != null && !Visit(Bones[i].Ik.Target)) return false;
                if (Bones[i].Helper != null) foreach (int k in Bones[i].Helper.Needs) if (!Visit(k)) return false;
                if (Bones[i].Path != null && Bones[i].PathLink == 0) foreach (int k in Bones[i].Path.Needs) if (!Visit(k)) return false;
                path.RemoveAt(path.Count - 1); done[i] = true; order.Add(i); return true;
            }
            for (int i = 0; i < Bones.Count; i++) if (!Visit(i)) return;
            Order = order.ToArray();
        }
    }
}
