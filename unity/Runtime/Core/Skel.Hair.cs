// Masses of hair or cloth. The whole mass swings in a few shapes, and each chain in the same shapes by itself, a little faster or slower.
// The chain is drawn between the two. Every shape is a spring of its own that is followed exactly, so no number can make it blow up.
using System;

namespace Woora
{
    public sealed partial class Skel
    {
        const int Shapes = Mass.Shapes;
        struct Wave { public float At, Speed; }

        /// <summary>A damped spring, worked out once for a whole step.</summary>
        struct Osc
        {
            public float Omega; float xx, xv, vx, vv;
            public Osc(float freq, float damping)
            {
                const double h = Step; double w = 2 * Math.PI * freq, z = damping, c, s; if (Math.Abs(z - 1) < 1e-3) z = 1.001;
                // in exponentials that only fall, so that a strong drag does not run out of numbers
                if (z < 1) { double e = Math.Exp(-z * w * h), d = w * Math.Sqrt(1 - z * z); c = e * Math.Cos(d * h); s = e * Math.Sin(d * h) / d; }
                else { double d = w * Math.Sqrt(z * z - 1), slow = Math.Exp((d - z * w) * h), fast = Math.Exp(-(d + z * w) * h); c = (slow + fast) / 2; s = (slow - fast) / (2 * d); }
                Omega = (float)w; xx = (float)(c + z * w * s); xv = (float)s; vx = (float)(-w * w * s); vv = (float)(c - z * w * s);
            }
            /// <summary>One step toward rest. kick is added to the speed before it.</summary>
            public void Go(ref Wave w, float rest, float kick) { float a = w.At - rest, b = w.Speed + kick; w.At = rest + xx * a + xv * b; w.Speed = vx * a + vv * b; }
        }

        sealed class Swinging // a mass and what it is doing
        {
            public int Slot; public bool Live;                          // Slot: its place among the motions of the pivots. Live: some chain of it is on
            public float Way, OldX, OldY, OldWay;                       // the way its parent points in the world at the last step, and where it was in the old outfit
            public Wave[] Waves, Low, Long; public Wave Open;           // by strand and shape; by chain: pulled down by weight, and lengthened; and spread
            public Osc[] Tuned; public Osc Spread, Calm; public float[] Freq, Damping; // the springs, and the channels they were worked out for
            public float[] Wanted; public Wave[] Left;                  // by link: where it belongs, and how far it still is from there after a jump
        }
        Swinging[] masses;

        /// <summary>How much each shape is stirred when the root is pushed sideways, so that the rest of the hair first stays where it is.</summary>
        static readonly float[] Stirred = Stir();
        static float[] Stir()
        {
            // the shapes are no free swings of a strand, so they share the push as their overlaps say
            var m = new double[Shapes, Shapes + 1]; const int n = 400;
            for (int i = 0; i < n; i++)
            {
                double u = (i + 0.5) / n; var y = new double[Shapes]; for (int k = 0; k < Shapes; k++) { double w = (2 * k + 1) * Math.PI / 2; y[k] = (1 - Math.Cos(w * u)) / w; }
                for (int a = 0; a < Shapes; a++) { for (int b = 0; b < Shapes; b++) m[a, b] += y[a] * y[b] / n; m[a, Shapes] += y[a] / n; }
            }
            for (int a = 0; a < Shapes; a++)
            {
                double d = m[a, a]; for (int c = 0; c <= Shapes; c++) m[a, c] /= d;
                for (int r = 0; r < Shapes; r++) if (r != a) { double g = m[r, a]; for (int c = 0; c <= Shapes; c++) m[r, c] -= g * m[a, c]; }
            }
            var o = new float[Shapes]; for (int a = 0; a < Shapes; a++) o[a] = (float)m[a, Shapes]; return o;
        }

