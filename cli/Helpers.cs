// Command line side of helper joints.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Woora.Cli
{
    static partial class Program
    {
        static string Shares(List<(int bone, float share)> l) => l.Count == 0 ? null : string.Join(", ", l.Select(p => $"{rig.Bones[p.bone].Name} {p.share:0.###}"));
        static object InfoHelpers() => rig.Helpers.Select(h => new
        {
            name = rig.Bones[h.Bone].Name, parent = rig.Bones[h.Bone].Parent < 0 ? null : rig.Bones[rig.Bones[h.Bone].Parent].Name,
            place = Shares(h.Place), rotate = Shares(h.Rotate), aim = h.Aim < 0 ? null : rig.Bones[h.Aim].Name, bend = h.Bend < 0 ? null : rig.Bones[h.Bend].Name,
            react = h.React.Select(r => (r.From == Measure.Distance ? $"distance {rig.Bones[r.A].Name}-{rig.Bones[r.B].Name}" : $"{rig.Bones[r.A].Name}.{r.From.ToString().ToLowerInvariant()}") + " -> " + Rig.BoneChannels[r.To]),
            spring = h.Spring != null, channels = string.Join(" ", Rig.HelperChannels(h))
        }).ToList();

        /// <summary>add(path, message, hint)</summary>
        static void CheckHelpers(HashSet<string> bound, Action<string, string, string> add)
        {
            foreach (var h in rig.Helpers)
            {
                var b = rig.Bones[h.Bone]; if (bound.Contains(b.Name)) continue;
                if (rig.Bones.Any(x => x.Parent == h.Bone || x.Ik != null && x.Ik.Target == h.Bone) || rig.Helpers.Any(x => x.Needs.Contains(h.Bone)) || rig.Paths.Any(x => x.Needs.Contains(h.Bone))) continue; // others compute from it
                add("helpers." + b.Name, "no layer is bound to this helper and no bone uses it", "add it to the zones of a layer");
            }
        }

        /// <summary>A ring on every helper, and dots to the bones it follows. X and Y turn canvas pixels into picture pixels.</summary>
        static void OverlayHelpers(Pen pen, Skel s, Func<float, float> X, Func<float, float> Y)
        {
            foreach (var h in rig.Helpers)
            {
                if (!s.Active(rig.Bones[h.Bone])) continue; // belongs to other clothes
                var b = rig.Bones[h.Bone]; float[] P(Bone q) => new[] { X(s.World[q.Index].X(q.X, q.Y)), Y(s.World[q.Index].Y(q.X, q.Y)) }; var at = P(b); const uint ink = 0x7A3CFF;
                foreach (int k in h.Needs) { var to = P(rig.Bones[k]); float d = Dist(at, to); for (float u = 10; u < d; u += 7) pen.Circle(at[0] + (to[0] - at[0]) * u / d, at[1] + (to[1] - at[1]) * u / d, 1.4f, ink, 0.7f); }
                pen.Circle(at[0], at[1], 9, 0xFFFFFF); pen.Circle(at[0], at[1], 7.5f, ink); pen.Circle(at[0], at[1], 4, 0xFFFFFF); pen.Text(at[0] + 11, at[1] - 7, b.Name, ink, 2, 0xFFFFFF);
            }
        }
    }
}
