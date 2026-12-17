// Command line side of IK.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Skel2D.Cli
{
    static partial class Program
    {
        static object InfoIk() => rig.Iks.Select(k =>
        {
            Bone a = rig.Bones[k.First], t = rig.Bones[k.Target], b = k.Second < 0 ? null : rig.Bones[k.Second]; string ch = k.Name + ".mix";
            float Len(Bone p, Bone q) => MathF.Round(Dist(new[] { p.X, p.Y }, new[] { q.X, q.Y }) * 10) / 10;
            if (b == null) return (object)new { name = k.Name, bones = new[] { a.Name }, target = t.Name, does = "aims", stretch = k.Stretch, mix = k.Mix, channels = ch };
            return new { name = k.Name, bones = new[] { a.Name, b.Name }, target = t.Name, does = "reaches", lengths = new[] { Len(a, b), Len(b, t) }, distance = Len(a, t), bend = k.Bend, soft = k.Soft, stretch = k.Stretch, mix = k.Mix, channels = ch };
        }).ToList();

        /// <summary>add(path, message, hint)</summary>
        static void CheckIk(Action<string, string, string> add, Skin[] fit)
        {
            if (rig.Iks.Count == 0) return;
            foreach (var c in rig.Clips.Values)
            {
                var s = Dressed(fit); s.Play(c.Name); s.Settle(); int n = Math.Max(24, (int)MathF.Ceiling(c.Length * 30)); var far = new float[rig.Iks.Count]; var when = new float[far.Length];
                for (int f = 0; f <= n; f++)
                {
                    if (f > 0) s.Update(c.Length / n);
                    for (int i = 0; i < far.Length; i++) { float d = s.OutOfReach(rig.Iks[i]); if (d > far[i]) { far[i] = d; when[i] = c.Length * f / n; } }
                }
                for (int i = 0; i < far.Length; i++)
                    if (far[i] > 0.5f) add($"clips.{c.Name}", $"limb \"{rig.Iks[i].Name}\" is too short for its target \"{rig.Bones[rig.Iks[i].Target].Name}\": {far[i]:0.0}px out of reach at {when[i]:0.00}s" + (rig.Iks[i].Stretch > 0 ? $", even {rig.Iks[i].Stretch * 100:0.#}% longer" : ""),
                        $"move \"{rig.Bones[rig.Iks[i].Target].Name}\" less, or bring \"{rig.Bones[rig.Iks[i].First].Name}\" closer to it, for example by lowering the hips, or {(rig.Iks[i].Stretch > 0 ? "raise its stretch" : "let the limb lengthen with stretch, like \"stretch\": 0.2")}");
            }
        }

        /// <summary>X and Y turn canvas pixels into picture pixels.</summary>
        static void OverlayIk(Pen pen, Skel s, Func<float, float> X, Func<float, float> Y)
        {
            foreach (var k in rig.Iks)
            {
                if (!s.Active(k)) continue; // belongs to other clothes
                Bone a = rig.Bones[k.First], t = rig.Bones[k.Target], last = k.Second < 0 ? a : rig.Bones[k.Second];
                float mix = Math.Min(1, Math.Max(0, k.Mix + s.Channels[k.MixChannel])), ink = 0.35f + 0.65f * mix; uint limb = 0xFF2D87, goal = 0x00A651; // pale when it is turned off
                float[] P(Bone b, float x, float y) => new[] { X(s.World[b.Index].X(x, y)), Y(s.World[b.Index].Y(x, y)) };
                void Bar(float[] p, float[] q) { pen.Line(p[0], p[1], q[0], q[1], 0xFFFFFF, 7, 0.85f * ink); pen.Line(p[0], p[1], q[0], q[1], limb, 3.5f, ink); }
                float[] root = P(a, a.X, a.Y), joint = P(last, last.X, last.Y), end = P(last, t.X, t.Y), to = P(t, t.X, t.Y);
                float gap = Dist(end, to); // dots from the end to a target that it does not reach
                for (float d = 4; d < gap - 2; d += 7) pen.Circle(end[0] + (to[0] - end[0]) * d / gap, end[1] + (to[1] - end[1]) * d / gap, 1.6f, goal);
                if (k.Second >= 0) Bar(root, joint); Bar(joint, end);
                pen.Circle(root[0], root[1], 6, 0xFFFFFF); pen.Circle(root[0], root[1], 4.5f, limb, ink);
                if (k.Second >= 0) { pen.Circle(joint[0], joint[1], 8, limb, ink); pen.Circle(joint[0], joint[1], 4.5f, 0xFFFFFF); }
                foreach (var (w, col) in new[] { (5f, 0xFFFFFFu), (2.5f, goal) })
                {
                    pen.Line(to[0] - 12, to[1], to[0] + 12, to[1], col, w); pen.Line(to[0], to[1] - 12, to[0], to[1] + 12, col, w);
                    for (int i = 0; i < 24; i++) { float u = i * MathF.PI / 12, v = (i + 1) * MathF.PI / 12; pen.Line(to[0] + 8 * MathF.Cos(u), to[1] + 8 * MathF.Sin(u), to[0] + 8 * MathF.Cos(v), to[1] + 8 * MathF.Sin(v), col, w - 0.5f); }
                }
                float longer = s.Lengthened(k); pen.Text(to[0] + 15, to[1] - 7, k.Name + (mix == 1 ? "" : $" mix {mix:0.##}") + (longer < 0.005f ? "" : $" +{longer * 100:0}%"), goal, 2, 0xFFFFFF);
            }
        }
    }
}
