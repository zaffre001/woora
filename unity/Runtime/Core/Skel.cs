// The player: evaluates clips, moves bones, runs the springs, and gives deformed vertices.
using System;
using System.Collections.Generic;

namespace Woora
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
        public Rig Rig { get; private set; }
        /// <summary>Bone matrices from the original picture to the current pose.</summary>
        public Mat[] World { get; private set; }
        /// <summary>Channel values of the current pose; 0 is the original picture.</summary>
        public float[] Channels { get; private set; }

        float[] manual, controls;                              // Set() values, control sums
        float[] rot;                                           // turned angle of each bone, radians
        float[] sinT, cosT, sinN, cosN;                        // turn and nod
        float[][] verts; bool[] dirty;
        bool primed; float carry, driven;                      // driven: wind coming from controls

        public Skel(Rig rig)
        {
            if (!rig.Ok) throw new InvalidOperationException("the rig has errors:\n" + string.Join("\n", rig.Issues));
            Start(rig); Refresh();
        }
        /// <summary>Makes room for a rig. Swap calls it again for another one, so what is made here must be made anew, and numbers that are kept for longer stay as they are.</summary>
        void Start(Rig rig)
        {
            Rig = rig; int n = rig.Bones.Count;
            World = new Mat[n]; Channels = new float[rig.ChannelCount]; controls = new float[rig.Controls.Count];
            manual = new float[rig.ChannelCount + rig.Controls.Count];
            rot = new float[n]; StartPlay();
            sinT = new float[n]; cosT = new float[n]; sinN = new float[n]; cosN = new float[n];
            StartPhysics(); StartHair(); StartIk(); StartPaths(); StartHelpers(); StartSkins(); StartOrder(); StartAreas(); StartForms(); StartLattices();
            verts = new float[rig.Layers.Count][]; dirty = new bool[verts.Length];
            for (int i = 0; i < verts.Length; i++) verts[i] = new float[2 * rig.Layers[i].Count];
        }

        /// <summary>Hold a control or channel at a value, added on top of the clip. 0 releases it.</summary>
        public void Set(string name, float value)
        {
            if (!Rig.Targets.TryGetValue(name, out int i)) throw new ArgumentException($"nothing named \"{name}\" can be set. {Names.Hint(name, Rig.Targets.Keys)}");
            manual[i] = value;
        }
        public void ClearSet() { Array.Clear(manual, 0, manual.Length); }

        /// <summary>Jump to a time with the springs already settled into the clip's rhythm. Lanes above 0 stay at their own time. No event is told.</summary>
        public void Settle(float at = 0, float seconds = 0)
        {
            Land(); primed = false; Dress(); carry = 0; Array.Clear(angle, 0, angle.Length); Array.Clear(speed, 0, speed.Length);
            float enough = EndFades(at); EndFaces(); if (seconds <= 0) seconds = enough;
            int n = (int)MathF.Round(seconds / Step);
            var was = Release(); for (int i = n; i > 0; i--) { Rewind((i - 1) * Step); Simulate(); } Physics = was;
            Rewind(0); Refresh();
        }

        public void Update(float dt)
        {
            Dress();
            if (dt > 0) carry += Math.Min(dt, 0.25f); // not for NaN either
            if (pushX * pushX + pushY * pushY > 250000 || Math.Abs(turn) > 1.571f) Jump();
            for (int left = (int)((carry + 1e-6f) / Step); left > 0; left--)
            {
                originX += pushX / left; originY += pushY / left; pushX -= pushX / left; pushY -= pushY / left;
                StepTurn(); carry -= Step; StepVoices(); StepFaces();
                Simulate();
            }
            if (carry < 0) carry = 0;
            WrapVoices(); Refresh(); Listen(); Tell();
        }

        // ---- evaluation ----

        void Evaluate(float ahead)
        {
            Array.Clear(Channels, 0, Channels.Length); Array.Clear(controls, 0, controls.Length);
            MixVoices(ahead);
            for (int i = 0; i < manual.Length; i++) if (manual[i] != 0) Put(i, manual[i]);
            driven = 0; if (faces.Length > 0) MixFaces(ahead);
            for (int i = 0; i < controls.Length; i++)
            {
                var c = Rig.Controls[i]; float v = Math.Min(c.Max, Math.Max(c.Min, controls[i])); controls[i] = v;
                if (v != 0) foreach (var (ch, g) in c.Drive) { Channels[ch] += v * g; if (ch == Rig.WindChannel) driven += v * g; }
            }
            if (muted) Mute();
        }
        internal static float Ease(float u) { u = Math.Min(1, Math.Max(0, u)); return u * u * (3 - 2 * u); }
        void Put(int target, float v) { if (target < Rig.ChannelCount) Channels[target] += v; else controls[target - Rig.ChannelCount] += v; }

        /// <summary>Wind at a place: the same gust arrives later further to the right and nearer the tip.</summary>
        float Wind(float x, float lag)
        {
            return manual[Rig.WindChannel] + driven + WindOfVoices(x, lag);
        }

        void Simulate() { Array.Copy(angle, prevAngle, angle.Length); Array.Copy(stretch, prevStretch, stretch.Length); Array.Copy(softX, prevSoftX, softX.Length); Array.Copy(softY, prevSoftY, softY.Length); Evaluate(0); Pose(true, 1); primed = true; }

        /// <summary>Pose for drawing: clip at the exact time, springs between their last two steps.</summary>
        void Refresh()
        {
            Dress();
            Evaluate(carry); Pose(false, primed ? carry / Step : 1);
            posed++; // areas are worked out again when asked for
            for (int i = 0; i < dirty.Length; i++) dirty[i] = true; PickOrder(); if (faces.Length > 0) PickFaces();
        }

        void Pose(bool simulate, float blend)
        {
            const float Rad = MathF.PI / 180; if (Rig.Forms.Count > 0) { PickForms(false, simulate, blend); BendLattices(false, simulate); }
            foreach (int i in Rig.Order)
            {
                var b = Rig.Bones[i]; int c = i * Rig.PerBone, p = b.Parent;
                Pivot(b, out float lx, out float ly);
                if (b.Chain == null) { lx += Channels[c + 1]; ly += Channels[c + 2]; }
                float gx = lx, gy = ly, parentRot = 0; Mat m;
                if (p >= 0) { gx = World[p].X(lx, ly); gy = World[p].Y(lx, ly); parentRot = rot[p]; }
                float r = Channels[c] * Rad;
                if (b.Chain != null)
                {
                    rigid[i] = (b.Link == 0 ? parentRot : rigid[p]) + r;
                    float target = (1 - b.Hang) * parentRot + r; if (figure != 0) target -= b.Hang * figure;
                    if (simulate) { if (b.Chain.Mass != null) SwingMass(b, i, p, parentRot); else Swing(b, i, gx, gy, target); }
                    // drawn a little behind the last step, so that uneven frame times stay smooth
                    float a = simulate ? angle[i] : prevAngle[i] + (angle[i] - prevAngle[i]) * blend, e = simulate ? stretch[i] : prevStretch[i] + (stretch[i] - prevStretch[i]) * blend;
                    if (!simulate)
                    {
                        if (!primed) a = target; else if (turn != 0 && Physics == SkelPhysics.Run) a -= turn * b.Lags; // the figure has already turned on screen
                        // only drawn, so that the springs go on underneath
                        float mix = MixOf(b);
                        if (mix != 1) { a = rigid[i] + mix * (a - rigid[i]); e *= mix; }
                    }
                    rot[i] = a; float s = MathF.Sin(a), k = MathF.Cos(a);
                    m.A = k; m.B = s; m.C = -s; m.D = k;
                    if (e != 0)
                    {
                        float dx = (b.TipX - b.X) / b.Length, dy = (b.TipY - b.Y) / b.Length, ux = e * (k * dx - s * dy), uy = e * (s * dx + k * dy);
                        m.A += ux * dx; m.B += uy * dx; m.C += ux * dy; m.D += uy * dy;
                    }
                }
                else
                {
                    if (b.Ik != null) SolveIk(b.Ik, gx, gy); else if (b.Path != null) FollowPath(b, simulate, ref gx, ref gy);
                    Aid aid = default; if (b.Helper != null) { aid = Assist(b, simulate, blend, parentRot, ref gx, ref gy); r += aid.Rot; } else r += ikTurn[i];
                    rot[i] = parentRot + r;
                    float s = MathF.Sin(r), k = MathF.Cos(r), sx = 1 + Channels[c + 3] + aid.Sx, sy = 1 + Channels[c + 4] + aid.Sy;
                    m.A = k * sx; m.B = s * sx; m.C = -s * sy; m.D = k * sy;
                    if (aid.Long != 0)
                    {
                        float dx = aid.Ux, dy = aid.Uy, ex = aid.Long * (m.A * dx + m.C * dy), ey = aid.Long * (m.B * dx + m.D * dy), wx = aid.Wide * (m.C * dx - m.A * dy), wy = aid.Wide * (m.D * dx - m.B * dy);
                        m.A += ex * dx - wx * dy; m.B += ey * dx - wy * dy; m.C += ex * dy + wx * dx; m.D += ey * dy + wy * dx;
                    }
                    if (p >= 0)
                    {
                        var q = frame[p]; float A = q.A * m.A + q.C * m.B, B = q.B * m.A + q.D * m.B, C = q.A * m.C + q.C * m.D, D = q.B * m.C + q.D * m.D;
                        m.A = A; m.B = B; m.C = C; m.D = D;
                    }
                    if (b.Volume != null)
                    {
                        sinT[i] = MathF.Sin(Channels[c + 5] * Rad); cosT[i] = MathF.Cos(Channels[c + 5] * Rad);
                        sinN[i] = MathF.Sin(Channels[c + 6] * Rad); cosN[i] = MathF.Cos(Channels[c + 6] * Rad);
                    }
                }
                m.Tx = m.Ty = 0; frame[i] = m; Lengthen(b, ref m); // only this bone's picture gets longer, not what hangs from it
                m.Tx = gx - m.A * b.X - m.C * b.Y; m.Ty = gy - m.B * b.X - m.D * b.Y;
                World[i] = m;
            }
            if (lateForms) { PickForms(true, simulate, blend); BendLattices(true, simulate); }
            if (!simulate && Rig.Forms.Count > 0) { SetForms(false); SetForms(true); }
        }

        /// <summary>Where a bone's pivot is now in the picture space of its parent.</summary>
        void Pivot(Bone b, out float x, out float y)
        {
            x = b.X; y = b.Y; int p = b.Parent;
            for (int k = 0; k < b.Forms.Count; k++) AddForm(b.Forms[k], ref x, ref y);
            if (b.Lattice != null) Bend(b.Lattice, ref x, ref y);
            if (p >= 0 && Rig.Bones[p].Volume != null) Shift(p, x, y, b.DepthInParent, ref x, ref y);
        }

        /// <summary>Move a picture point as the surface of bone b's volume turns and nods.</summary>
        void Shift(int b, float x, float y, float z, ref float ox, ref float oy)
        {
            var v = Rig.Bones[b].Volume; float dx = x - v.Cx, dy = y - v.Cy;
            float nx = dx * cosT[b] + z * sinT[b], nz = z * cosT[b] - dx * sinT[b];
            ox += nx - dx; oy += dy * cosN[b] + nz * sinN[b] - dy;
        }

        // ---- output ----

        public float Alpha(Layer l) => Visible(l) ? Math.Min(1, Math.Max(0, (l.Hidden ? 0 : 1) + Channels[l.AlphaChannel])) : 0;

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
            dirty[l.Index] = false; var rest = l.Rest;
            if (l.Shapes.Count + l.Forms.Count > 0) // o holds the shaped picture until each vertex is posed
            {
                Array.Copy(rest, o, o.Length); rest = o;
                foreach (var s in l.Shapes) { float v = Channels[s.Channel]; if (v != 0) for (int k = 0; k < s.At.Length; k++) { o[2 * s.At[k]] += v * s.Dx[k]; o[2 * s.At[k] + 1] += v * s.Dy[k]; } }
                foreach (var f in l.Forms) AddForm(f, o);
            }
            bool moved = Motion(l, out var own); var lattice = l.Lattice != null && Any(l.Lattice, bent) ? l.Lattice : null;
            for (int i = 0; i < l.Count; i++)
            {
                float x = rest[2 * i], y = rest[2 * i + 1], ox = 0, oy = 0;
                for (int w = 0; w < l.Warps.Count; w++) { float v = Channels[l.Warps[w].Channel]; if (v != 0) y += v * l.Warps[w].Dy[i]; }
                if (moved) { float px = x; x = own.X(px, y); y = own.Y(px, y); }
                if (lattice != null) Bend(lattice, ref x, ref y);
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
