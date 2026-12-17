// Turns IK limbs so that they reach their targets.
using System;

namespace Woora
{
    public sealed partial class Skel
    {
        float[] ikTurn; // extra turn of each bone in radians, on top of its own rot channel
        float[] ikFull; // the same before mix, remembered from the last pose
        float[] ikOver; // by first bone: how far the target is past full stretch
        Longer[] longer;
        Mat[] frame; // turn and size of each bone before it lengthens. What hangs from it takes these from here, and its place from World
        void StartIk() { int n = Rig.Bones.Count; ikTurn = new float[n]; ikFull = new float[n]; ikOver = new float[n]; longer = new Longer[n]; frame = new Mat[n]; }

        /// <summary>How much longer a limb's bone is now, as a share, and the way it runs in the picture.</summary>
        struct Longer { public float Share, X, Y; }

        /// <summary>Canvas pixels between the target and the furthest point the limb can reach; 0 when it is within reach, turned off, or only aims.
        /// For a limb with stretch, the furthest point is the one it reaches at its full length.</summary>
        public float OutOfReach(Ik k) => Math.Max(0, ikOver[k.First]);

        /// <summary>How much longer than in the picture the limb is now: 0.2 is 20%. Never more than its stretch.</summary>
        public float Lengthened(Ik k) => longer[k.First].Share;

        /// <summary>Put a bone's pivot on a canvas point by setting its x and y, on top of the clip. Like Set(), it shows from the next Update.
        /// The clip then moves on from there; to pin a bone that a clip moves as well, call Update(dt), MoveTo(...), Update(0) every frame.</summary>
        public void MoveTo(string bone, float x, float y)
        {
            Bone b = null; foreach (var q in Rig.Bones) if (q.Name == bone) { b = q; break; }
            if (b == null || b.Chain != null) throw new ArgumentException(b != null ? $"\"{bone}\" is a chain bone, which moves by physics" : $"no bone named \"{bone}\". {Names.Hint(bone, Rig.Bones.ConvertAll(q => q.Name))}");
            Refresh(); // so that the parent and this bone include every Set() made since the last pose
            double dx = (double)x - World[b.Index].X(b.X, b.Y), dy = (double)y - World[b.Index].Y(b.X, b.Y);
            if (!IntoParent(b, ref dx, ref dy)) return;
            int c = b.Index * Rig.PerBone;
            if (!live[b.Index]) manual[c + 1] = manual[c + 2] = 0; // it does not move yet, so calls must not add up
            else if (b.Path != null) FromPath(b, x, y, ref dx, ref dy);
            manual[c + 1] += (float)dx; manual[c + 2] += (float)dy;
        }

        /// <summary>A canvas offset as the bone's parent sees it. False when the parent is squashed flat. In World this gives the bone's x and y,
        /// in frame a way and a distance that a lengthened parent does not distort.</summary>
        bool IntoParent(Bone b, ref double dx, ref double dy, Mat[] space = null)
        {
            if (b.Parent < 0) return true;
            var m = (space ?? World)[b.Parent]; double det = (double)m.A * m.D - (double)m.C * m.B, x = dx, y = dy; if (Math.Abs(det) < 1e-9) return false;
            dx = (m.D * x - m.C * y) / det; dy = (m.A * y - m.B * x) / det; return true;
        }

        /// <summary>Called when the limb's first bone is about to be posed; its pivot is at (gx, gy).</summary>
        void SolveIk(Ik k, float gx, float gy)
        {
            int i = k.First, j = k.Second, c = i * Rig.PerBone; var a = Rig.Bones[i]; var t = Rig.Bones[k.Target];
            ikTurn[i] = ikOver[i] = longer[i].Share = 0; if (j >= 0) ikTurn[j] = longer[j].Share = 0;
            float mix = Math.Min(1, Math.Max(0, k.Mix + Channels[k.MixChannel]));
            if (mix == 0 || !primed) { ikFull[i] = 0; if (j >= 0) ikFull[j] = 0; } // start again from the shorter way
            if (mix == 0) return;
            // the limb turns inside its parent's space, where a stretched parent is no longer stretched
            double dx = (double)World[t.Index].X(t.X, t.Y) - gx, dy = (double)World[t.Index].Y(t.X, t.Y) - gy, far = Math.Sqrt(dx * dx + dy * dy);
            if (!IntoParent(a, ref dx, ref dy, frame)) return;
            // the end is the target's place in the picture, fixed to the last bone. (wx, wy): pivot to end before the first bone turns
            double sx = 1 + Channels[c + 3], sy = 1 + Channels[c + 4], d = Math.Sqrt(dx * dx + dy * dy), wx = t.X - a.X, wy = t.Y - a.Y, over = 0, more = 0;
            if (j >= 0)
            {
                var b = Rig.Bones[j]; int e = j * Rig.PerBone;
                var l = new Limb
                {
                    Sx = sx, Sy = sy, Ux = b.X + Channels[e + 1] - a.X, Uy = b.Y + Channels[e + 2] - a.Y,
                    Vx = (1 + Channels[e + 3]) * (t.X - b.X), Vy = (1 + Channels[e + 4]) * (t.Y - b.Y)
                };
                double r = l.Solve(d, k.Bend, k.Soft, k.Stretch, out over, out more), s = Math.Sin(r), q = Math.Cos(r);
                Turn(j, r, Own(j), mix); Grow(i, mix * more, l.Ux, l.Uy); Grow(j, mix * more, t.X - b.X, t.Y - b.Y);
                wx = l.Ux + q * l.Vx - s * l.Vy; wy = l.Uy + s * l.Vx + q * l.Vy;
            }
            wx *= sx; wy *= sy;
            if (j < 0 && k.Stretch > 0) { double len = Math.Sqrt(wx * wx + wy * wy); more = Missing(d, len, k.Stretch); over = d - len * (1 + k.Stretch); Grow(i, mix * more, t.X - a.X, t.Y - a.Y); }
            if (d > 0) ikOver[i] = (float)(over * far / d);
            // with the target on the pivot every direction is as good, so the last one stays
            if (d > 1e-5 && wx * wx + wy * wy > 1e-10) Turn(i, Math.Atan2(wx * dy - wy * dx, wx * dx + wy * dy), Own(i), mix); else ikTurn[i] = mix * ikFull[i];
        }

