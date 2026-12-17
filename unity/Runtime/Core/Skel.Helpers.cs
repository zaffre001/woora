// Poses helper joints: measure the bones they need, then place, turn, stretch and shake them.
using System;

namespace Skel2D
{
    public sealed partial class Skel
    {
        // Where the soft mass is from the pivot, inside the parent's turn; its speed is the one left over after the pivot's own
        float[] softX, softY, softVx, softVy, prevSoftX, prevSoftY;
        float[] facing; // angle of the parent in the world at the last step
        void StartHelpers()
        {
            int n = Rig.Helpers.Count == 0 ? 0 : Rig.Bones.Count; float[] New() => new float[n];
            softX = New(); softY = New(); softVx = New(); softVy = New(); prevSoftX = New(); prevSoftY = New(); facing = New();
        }

        /// <summary>What a helper adds to its own channels. Long and Wide: share of its size along and across the way it points.</summary>
        struct Aid { public float Rot, Sx, Sy, Long, Wide, Ux, Uy; }

        float HelperMixOf(Bone b) => Math.Min(1, Math.Max(0, 1 + Channels[b.Index * Rig.PerBone + Rig.HelperMix]));

        /// <summary>(gx, gy) is where the parent and the helper's own channels put the pivot; it moves to where the helper wants it.</summary>
        Aid Assist(Bone b, bool simulate, float blend, float parentRot, ref float gx, ref float gy)
        {
            var h = b.Helper; int i = b.Index; var o = new Aid(); float mix = HelperMixOf(b); ikTurn[i] = 0; if (mix == 0 || !primed) ikFull[i] = 0;
            if (!live[i]) return o; // Mute has set mix to -1
            if (mix > 0)
            {
                double x = 0, y = 0, turn = 0; // the pivot's way in the parent's space; degrees
                foreach (var r in h.React)
                {
                    float v = mix * r.Eval(Measured(r, b));
                    switch (r.To) { case 0: turn += v; break; case 1: x += v; break; case 2: y += v; break; case 3: o.Sx += v; break; default: o.Sy += v; break; }
                }
                if (h.Bend >= 0 && h.Fade > 0) Fold(h, mix * (rot[h.Bend] - parentRot), ref x, ref y, ref o);
                if (b.Parent >= 0) { var q = World[b.Parent]; double s = q.A * x + q.C * y; y = q.B * x + q.D * y; x = s; }
                if (h.Bend >= 0 && h.Fade > 0) LengthenFold(b, mix, parentRot, ref x, ref y);
                foreach (var (k, share) in h.Place)
                {
                    if (k == b.Parent) continue; // goes nowhere as the parent sees it
                    Followed(b, k, out var dx, out var dy); x += mix * share * dx; y += mix * share * dy;
                }
                gx += (float)x; gy += (float)y;
                float part = 0; foreach (var (k, share) in h.Rotate) part += share * (rot[k] - parentRot);
                o.Rot += mix * part;
                if (h.Spring != null) Wobble(b, simulate, blend, parentRot, mix, ref gx, ref gy);
                if (h.Aim >= 0) Point(b, h, mix, gx, gy, ref o);
                o.Rot += (float)(turn * (Math.PI / 180));
            }
            else if (h.Spring != null) Wobble(b, simulate, blend, parentRot, 0, ref gx, ref gy); // goes on underneath
            return o;
        }

        /// <summary>How far bone k's pivot is from where the helper's parent alone would have carried it, in canvas pixels.</summary>
        void Followed(Bone b, int k, out float dx, out float dy)
        {
            var t = Rig.Bones[k]; float x = t.X, y = t.Y; int p = b.Parent;
            if (p >= 0)
            {
                var v = Rig.Bones[p].Volume; if (v != null) Shift(p, t.X, t.Y, b.Depth.At(v, t.X, t.Y), ref x, ref y);
                float s = World[p].X(x, y); y = World[p].Y(x, y); x = s;
            }
            dx = World[k].X(t.X, t.Y) - x; dy = World[k].Y(t.X, t.Y) - y;
        }