        void StartHair()
        {
            masses = new Swinging[Rig.Hair.Count];
            for (int i = 0; i < masses.Length; i++)
            {
                int n = Rig.Hair[i].Chains.Count, links = 0; foreach (var c in Rig.Hair[i].Chains) links += c.Count;
                masses[i] = new Swinging
                {
                    Slot = Rig.Bones.Count + i, Waves = new Wave[(n + 1) * Shapes], Tuned = new Osc[(n + 1) * Shapes], Freq = new float[n + 1], Damping = new float[n + 1],
                    Low = new Wave[n], Long = new Wave[n], Wanted = new float[links], Left = new Wave[links], Calm = new Osc(1.5f * Rig.Hair[i].Freq, 1)
                };
            }
        }

        /// <summary>A link of a mass. The first one to come up moves the whole mass.</summary>
        void SwingMass(Bone b, int i, int parent, float parentRot)
        {
            var m = b.Chain.Mass; var s = masses[m.Index]; if (b.Link == 0 && b.Chain == m.Chains[0]) MoveMass(m, s, parent, parentRot);
            if (!live[i]) { angle[i] = prevAngle[i] = rigid[i]; stretch[i] = prevStretch[i] = 0; return; } // stiff on its parent
            bool start = !primed || resting || dressing == 2 && fresh[i];
            if (Physics != SkelPhysics.Run)
            {
                if (dressing == 1) return;
                if (start) { offset[i] = stretch[i] = 0; angle[i] = prevAngle[i] = rigid[i]; prevStretch[i] = 0; }
                else if (dressing == 2) { float by = rigid[i] + offset[i] - angle[i]; angle[i] += by; prevAngle[i] += by; }
                else Stiff(i);
                return;
            }
            if (dressing == 1) return;
            float a = s.Wanted[b.Chain.After + b.Link];
            if (start) { angle[i] = prevAngle[i] = a; prevStretch[i] = stretch[i]; }
            else if (dressing == 2) { prevAngle[i] += a - angle[i]; angle[i] = a; }
            else { angle[i] = a; prevAngle[i] -= turned * b.Lags; } // the figure turned, the lower links did not
            offset[i] = angle[i] - rigid[i]; speed[i] = 0;
        }

