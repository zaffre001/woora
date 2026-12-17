// Turns IK limbs so that they reach their targets.
using System;

namespace Skel2D
{
    public sealed partial class Skel
    {
        float[] ikTurn; // extra turn of each bone in radians, on top of its own rot channel
        float[] ikFull; // the same before mix, remembered from the last pose
        float[] ikOver; // by first bone: how far the target is past full stretch
        void StartIk() { int n = Rig.Bones.Count; ikTurn = new float[n]; ikFull = new float[n]; ikOver = new float[n]; }

        /// <summary>Canvas pixels between the target and the furthest point the limb can reach; 0 when it is within reach, turned off, or only aims.</summary>
        public float OutOfReach(Ik k) => Math.Max(0, ikOver[k.First]);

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
            manual[c + 1] += (float)dx; manual[c + 2] += (float)dy;
        }

        /// <summary>A canvas offset as the bone's parent sees it. False when the parent is squashed flat.</summary>
        bool IntoParent(Bone b, ref double dx, ref double dy)
        {
            if (b.Parent < 0) return true;
            var m = World[b.Parent]; double det = (double)m.A * m.D - (double)m.C * m.B, x = dx, y = dy; if (Math.Abs(det) < 1e-9) return false;
            dx = (m.D * x - m.C * y) / det; dy = (m.A * y - m.B * x) / det; return true;
        }

        /// <summary>Called when the limb's first bone is about to be posed; its pivot is at (gx, gy).</summary>
        void SolveIk(Ik k, float gx, float gy)
        {
            int i = k.First, j = k.Second, c = i * Rig.PerBone; var a = Rig.Bones[i]; var t = Rig.Bones[k.Target];
            ikTurn[i] = ikOver[i] = 0; if (j >= 0) ikTurn[j] = 0;
            float mix = Math.Min(1, Math.Max(0, k.Mix + Channels[k.MixChannel]));
            if (mix == 0 || !primed) { ikFull[i] = 0; if (j >= 0) ikFull[j] = 0; } // start again from the shorter way
            if (mix == 0) return;
            // the limb turns inside its parent's space, where a stretched parent is no longer stretched
            double dx = (double)World[t.Index].X(t.X, t.Y) - gx, dy = (double)World[t.Index].Y(t.X, t.Y) - gy, far = Math.Sqrt(dx * dx + dy * dy);
            if (!IntoParent(a, ref dx, ref dy)) return;
            // the end is the target's place in the picture, fixed to the last bone. (wx, wy): pivot to end before the first bone turns
            double sx = 1 + Channels[c + 3], sy = 1 + Channels[c + 4], d = Math.Sqrt(dx * dx + dy * dy), wx = t.X - a.X, wy = t.Y - a.Y;
            if (j >= 0)
            {
                var b = Rig.Bones[j]; int e = j * Rig.PerBone;
                var l = new Limb
                {
                    Sx = sx, Sy = sy, Ux = b.X + Channels[e + 1] - a.X, Uy = b.Y + Channels[e + 2] - a.Y,
                    Vx = (1 + Channels[e + 3]) * (t.X - b.X), Vy = (1 + Channels[e + 4]) * (t.Y - b.Y)
                };
                double r = l.Solve(d, k.Bend, k.Soft, out double over), s = Math.Sin(r), q = Math.Cos(r);
                Turn(j, r, Own(j), mix); if (d > 0) ikOver[i] = (float)(over * far / d);
                wx = l.Ux + q * l.Vx - s * l.Vy; wy = l.Uy + s * l.Vx + q * l.Vy;
            }
            wx *= sx; wy *= sy;
            // with the target on the pivot every direction is as good, so the last one stays
            if (d > 1e-5 && wx * wx + wy * wy > 1e-10) Turn(i, Math.Atan2(wx * dy - wy * dx, wx * dx + wy * dy), Own(i), mix); else ikTurn[i] = mix * ikFull[i];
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

            /// <summary>The turn of the second bone that puts the end at distance d, or as near to it as the limb gets. over: how far d is past full stretch.</summary>
            public double Solve(double d, int bend, double soft, out double over)
            {
                double u = Math.Sqrt(Ux * Ux + Uy * Uy), v = Math.Sqrt(Vx * Vx + Vy * Vy), s = Math.Max(Math.Abs(Sx), Math.Abs(Sy)), far = s * (u + v), near = s * Math.Abs(u - v);
                if (s * u * v < 1e-6) { over = d - far; return 0; } // no joint to bend
                double open = Math.Atan2(Vx * Uy - Vy * Ux, Vx * Ux + Vy * Uy), shut = open + bend * Math.PI; // straight, and folded back
                bool uneven = Math.Abs(Sx - Sy) > 1e-7; // stretched along one axis, the longest pose is not quite the straight one
                if (uneven) { open = Peak(open, 1); shut = Peak(shut, -1); far = Math.Sqrt(Reach(open, out _, out _)); near = Math.Sqrt(Reach(shut, out _, out _)); }
                over = d - far; soft = Math.Min(soft, far - near);
                // the knee would snap straight at the very end; from here on the end falls behind the target instead
                if (soft > 1e-6 && over > -soft) d = far - soft * Math.Exp(-(over + soft) / soft);
                d = Math.Min(far, Math.Max(near, d)); double ff = far * far, nn = near * near, dd = d * d;
                if (ff - nn < 1e-12) return open;
                double t = open + (shut - open) / Math.PI * Math.Acos(Math.Min(1, Math.Max(-1, (2 * dd - ff - nn) / (ff - nn)))); // law of cosines
                if (!uneven) return t;
                for (int n = 0; n < 40; n++) // from a close first guess: Newton, kept between the two ends
                {
                    double e = Reach(t, out var slope, out _) - dd; if (Math.Abs(e) < 1e-11 * ff) break;
                    if (e > 0) open = t; else shut = t;
                    double to = slope == 0 ? open : t - e / slope; t = (to - open) * (to - shut) < 0 ? to : (open + shut) / 2;
                }
                return t;
            }
        }
    }
}
