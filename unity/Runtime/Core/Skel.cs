// The player: evaluates clips, moves bones, runs the springs, and gives deformed vertices.
using System;
using System.Collections.Generic;

namespace Skel2D
{
    /// <summary>x' = A x + C y + Tx, y' = B x + D y + Ty</summary>
    public struct Mat
    {
        public float A, B, C, D, Tx, Ty;
        public float X(float x, float y) => A * x + C * y + Tx;
        public float Y(float x, float y) => B * x + D * y + Ty;
    }

    public sealed partial class Skel
    {
        public const float Step = 1f / 120;
        public readonly Rig Rig;
        /// <summary>Bone matrices from the original picture to the current pose.</summary>
        public readonly Mat[] World;
        /// <summary>Channel values of the current pose; 0 is the original picture.</summary>
        public readonly float[] Channels;

        readonly float[] manual, controls;                     // Set() values, control sums
        readonly float[] angle, speed, prevAngle;              // chain bones
        readonly float[] rot;                                  // turned angle of each bone, radians
        readonly float[] sinT, cosT, sinN, cosN;               // turn and nod
        readonly float[] px, py, vx, vy, ax, ay;               // motion of each chain bone's pivot
        readonly float[][] verts; readonly bool[] dirty;
        bool primed; float carry, driven;                      // driven: wind coming from controls

        Clip clip, from; float time, fromTime, fade, fadeLength;

        public Skel(Rig rig)
        {
            if (!rig.Ok) throw new InvalidOperationException("the rig has errors:\n" + string.Join("\n", rig.Issues));
            Rig = rig; int n = rig.Bones.Count;
            World = new Mat[n]; Channels = new float[rig.ChannelCount]; controls = new float[rig.Controls.Count];
            manual = new float[rig.ChannelCount + rig.Controls.Count];
            angle = new float[n]; speed = new float[n]; prevAngle = new float[n]; rot = new float[n];
            sinT = new float[n]; cosT = new float[n]; sinN = new float[n]; cosN = new float[n];
            px = new float[n]; py = new float[n]; vx = new float[n]; vy = new float[n]; ax = new float[n]; ay = new float[n];
            StartIk(); StartSkins();
            verts = new float[rig.Layers.Count][]; dirty = new bool[verts.Length];
            for (int i = 0; i < verts.Length; i++) verts[i] = new float[2 * rig.Layers[i].Count];
            Refresh();
        }

        public string Playing => clip?.Name;
        public float Time => time;

        /// <summary>Start a clip, blending from the current one over fadeSeconds.</summary>
        public void Play(string name, float fadeSeconds = 0)
        {
            if (!Rig.Clips.TryGetValue(name, out var c)) throw new ArgumentException($"no clip named \"{name}\". {Names.Hint(name, Rig.Clips.Keys)}");
            if (clip != null && fadeSeconds > 0) { from = clip; fromTime = time; fade = fadeLength = fadeSeconds; } else { from = null; fade = 0; }
            clip = c; time = 0;
        }

        /// <summary>Hold a control or channel at a value, added on top of the clip. 0 releases it.</summary>
        public void Set(string name, float value)
        {
            if (!Rig.Targets.TryGetValue(name, out int i)) throw new ArgumentException($"nothing named \"{name}\" can be set. {Names.Hint(name, Rig.Targets.Keys)}");
            manual[i] = value;
        }
        public void ClearSet() { Array.Clear(manual, 0, manual.Length); }

        /// <summary>Jump to a time with the springs already settled into the clip's rhythm.</summary>
        public void Settle(float at = 0, float seconds = 0)
        {
            primed = false; carry = 0; Array.Clear(angle, 0, angle.Length); Array.Clear(speed, 0, speed.Length);
            if (seconds <= 0) seconds = clip == null ? 6 : clip.Loop ? clip.Length * MathF.Ceiling(Math.Max(8, 2 * clip.Length) / clip.Length) : 4;
            int n = (int)MathF.Round(seconds / Step);
            for (int i = n; i > 0; i--) { time = clip != null && clip.Loop ? at - (i - 1) * Step : at; Simulate(); }
            time = at; Refresh();
        }

        /// <summary>The whole figure moved by this many canvas pixels since the last Update, so hair and cloth trail behind.</summary>
        public void Moved(float dx, float dy) { pushX += dx; pushY += dy; }
        float pushX, pushY, originX, originY;

        public void Update(float dt)
        {
            carry += Math.Min(dt, 0.25f);
            if (pushX * pushX + pushY * pushY > 250000) { originX += pushX; originY += pushY; for (int i = 0; i < px.Length; i++) { px[i] += pushX; py[i] += pushY; } pushX = pushY = 0; } // a jump, not a movement
            for (int left = (int)((carry + 1e-6f) / Step); left > 0; left--)
            {
                originX += pushX / left; originY += pushY / left; pushX -= pushX / left; pushY -= pushY / left;
                carry -= Step; time += Step;
                if (from != null) { fromTime += Step; fade -= Step; if (fade <= 0) from = null; }
                Simulate();
            }
            if (carry < 0) carry = 0;
            if (clip != null && clip.Loop && time >= clip.Length && from == null) time -= clip.Length * MathF.Floor(time / clip.Length);
            Refresh();
        }