        void MoveMass(Mass m, Swinging s, int parent, float parentRot)
        {
            int n = m.Chains.Count, slot = s.Slot; bool was = s.Live; s.Live = false; foreach (var c in m.Chains) s.Live |= live[c.First]; if (!s.Live) return;
            float lx = 0, ly = 0; foreach (var c in m.Chains) { Pivot(Rig.Bones[c.First], out float x, out float y); lx += x / n; ly += y / n; }
            float gx = World[parent].X(lx, ly), gy = World[parent].Y(lx, ly), cx = Rig.Width * 0.5f, cy = Rig.Height * 0.5f, windX = cx + cosF * (gx - cx) - sinF * (gy - cy);
            float wx = cosF * gx - sinF * gy + originX, wy = sinF * gx + cosF * gy + originY, way = parentRot + figure;
            if (dressing == 1) { s.OldX = wx; s.OldY = wy; s.OldWay = way; return; }
            bool start = !primed || resting || dressing == 2 && !was, stay = dressing == 2 && was; float dvx = 0, dvy = 0, turnedBy = 0, feels = 1;
            if (stay) { px[slot] += wx - s.OldX; py[slot] += wy - s.OldY; s.Way += way - s.OldWay; }
            else if (start) { px[slot] = wx; py[slot] = wy; vx[slot] = vy[slot] = slack[slot] = 0; s.Way = way; young[slot] = dressing == 2 ? Young : 0; Array.Clear(s.Left, 0, s.Left.Length); }
            else
            {
                float nvx = (wx - px[slot]) / Step, nvy = (wy - py[slot]) / Step; feels = Feels(slot, nvx, nvy); dvx = nvx - vx[slot]; dvy = nvy - vy[slot];
                px[slot] = wx; py[slot] = wy; vx[slot] = nvx; vy[slot] = nvy; turnedBy = Wrapped(way - s.Way); s.Way = way;
            }
            if (Physics != SkelPhysics.Run) { slack[slot] = Fresh; if (!stay) { Array.Clear(s.Waves, 0, s.Waves.Length); Array.Clear(s.Low, 0, n); Array.Clear(s.Long, 0, n); s.Open = default; } return; } // let go, it starts from where it was held

            // hair hangs somewhere between the head's down and the world's; seen from there, pushes go across it or along it
            float lean = parentRot - m.Hang * way, gravity = Channels[Rig.GravityChannel];
            for (int c = 0; c <= n; c++)
            {
                float f = 0, d = 0, sw = 0, wi = 0; // the whole mass listens to all its chains alike
                for (int q = c == n ? 0 : c; q <= Math.Min(c, n - 1); q++) { var b = Rig.Bones[m.Chains[q].First]; f += ChainChannel(b, Rig.ChainFreq); d += ChainChannel(b, Rig.ChainDamping); sw += ChainChannel(b, Rig.ChainSwing); wi += ChainChannel(b, Rig.ChainWind); }
                if (c == n) { f /= n; d /= n; sw /= n; wi /= n; }
                f = m.Freq * Math.Max(0.05f, 1 + f); d = Math.Max(0, m.Damping + d); if (s.Freq[c] != f || s.Damping[c] != d) Tune(m, s, c, f, d);
                Way(lean, m.Dx[c], m.Dy[c], out float tx, out float ty);
                float bend = m.Wind * Math.Max(0, 1 + wi) * tx, first = bend == 0 ? 0 : Wind(windX, 0.1f), g = feels * m.Swing * Math.Max(0, 1 + sw) / m.Length;
                float push = dvx * tx + dvy * ty, flow = vx[slot] * tx + vy[slot] * ty;
                for (int k = 0; k < Shapes; k++)
                {
                    int w = c * Shapes + k; ref var v = ref s.Waves[w]; ref var o = ref s.Tuned[w];
                    // the root goes with the head at once, the rest stays where it pointed
                    v.At -= turnedBy * (Mass.Even(k) - (k == 0 ? m.Hang : 0));
                    // the air holds back what flies along; a gust reaches the lower parts later, which bends them less or more than the upper ones
                    float rest = (k == 0 ? bend * first : bend == 0 ? 0 : 0.5f * bend * (Wind(windX, 0.1f + 0.15f * k) - first)) - m.Air * Soft(0.25f * g * Stirred[k] * flow / o.Omega, 0.6f);
                    if (start) { v.At = rest; v.Speed = 0; } else if (!stay) o.Go(ref v, rest, -g * Stirred[k] * push);
                }
                float along = dvx * ty - dvy * tx; ref var slow = ref s.Tuned[c * Shapes];
                if (c == n)
                {
                    // falling spreads it, and so does swinging
                    float rest = 0.15f * m.Open * Math.Abs(s.Waves[c * Shapes].At); if (start) s.Open = new Wave { At = rest }; else if (!stay) s.Spread.Go(ref s.Open, rest, 1.5f * g * m.Open * along); continue;
                }
                var sp = m.Chains[c].Spring; float weight = sp.Gravity * gravity * (MathF.PI / 180), down = 0, longer = 0; if (weight != 0) down = Rest(lean, 0, weight, m.Dx[c], m.Dy[c], sp.Stretch, out longer) - lean;
                if (start) { s.Low[c] = new Wave { At = down }; s.Long[c] = new Wave { At = longer }; }
                else if (!stay) { slow.Go(ref s.Low[c], down, 0); if (sp.Stretch > 0) slow.Go(ref s.Long[c], longer, -sp.Stretch * g * along); }
            }

            bool jumped = slack[slot] == Fresh && !start; slack[slot] = 0;
            for (int c = 0; c < n; c++)
            {
                // it spreads freely, but hardly closes: there is more hair in the way
                var ch = m.Chains[c]; int at = ch.After; var shape = m.Shape[c]; float open = -m.Side[c] * Soft(s.Open.At, s.Open.At > 0 ? 0.5f : 0.12f), turns = 0, longer = Math.Min(Longest, Math.Max(Shortest, s.Long[c].At));
                for (int i = 0; i < ch.Count; i++)
                {
                    int b = ch.First + i, o = i * Shapes; turns += Channels[b * Rig.PerBone] * (MathF.PI / 180); float sum = (open + s.Low[c].At) * shape[o];
                    for (int k = 0; k < Shapes; k++) sum += shape[o + k] * (m.Together * s.Waves[n * Shapes + k].At + (1 - m.Together) * s.Waves[c * Shapes + k].At);
                    float a = parentRot + turns - m.Hang * shape[o] * way + Soft(sum, m.Reach); ref var left = ref s.Left[at + i];
                    if (jumped) left = new Wave { At = Wrapped(angle[b] - a) }; else if (!stay && left.At != 0) { s.Calm.Go(ref left, 0, 0); if (Math.Abs(left.At) < 1e-6f) left = default; }
                    s.Wanted[at + i] = a + left.At; if (live[b]) { if (dressing == 2) prevStretch[b] += longer - stretch[b]; stretch[b] = longer; }
                }
                foreach (var e in m.Avoid) Keep(ch, e, parent, parentRot, s.Wanted);
            }
        }