        void Grow(int i, double share, double x, double y)
        {
            double d = Math.Sqrt(x * x + y * y); if (share > 0 && d > 1e-6) longer[i] = new Longer { Share = (float)share, X = (float)(x / d), Y = (float)(y / d) };
        }

        /// <summary>The share that a length lacks to get to d, up to most.</summary>
        static double Missing(double d, double length, double most) => d <= length || length < 1e-9 ? 0 : Math.Min(most, d / length - 1);

        /// <summary>Draws a limb's bone longer, not wider. All its points move along it in proportion to their distance from the pivot, the joint and the end with them.
        /// A helper that rounds off a fold is the middle of the limb's own picture, so it gains the mean of what the bones on both sides gain.</summary>
        void Lengthen(Bone b, ref Mat m)
        {
            var l = longer[b.Index]; var h = b.Helper;
            if (l.Share != 0) { float x = l.Share * (m.A * l.X + m.C * l.Y), y = l.Share * (m.B * l.X + m.D * l.Y); m.A += x * l.X; m.B += y * l.X; m.C += x * l.Y; m.D += y * l.Y; }
            else if (h != null && h.Fade > 0 && FoldGains(b, out var p, out var q))
            {
                float w = 0.5f * HelperMixOf(b); m.A += w * (p.A + q.A); m.B += w * (p.B + q.B); m.C += w * (p.C + q.C); m.D += w * (p.D + q.D);
            }
        }

        /// <summary>What lengthening adds to the matrices of the two bones that meet at a fold. False when there is nothing.</summary>
        bool FoldGains(Bone b, out Mat before, out Mat after)
        {
            Mat Gain(int i) { Mat w = World[i], f = frame[i]; return new Mat { A = w.A - f.A, B = w.B - f.B, C = w.C - f.C, D = w.D - f.D }; }
            int p = b.Parent, k = b.Helper.Bend; before = after = default; if (k < 0 || longer[k].Share == 0 && (p < 0 || longer[p].Share == 0)) return false;
            if (p >= 0) before = Gain(p); after = Gain(k); return true;
        }

        /// <summary>The corners of the fold's curve are the pivot and a quarter of the fade along each bone. Where the bones are longer these are further out, which
        /// moves the helper. (x, y): its way so far, in canvas pixels, with the parent's lengthening on the turned part, where it does not belong.</summary>
        void LengthenFold(Bone b, float mix, float parentRot, ref double x, ref double y)
        {
            if (!FoldGains(b, out var p, out var k)) return;
            var h = b.Helper; float turn = mix * (rot[h.Bend] - parentRot), s = MathF.Sin(turn), c = MathF.Cos(turn), q = h.Fade / 4, fx = c * h.Dx - s * h.Dy - h.Dx, fy = s * h.Dx + c * h.Dy - h.Dy;
            x += q * (mix * (k.X(h.Dx, h.Dy) - p.X(h.Dx, h.Dy)) - p.X(fx, fy)); y += q * (mix * (k.Y(h.Dx, h.Dy) - p.Y(h.Dx, h.Dy)) - p.Y(fx, fy));
        }

        double Own(int i) => Channels[i * Rig.PerBone] * (Math.PI / 180);

