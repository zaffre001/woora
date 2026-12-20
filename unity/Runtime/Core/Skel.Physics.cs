// The springs: how chains swing, stretch and hang while the figure moves, turns and stands in the wind.
using System;

namespace Woora
{
    /// <summary>Run: springs swing. Hold: chains keep the shape they have now and go along with their parent. Off: chains are stiff, as drawn plus .rot.</summary>
    public enum SkelPhysics { Run, Hold, Off }

    public sealed partial class Skel
    {
        /// <summary>What the springs do from the next step on. Going back to Run never jolts.</summary>
        public SkelPhysics Physics { get; set; }

        const float Round = 2 * MathF.PI, Furthest = 1.4f, Shortest = -0.3f, Longest = 0.5f, Fresh = 100;
        float[] angle, speed, prevAngle;           // direction of each link, radians from the picture, inside the figure; its speed is the one seen from the world
        float[] stretch, stretchSpeed, prevStretch; // share of the link's length
        float[] rigid, offset;                     // the angle without physics, and how far the spring was from it at the last step
        float[] slack;                             // how far past the stop a link may still be after its target jumped. Fresh: the target has just jumped
        float[] px, py, vx, vy, ax, ay;            // motion of each link's pivot in the world
        bool resting;                              // the springs go straight to rest
        // The figure in the world: turned by figure, then shifted by origin. push and turn are still to come; push is how far (turnX, turnY) moves
        float originX, originY, figure, sinF, cosF = 1, pushX, pushY, turn, turnX, turnY, turned; // turned: share of the running step

        void StartPhysics()
        {
            int n = Rig.Bones.Count; float[] New() => new float[n];
            angle = New(); speed = New(); prevAngle = New(); stretch = New(); stretchSpeed = New(); prevStretch = New(); rigid = New(); offset = New();
            n += Rig.Hair.Count; px = New(); py = New(); vx = New(); vy = New(); ax = New(); ay = New(); slack = New(); // after the bones, one for each mass of hair
        }

        /// <summary>The whole figure moved by this many canvas pixels, along its own axes, since the last Update, so hair and cloth trail behind.
        /// More than 500 in one Update is a jump, which the springs do not feel.</summary>
        public void Moved(float dx, float dy)
        {
            if (figure + turn != 0) { float s = MathF.Sin(figure + turn), c = MathF.Cos(figure + turn), x = c * dx - s * dy; dy = s * dx + c * dy; dx = x; }
            pushX += dx; pushY += dy;
        }

        /// <summary>The whole figure turned clockwise on screen about canvas point (x, y) since the last Update. Bones keep their angles inside the figure;
        /// hair lags, and hangs toward the world's down. More than 90 degrees in one Update is a jump, which the springs do not feel.</summary>
        public void Turned(float degrees, float x, float y)
        {
            if (turn != 0) // the motion still to come, told by the new centre
            {
                float s = MathF.Sin(figure + turn) - sinF, c = MathF.Cos(figure + turn) - cosF, dx = x - turnX, dy = y - turnY;
                pushX += c * dx - s * dy; pushY += s * dx + c * dy;
            }
            turnX = x; turnY = y; turn += degrees * (MathF.PI / 180);
        }

        /// <summary>Put the springs to rest for the current pose, wind and gravity, with no momentum. Clip time stays. For after a teleport, or when a hidden figure appears.</summary>
        public void ResetPhysics()
        {
            Land(); RestBends(); Dress(); originX = originY = pushX = pushY = 0; // nothing remembers the old place any more
            Evaluate(0); var was = Release(); resting = true; Pose(true, 1); resting = false; Physics = was; primed = true; Refresh();
        }

        /// <summary>Held springs let go while they are put in place. Gives the mode to go back to.</summary>
        SkelPhysics Release() { var was = Physics; if (was == SkelPhysics.Hold) Physics = SkelPhysics.Run; return was; }

        /// <summary>Take the turn still to come at once.</summary>
        void Land() { if (turn != 0) Spin(turn); turn = turned = 0; figure = Wrapped(figure); }
        static float Wrapped(float a) => Math.Abs(a) <= MathF.PI ? a : a - Round * MathF.Round(a / Round);

        void Spin(float by)
        {
            float x = cosF * turnX - sinF * turnY + originX, y = sinF * turnX + cosF * turnY + originY; // the centre stays where it is in the world
            figure += by; sinF = MathF.Sin(figure); cosF = MathF.Cos(figure);
            originX = x - (cosF * turnX - sinF * turnY); originY = y - (sinF * turnX + cosF * turnY);
        }