        void Tune(Mass m, Swinging s, int c, float freq, float damping)
        {
            s.Freq[c] = freq; s.Damping[c] = damping; freq *= m.Tempo[c]; int k = c * Shapes; // higher shapes are faster and die away sooner
            s.Tuned[k] = new Osc(freq, damping); s.Tuned[k + 1] = new Osc(2.3f * freq, 1.25f * damping); s.Tuned[k + 2] = new Osc(3.8f * freq, 1.6f * damping);
            if (c == m.Chains.Count) s.Spread = new Osc(1.3f * freq, 1.2f * damping);
        }

        static float Soft(float x, float most) => most * MathF.Tanh(x / most);

        /// <summary>A chain comes no further over the ellipse than it was drawn. The ellipse is a curtain line, not a wall around it: below it opens away again,
        /// so nothing ever jumps from one side to the other.</summary>
        void Keep(Chain ch, float[] e, int parent, float parentRot, float[] wanted)
        {
            int at = ch.After;             var v = Rig.Bones[parent].Volume; float cx = e[0], cy = e[1]; if (v != null) Shift(parent, cx, cy, v.Z(cx, cy), ref cx, ref cy);
            var r = Rig.Bones[ch.First]; Pivot(r, out float x, out float y); float side = r.X < e[0] ? -1 : 1, soft = 0.12f * e[2];
            float Edge(float from) { float t = Math.Abs(from) / e[3]; return e[2] * (t < 1 ? MathF.Sqrt(1 - t * t) : 1.5f * (1 - t)); }
            for (int i = 0; i < ch.Count; i++)
            {
                var b = Rig.Bones[ch.First + i]; float a = wanted[at + i] - parentRot, s = MathF.Sin(a), c = MathF.Cos(a), dx = b.TipX - b.X, dy = b.TipY - b.Y, ux = c * dx - s * dy, uy = s * dx + c * dy;
                float gap = side * (x + ux - cx) - Edge(y + uy - cy), drawn = Math.Min(0, side * (b.TipX - e[0]) - Edge(b.TipY - e[1])); // how far the tip of the link is outside, and may be inside
                if (gap < drawn)
                {
                    float want = drawn - soft * (1 - MathF.Exp((gap - drawn) / soft)), l = b.Length, nx = Math.Min(l, Math.Max(-l, ux + side * (want - gap))), ny = MathF.Sqrt(Math.Max(0, l * l - nx * nx)) * (uy < 0 ? -1 : 1);
                    float by = MathF.Atan2(ux * ny - uy * nx, ux * nx + uy * ny); for (int j = i; j < ch.Count; j++) wanted[at + j] += by * MathF.Exp(-0.7f * (j - i)); // what hangs below lies along it
                    ux = nx; uy = ny;
                }
                x += ux; y += uy;
            }
        }
    }
}