        /// <summary>What the bone really does, with IK and springs, not what its channels say. 0 in the picture.</summary>
        float Measured(Reaction r, Bone b)
        {
            var a = Rig.Bones[r.A]; int p = a.Parent;
            if (r.From == Measure.Rot) return (rot[r.A] - (p < 0 ? 0 : rot[p])) * (180 / MathF.PI);
            if (r.From == Measure.Turn || r.From == Measure.Nod) return Channels[r.A * Rig.PerBone + (r.From == Measure.Turn ? 5 : 6)];
            double x = World[r.A].X(a.X, a.Y), y = World[r.A].Y(a.X, a.Y);
            if (r.From == Measure.Distance) // as the helper's parent sees it, so that a figure drawn larger measures the same
            {
                var c = Rig.Bones[r.B]; x -= World[r.B].X(c.X, c.Y); y -= World[r.B].Y(c.X, c.Y); if (!IntoParent(b, ref x, ref y, frame)) return 0;
                double u = a.X - c.X, v = a.Y - c.Y; return (float)(Math.Sqrt(x * x + y * y) - Math.Sqrt(u * u + v * v));
            }
            if (p >= 0) { x -= World[p].X(a.X, a.Y); y -= World[p].Y(a.X, a.Y); if (!IntoParent(a, ref x, ref y)) return 0; } else { x -= a.X; y -= a.Y; }
            return (float)(r.From == Measure.X ? x : y);
        }

        /// <summary>Rounds off a fold. The limb's weights are those of a quadratic Bezier curve, (1-u)^2, 2u(1-u), u^2, so this one placement of the
        /// middle turns the line through the pivot into the curve that leaves one bone and meets the other along their own directions.</summary>
        static void Fold(Helper h, float turn, ref double x, ref double y, ref Aid o)
        {
            float s = MathF.Sin(turn), c = MathF.Cos(turn), half = MathF.Min(MathF.Abs(turn), 2.8f) / 2, sh = MathF.Sin(half), ch = MathF.Cos(half), q = h.Fade / 4;
            x += q * (c * h.Dx - s * h.Dy - h.Dx); y += q * (s * h.Dx + c * h.Dy - h.Dy);
            o.Rot = turn / 2; o.Ux = h.Dx; o.Uy = h.Dy; o.Long = ch - 1;
            // the far side would fall short of its arc by what the turn and the curve take away from it
            float side = h.Dx * h.My - h.Dy * h.Mx; if (Math.Abs(side) > 1 && side * turn < 0) o.Wide = 1 - ch + q * sh / Math.Abs(side);
        }

        void Point(Bone b, Helper h, float mix, float gx, float gy, ref Aid o)
        {
            var t = Rig.Bones[h.Aim]; double dx = (double)World[h.Aim].X(t.X, t.Y) - gx, dy = (double)World[h.Aim].Y(t.X, t.Y) - gy; mix *= h.AimMix;
            if (mix == 0 || !IntoParent(b, ref dx, ref dy, frame)) return;
            double wx = t.X - b.X, wy = t.Y - b.Y, d = Math.Sqrt(dx * dx + dy * dy), w = Math.Sqrt(wx * wx + wy * wy);
            if (d > 1e-5) Turn(b.Index, Math.Atan2(wx * dy - wy * dx, wx * dx + wy * dy), o.Rot, mix); else ikTurn[b.Index] = mix * ikFull[b.Index];
            o.Rot += ikTurn[b.Index]; if (h.Stretch == 0) return;
            o.Long = (float)Math.Min(1, Math.Max(-0.5, mix * h.Stretch * (d / w - 1))); o.Wide = MathF.Pow(1 + o.Long, -h.Bulge) - 1; o.Ux = (float)(wx / w); o.Uy = (float)(wy / w);
        }