        // ---- evaluation ----

        void Evaluate(float ahead)
        {
            Array.Clear(Channels, 0, Channels.Length); Array.Clear(controls, 0, controls.Length);
            float w = from == null ? 1 : 1 - Ease(Math.Max(0, fade - ahead) / fadeLength);
            if (clip != null) Mix(clip, time + ahead, w);
            if (from != null) Mix(from, fromTime + ahead, 1 - w);
            for (int i = 0; i < manual.Length; i++) if (manual[i] != 0) Put(i, manual[i]);
            driven = 0;
            for (int i = 0; i < controls.Length; i++)
            {
                var c = Rig.Controls[i]; float v = Math.Min(c.Max, Math.Max(c.Min, controls[i]));
                if (v != 0) foreach (var (ch, g) in c.Drive) { Channels[ch] += v * g; if (ch == Rig.WindChannel) driven += v * g; }
            }
        }
        static float Ease(float u) { u = Math.Min(1, Math.Max(0, u)); return u * u * (3 - 2 * u); }
        void Mix(Clip c, float t, float w) { foreach (var tr in c.Tracks) Put(tr.Target, w * tr.Eval(t, c.Length, c.Loop)); }
        void Put(int target, float v) { if (target < Rig.ChannelCount) Channels[target] += v; else controls[target - Rig.ChannelCount] += v; }

        /// <summary>Wind at a place: the same gust arrives later further to the right and nearer the tip.</summary>
        float Wind(float x, float lag)
        {
            float v = manual[Rig.WindChannel] + driven; if (clip == null) return v;
            float w = from == null ? 1 : 1 - Ease(fade / fadeLength);
            v += w * WindOf(clip, time, x, lag); if (from != null) v += (1 - w) * WindOf(from, fromTime, x, lag);
            return v;
        }
        float WindOf(Clip c, float t, float x, float lag)
        {
            float v = 0; t -= c.WindTravel * (x / Rig.Width - 0.5f) + lag;
            foreach (var tr in c.Tracks) if (tr.Target == Rig.WindChannel) v += tr.Eval(t, c.Length, c.Loop);
            return v;
        }

        void Simulate() { Array.Copy(angle, prevAngle, angle.Length); Evaluate(0); Pose(true, 1); primed = true; }

        /// <summary>Pose for drawing: clip at the exact time, springs between their last two steps.</summary>
        void Refresh()
        {
            Evaluate(carry); Pose(false, primed ? carry / Step : 1);
            for (int i = 0; i < dirty.Length; i++) dirty[i] = true;
        }

        void Pose(bool simulate, float blend)
        {
            const float Rad = MathF.PI / 180;
            foreach (int i in Rig.Order)
            {
                var b = Rig.Bones[i]; int c = i * Rig.PerBone, p = b.Parent;
                float lx = b.X, ly = b.Y; // pivot in the parent's picture space
                if (p >= 0 && Rig.Bones[p].Volume != null) Shift(p, b.X, b.Y, b.DepthInParent, ref lx, ref ly);
                if (b.Chain == null) { lx += Channels[c + 1]; ly += Channels[c + 2]; }
                float gx = lx, gy = ly, parentRot = 0; Mat m;
                if (p >= 0) { gx = World[p].X(lx, ly); gy = World[p].Y(lx, ly); parentRot = rot[p]; }
                float r = Channels[c] * Rad;
                if (b.Chain != null)
                {
                    float target = (1 - b.Chain.Spring.Hang) * parentRot + r;
                    if (simulate) Swing(b, i, gx, gy, target);
                    // drawn a little behind the last step, so that uneven frame times stay smooth
                    float a = simulate ? angle[i] : prevAngle[i] + (angle[i] - prevAngle[i]) * blend;
                    if (!primed && !simulate) a = target;
                    rot[i] = a; float s = MathF.Sin(a), k = MathF.Cos(a);
                    m.A = k; m.B = s; m.C = -s; m.D = k;
                }
                else
                {
                    if (b.Ik != null) SolveIk(b.Ik, gx, gy);
                    r += ikTurn[i]; rot[i] = parentRot + r;
                    float s = MathF.Sin(r), k = MathF.Cos(r), sx = 1 + Channels[c + 3], sy = 1 + Channels[c + 4];
                    m.A = k * sx; m.B = s * sx; m.C = -s * sy; m.D = k * sy;
                    if (p >= 0)
                    {
                        var q = World[p]; float A = q.A * m.A + q.C * m.B, B = q.B * m.A + q.D * m.B, C = q.A * m.C + q.C * m.D, D = q.B * m.C + q.D * m.D;
                        m.A = A; m.B = B; m.C = C; m.D = D;
                    }
                    if (b.Volume != null)
                    {
                        sinT[i] = MathF.Sin(Channels[c + 5] * Rad); cosT[i] = MathF.Cos(Channels[c + 5] * Rad);
                        sinN[i] = MathF.Sin(Channels[c + 6] * Rad); cosN[i] = MathF.Cos(Channels[c + 6] * Rad);
                    }
                }
                m.Tx = gx - m.A * b.X - m.C * b.Y; m.Ty = gy - m.B * b.X - m.D * b.Y;
                World[i] = m;
            }
        }