        /// <summary>A jump, not a movement: the pivots' past goes along, so the springs notice only that down may be elsewhere.</summary>
        void Jump()
        {
            if (turn == 0) { originX += pushX; originY += pushY; for (int i = 0; i < px.Length; i++) { px[i] += pushX; py[i] += pushY; } }
            else
            {
                float s = MathF.Sin(turn), c = MathF.Cos(turn), x = cosF * turnX - sinF * turnY + originX, y = sinF * turnX + cosF * turnY + originY;
                void Rotate(ref float u, ref float v) { float q = c * u - s * v; v = s * u + c * v; u = q; }
                for (int i = 0; i < px.Length; i++)
                {
                    px[i] -= x; py[i] -= y; Rotate(ref px[i], ref py[i]); px[i] += x + pushX; py[i] += y + pushY;
                    Rotate(ref vx[i], ref vy[i]); Rotate(ref ax[i], ref ay[i]); slack[i] = Fresh; if (i < facing.Length) facing[i] += turn;
                }
                foreach (var m in masses) m.Way += turn;
                Land(); originX += pushX; originY += pushY;
            }
            pushX = pushY = 0;
        }

        /// <summary>One step's share of the turn. By time, not by the steps left in this Update: the rest belongs to the time the springs have not reached yet.</summary>
        void StepTurn()
        {
            turned = 0;
            if (turn != 0)
            {
                float share = Step / carry; if (share > 0.999f) share = 1;
                turned = turn * share; turn -= turned; Spin(turned);
                // a little past the half turn, so that a figure swaying upside down does not throw its hair from side to side
                if (Math.Abs(figure) > 3.5f) { figure = Wrapped(figure); for (int i = 0; i < slack.Length; i++) slack[i] = Fresh; }
            }
            if (figure == 0) return;
            // the world's zero comes along: far from it floats are too coarse to take accelerations from
            for (int i = 0; i < px.Length; i++) { px[i] -= originX; py[i] -= originY; }
            originX = originY = 0;
        }

        float ChainChannel(Bone b, int slot) => Channels[b.Chain.First * Rig.PerBone + slot];
        /// <summary>How much of a chain's physics is drawn.</summary>
        float MixOf(Bone b) => Physics == SkelPhysics.Off ? 0 : 1 + Math.Min(0, Math.Max(-1, ChainChannel(b, Rig.ChainMix)));

        /// <summary>The way a link's tip moves in the world as its angle grows; the link itself points along (ty, -tx).</summary>
        void Way(float a, float dx, float dy, out float tx, out float ty)
        {
            if (figure != 0) a += figure;
            float s = MathF.Sin(a), c = MathF.Cos(a); tx = -(dx * s + dy * c); ty = dx * c - dy * s;
        }