        /// <summary>A mass hanging on the pivot by a spring. It feels only changes of speed, so steady travel leaves it in place.</summary>
        void Wobble(Bone b, bool simulate, float blend, float parentRot, float mix, ref float gx, ref float gy)
        {
            var sp = b.Helper.Spring; int i = b.Index;
            float wx = cosF * gx - sinF * gy + originX, wy = sinF * gx + cosF * gy + originY;
            if (simulate)
            {
                float way = parentRot + figure, s = MathF.Sin(way), c = MathF.Cos(way);
                // the picture was drawn with the weight on it: what counts is how weight now differs from that
                float weight = 1 + Channels[Rig.GravityChannel], restX = sp.Sag * weight * s, restY = sp.Sag * (weight * c - 1);
                bool run = Physics == SkelPhysics.Run;
                if (Carried(i, wx, wy, new Stance { A = run ? restX : 0, B = run ? restY : 0, Way = way }, out var by))
                {
                    softX[i] += by.A; prevSoftX[i] += by.A; softY[i] += by.B; prevSoftY[i] += by.B; facing[i] += by.Way; return;
                }
                if (!primed || resting || dressing > 0)
                {
                    young[i] = dressing > 0 ? Young : 0;
                    vx[i] = vy[i] = softVx[i] = softVy[i] = 0; bool off = Physics == SkelPhysics.Off;
                    prevSoftX[i] = softX[i] = off ? 0 : restX; prevSoftY[i] = softY[i] = off ? 0 : restY;
                }
                else
                {
                    float nx = (wx - px[i]) / Step, ny = (wy - py[i]) / Step, feels = Feels(i, nx, ny), ax = nx - vx[i], ay = ny - vy[i]; vx[i] = nx; vy[i] = ny;
                    if (Physics != SkelPhysics.Run) { softVx[i] = softVy[i] = 0; if (Physics == SkelPhysics.Off) softX[i] = softY[i] = 0; }
                    else
                    {
                        float ts = MathF.Sin(facing[i] - way), tc = MathF.Cos(facing[i] - way); // the parent turned, the mass did not
                        float x = tc * softX[i] - ts * softY[i], y = ts * softX[i] + tc * softY[i], ux = tc * softVx[i] - ts * softVy[i], uy = ts * softVx[i] + tc * softVy[i];
                        float w = 2 * MathF.PI * sp.Freq, pull = w * w * Step, drag = 1 / (1 + 2 * sp.Damping * w * Step), g = feels * sp.Swing * Math.Max(0, 1 + Channels[i * Rig.PerBone + Rig.HelperSwing]);
                        ux = (ux - g * (c * ax + s * ay) - pull * (x - restX)) * drag; uy = (uy - g * (c * ay - s * ax) - pull * (y - restY)) * drag;
                        softVx[i] = ux; softVy[i] = uy; softX[i] = x + ux * Step; softY[i] = y + uy * Step;
                        // what is drawn stops at max; a hard blow must not keep it waiting there for long
                        float d = MathF.Sqrt(softX[i] * softX[i] + softY[i] * softY[i]), most = 3 * sp.Max + sp.Sag * (1 + Math.Abs(weight)); if (d > most) { softX[i] *= most / d; softY[i] *= most / d; softVx[i] = softVy[i] = 0; }
                    }
                }
                px[i] = wx; py[i] = wy; facing[i] = way;
            }
            if (mix == 0 || Physics == SkelPhysics.Off) return;
            float ox = simulate ? softX[i] : prevSoftX[i] + (softX[i] - prevSoftX[i]) * blend, oy = simulate ? softY[i] : prevSoftY[i] + (softY[i] - prevSoftY[i]) * blend;
            float far = MathF.Sqrt(ox * ox + oy * oy); if (far < 1e-6f) return;
            float k = mix * sp.Max * MathF.Tanh(far / sp.Max) / far, ps = MathF.Sin(parentRot), pc = MathF.Cos(parentRot); // softly up to max
            gx += k * (pc * ox - ps * oy); gy += k * (ps * ox + pc * oy);
        }
    }
}