        /// <summary>Move a picture point as the surface of bone b's volume turns and nods.</summary>
        void Shift(int b, float x, float y, float z, ref float ox, ref float oy)
        {
            var v = Rig.Bones[b].Volume; float dx = x - v.Cx, dy = y - v.Cy;
            float nx = dx * cosT[b] + z * sinT[b], nz = z * cosT[b] - dx * sinT[b];
            ox += nx - dx; oy += dy * cosN[b] + nz * sinN[b] - dy;
        }

        void Swing(Bone b, int i, float gx, float gy, float target)
        {
            float wx = gx; gx += originX; gy += originY;
            if (!primed) { px[i] = gx; py[i] = gy; vx[i] = vy[i] = ax[i] = ay[i] = 0; angle[i] = prevAngle[i] = target; speed[i] = 0; return; }
            float nvx = (gx - px[i]) / Step, nvy = (gy - py[i]) / Step;
            ax[i] += 0.25f * ((nvx - vx[i]) / Step - ax[i]); ay[i] += 0.25f * ((nvy - vy[i]) / Step - ay[i]);
            px[i] = gx; py[i] = gy; vx[i] = nvx; vy[i] = nvy;
            float s = MathF.Sin(angle[i]), c = MathF.Cos(angle[i]), dx = (b.TipX - b.X) / b.Length, dy = (b.TipY - b.Y) / b.Length;
            float tx = -(dx * s + dy * c), ty = dx * c - dy * s;    // the way the tip moves as the angle grows
            // the whole chain's length, not the link's: short links would pass on more swing than they got, and whip
            float L = Math.Max(30, b.Chain.Length), w = b.Omega, drag = 2 * b.Damp * w, g = b.Chain.Spring.Swing;
            float force = w * w * (target - angle[i]) - drag * speed[i]
                        - g * (drag * (nvx * tx + nvy * ty) + ax[i] * tx + ay[i] * ty) / L
                        + w * w * b.WindRad * Wind(wx, b.WindDelay) * tx;
            speed[i] = Math.Min(40, Math.Max(-40, speed[i] + force * Step));
            angle[i] += speed[i] * Step;
            float lim = target + 1.4f; if (angle[i] > lim) { angle[i] = lim; speed[i] = 0; }
            lim = target - 1.4f; if (angle[i] < lim) { angle[i] = lim; speed[i] = 0; }
        }

        // ---- output ----

        public float Alpha(Layer l) => Visible(l) ? Math.Min(1, Math.Max(0, 1 + Channels[l.AlphaChannel])) : 0;

        /// <summary>Where a point that is drawn at (x, y) on this bone is now.</summary>
        public void BonePoint(int bone, float x, float y, out float ox, out float oy)
        {
            float sx = x, sy = y; var b = Rig.Bones[bone];
            if (b.Volume != null) Shift(bone, x, y, 0, ref sx, ref sy);
            ox = World[bone].X(sx, sy); oy = World[bone].Y(sx, sy);
        }

        /// <summary>Deformed vertices as x, y pairs in canvas pixels. The array is reused every frame.</summary>
        public float[] Vertices(Layer l)
        {
            var o = verts[l.Index]; if (!dirty[l.Index]) return o;
            dirty[l.Index] = false;
            for (int i = 0; i < l.Count; i++)
            {
                float x = l.Rest[2 * i], y = l.Rest[2 * i + 1], ox = 0, oy = 0;
                for (int w = 0; w < l.Warps.Count; w++) { float v = Channels[l.Warps[w].Channel]; if (v != 0) y += v * l.Warps[w].Dy[i]; }
                for (int k = 4 * i; k < 4 * i + 4; k++)
                {
                    float w = l.Weight[k]; if (w == 0) break;
                    int b = l.BoneIx[k]; float qx = x, qy = y;
                    if (Rig.Bones[b].Volume != null) Shift(b, x, y, l.Z[k], ref qx, ref qy);
                    ox += w * World[b].X(qx, qy); oy += w * World[b].Y(qx, qy);
                }
                o[2 * i] = ox; o[2 * i + 1] = oy;
            }
            return o;
        }
    }
}