        void Swing(Bone b, int i, float gx, float gy, float target)
        {
            if (!live[i]) { angle[i] = prevAngle[i] = rigid[i]; stretch[i] = prevStretch[i] = 0; return; } // stiff on its parent
            var sp = b.Chain.Spring; float wx = gx;
            if (figure != 0)
            {
                float mx = Rig.Width * 0.5f, my = Rig.Height * 0.5f; wx = mx + cosF * (gx - mx) - sinF * (gy - my);
                float x = cosF * gx - sinF * gy; gy = sinF * gx + cosF * gy; gx = x;
            }
            gx += originX; gy += originY; 
            if (Carried(i, gx, gy, new Stance { A = Physics == SkelPhysics.Run ? target : rigid[i] }, out var by)) { angle[i] += by.A; prevAngle[i] += by.A; return; }
            float bend = b.WindRad * Math.Max(0, 1 + ChainChannel(b, Rig.ChainWind)), wind = Wind(wx, b.WindDelay), weight = b.GravityRad * Channels[Rig.GravityChannel];
            float dx = (b.TipX - b.X) / b.Length, dy = (b.TipY - b.Y) / b.Length;
            if (!primed || resting || dressing > 0)
            {
                px[i] = gx; py[i] = gy; vx[i] = vy[i] = ax[i] = ay[i] = 0; speed[i] = stretch[i] = stretchSpeed[i] = slack[i] = 0;
                if (dressing > 0) { young[i] = Young; slack[i] = Fresh; } else young[i] = 0;
                if (Physics == SkelPhysics.Off) target = rigid[i]; else if (resting || dressing > 0) target = Rest(target, bend * wind, weight, dx, dy, sp.Stretch, out stretch[i]);
                angle[i] = prevAngle[i] = target; prevStretch[i] = stretch[i]; offset[i] = target - rigid[i]; return;
            }
            float nvx = (gx - px[i]) / Step, nvy = (gy - py[i]) / Step;
            if (sp.Limit > 0) { float v = MathF.Sqrt(nvx * nvx + nvy * nvy); if (v > sp.Limit) { nvx *= sp.Limit / v; nvy *= sp.Limit / v; } }
            float feels = Feels(i, nvx, nvy);
            ax[i] += 0.25f * ((nvx - vx[i]) / Step - ax[i]); ay[i] += 0.25f * ((nvy - vy[i]) / Step - ay[i]);
            px[i] = gx; py[i] = gy; vx[i] = nvx; vy[i] = nvy;
            if (Physics != SkelPhysics.Run) { Stiff(i); return; }

            angle[i] -= turned; prevAngle[i] -= turned; // the figure turned, the link did not
            if (slack[i] > 0)
            {
                float gap = angle[i] - target;
                if (slack[i] == Fresh) { float n = Round * MathF.Round(gap / Round); angle[i] -= n; prevAngle[i] -= n; gap -= n; } // the shorter way round
                slack[i] = Math.Max(0, Math.Min(slack[i], Math.Abs(gap) - Furthest));
            }
            Way(angle[i], dx, dy, out float tx, out float ty);
            // the whole chain's length, not the link's: short links would pass on more swing than they got, and whip
            float L = Math.Max(30, b.Chain.Length), w = b.Omega * Math.Max(0.05f, 1 + ChainChannel(b, Rig.ChainFreq)), k = w * w;
            float drag = Math.Min(1 / Step, 2 * Math.Max(0, b.Damp + ChainChannel(b, Rig.ChainDamping)) * w), g = feels * sp.Swing * Math.Max(0, 1 + ChainChannel(b, Rig.ChainSwing));
            // A field pulling at a link stiffens it like a heavier pendulum. Past what one step can follow, everything but the drag
            // is weakened alike, which keeps the place of rest
            float field = k * (Math.Abs(bend * wind) + Math.Abs(weight)) + g * (drag * (Math.Abs(nvx) + Math.Abs(nvy)) + Math.Abs(ax[i]) + Math.Abs(ay[i])) / L;
            float over = (k + field) * Step * Step / (1.6f * (2 - drag * Step)); if (over > 1) { k /= over; g /= over; }
            float force = k * (target - angle[i]) - drag * speed[i]
                        - g * (drag * (nvx * tx + nvy * ty) + ax[i] * tx + ay[i] * ty) / L
                        + k * bend * wind * tx;
            if (weight != 0) force += k * weight * ty;
            speed[i] = Math.Min(40, Math.Max(-40, speed[i] + force * Step));
            angle[i] += speed[i] * Step;
            float lim = target + Furthest + slack[i]; if (angle[i] > lim) { angle[i] = lim; speed[i] = 0; }
            lim = target - Furthest - slack[i]; if (angle[i] < lim) { angle[i] = lim; speed[i] = 0; }
            offset[i] = angle[i] - rigid[i];
            if (sp.Stretch == 0) return;

            // the same spring along the link. It pulls on the links below through their pivots only, never back up, so nothing can build up
            force = k * (sp.Stretch * weight * -tx - stretch[i]) - drag * stretchSpeed[i] - sp.Stretch * g * (drag * (nvx * ty - nvy * tx) + ax[i] * ty - ay[i] * tx) / L;
            stretchSpeed[i] = Math.Min(40, Math.Max(-40, stretchSpeed[i] + force * Step));
            stretch[i] += stretchSpeed[i] * Step;
            if (stretch[i] > Longest) { stretch[i] = Longest; stretchSpeed[i] = 0; } else if (stretch[i] < Shortest) { stretch[i] = Shortest; stretchSpeed[i] = 0; }
        }

        /// <summary>Hold and Off: the link goes along with its parent, and keeps the speed it has doing so.</summary>
        void Stiff(int i)
        {
            float moved = rigid[i] - (prevAngle[i] - offset[i]); if (pathTurn.Length > 0) moved -= Round * MathF.Round(moved / Round); if (Physics == SkelPhysics.Off) offset[i] = stretch[i] = 0;
            angle[i] = rigid[i] + offset[i]; prevAngle[i] = angle[i] - moved; prevStretch[i] = stretch[i];
            speed[i] = Math.Min(40, Math.Max(-40, (moved + turned) / Step)); stretchSpeed[i] = ax[i] = ay[i] = 0; slack[i] = Fresh;
        }

        /// <summary>The angle and length at which spring, wind and weight balance.</summary>
        float Rest(float target, float wind, float weight, float dx, float dy, float share, out float length)
        {
            float a = target, all = Math.Abs(wind) + Math.Abs(weight);
            Way(a, dx, dy, out float tx, out float ty);
            for (int n = 0; n < 40 && all > 0; n++) // Newton, but never a step that could pass the nearest balance
            {
                a += (target - a + wind * tx + weight * ty) / Math.Max(1 + wind * ty - weight * tx, 0.5f * (1 + all));
                a = Math.Min(target + Furthest, Math.Max(target - Furthest, a)); Way(a, dx, dy, out tx, out ty);
            }
            length = Math.Min(Longest, Math.Max(Shortest, share * weight * -tx)); return a;
        }
    }
}