        /// <summary>Turn a bone from one angle towards another, the shorter way round. A limb that has passed the half turn keeps
        /// its way up to three quarters: flipping there would throw a half mixed arm, or a sleeve on it, to the other side.</summary>
        void Turn(int i, double to, double from, float mix)
        {
            const double Round = 2 * Math.PI; double d = to - from;
            d -= Round * Math.Round((d - ikFull[i]) / Round); if (Math.Abs(d) > 0.75 * Round) d -= Round * Math.Round(d / Round);
            ikFull[i] = (float)d; ikTurn[i] = (float)(mix * d);
        }

        /// <summary>Two bones before the first one turns: U to the joint, V from the joint to the end, and the first bone's scale on both.</summary>
        struct Limb
        {
            public double Sx, Sy, Ux, Uy, Vx, Vy;

            /// <summary>Squared distance from the pivot to the end when the second bone turns by t, with its first and second derivative.</summary>
            double Reach(double t, out double slope, out double curve)
            {
                double s = Math.Sin(t), c = Math.Cos(t), vx = c * Vx - s * Vy, vy = s * Vx + c * Vy, x = Sx * (Ux + vx), y = Sy * (Uy + vy), dx = -Sx * vy, dy = Sy * vx;
                slope = 2 * (x * dx + y * dy); curve = 2 * (dx * dx + dy * dy - x * Sx * vx - y * Sy * vy); return x * x + y * y;
            }

            /// <summary>The turn near t where the limb is longest (way 1) or shortest (way -1).</summary>
            double Peak(double t, int way)
            {
                for (int n = 0; n < 12; n++)
                {
                    Reach(t, out var slope, out var curve);
                    double step = curve * way < 0 ? -slope / curve : way * Math.Sign(slope) * 0.3; t += Math.Min(0.5, Math.Max(-0.5, step));
                    if (Math.Abs(step) < 1e-10) break;
                }
                return t;
            }

            /// <summary>How far the end gets towards d. The knee would snap straight at the very end, so within soft of it the end falls behind instead.</summary>
            static double Slow(double d, double far, double soft) { double over = d - far; return soft > 1e-6 && over > -soft ? far - soft * Math.Exp(-(over + soft) / soft) : Math.Min(far, d); }

            /// <summary>The turn of the second bone that puts the end at distance d, or as near to it as the limb gets. over: how far d is past full stretch.
            /// longer: the share that both bones lengthen by, up to stretch. Then the limb is the same shape, only larger, and so is its reach.</summary>
            public double Solve(double d, int bend, double soft, double stretch, out double over, out double longer)
            {
                double u = Math.Sqrt(Ux * Ux + Uy * Uy), v = Math.Sqrt(Vx * Vx + Vy * Vy), s = Math.Max(Math.Abs(Sx), Math.Abs(Sy)), far = s * (u + v), near = s * Math.Abs(u - v);
                if (s * u * v < 1e-6) { if (stretch > 0) far = Math.Sqrt(Reach(0, out _, out _)); over = d - far * (1 + stretch); longer = Missing(d, far, stretch); return 0; } // no joint to bend
                double open = Math.Atan2(Vx * Uy - Vy * Ux, Vx * Ux + Vy * Uy), shut = open + bend * Math.PI; // straight, and folded back
                bool uneven = Math.Abs(Sx - Sy) > 1e-7; // stretched along one axis, the longest pose is not quite the straight one
                if (uneven) { open = Peak(open, 1); shut = Peak(shut, -1); far = Math.Sqrt(Reach(open, out _, out _)); near = Math.Sqrt(Reach(shut, out _, out _)); }
                over = d - far * (1 + stretch); soft = Math.Min(soft, far - near); longer = 0; double to = d, full = 1 + stretch; d = Slow(d, far, soft);
                // The joint opens as it does without stretch, and lengthening makes up for what the end falls behind. The end goes where a limb larger by
                // all of stretch would put it: on the target until soft begins for that one, then slowing down the same way. With soft, neither Slow nor
                // its slope jumps (where it begins they are d and 1), so joint, end and length, a quotient of two such ways, have no jump and no kink
                if (stretch > 0 && to > far - soft && d > 1e-9) longer = Math.Min(stretch, Math.Max(0, full * Slow(to / full, far, soft) / d - 1));
                d = Math.Min(far, Math.Max(near, d)); double ff = far * far, nn = near * near, dd = d * d;
                if (ff - nn < 1e-12) return open;
                double t = open + (shut - open) / Math.PI * Math.Acos(Math.Min(1, Math.Max(-1, (2 * dd - ff - nn) / (ff - nn)))); // law of cosines
                if (!uneven) return t;
                for (int n = 0; n < 40; n++) // from a close first guess: Newton, kept between the two ends
                {
                    double e = Reach(t, out var slope, out _) - dd; if (Math.Abs(e) < 1e-11 * ff) break;
                    if (e > 0) open = t; else shut = t;
                    double next = slope == 0 ? open : t - e / slope; t = (next - open) * (next - shut) < 0 ? next : (open + shut) / 2;
                }
                return t;
            }
        }
    }
}
