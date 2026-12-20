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
        float[] covered; int covers;                           // Cover() shares, and how many are above 0
        float[] rot;                                           // turned angle of each bone, radians
        float[] sinT, cosT, sinN, cosN;                        // turn and nod
        internal struct Ball { public bool Turned; public float Cx, Cy, SinT, CosT, SinN, CosN; }
        internal Ball[] balls;                                          // the same of each bone in one place, with the middle of its volume, for Skin
        float[][] verts; bool[] dirty;
        int[][] runs;                                          // for each layer, see Runs
        bool primed; float carry, driven;                      // driven: wind coming from controls

        public Skel(Rig rig)
        {
            if (!rig.Ok) throw new InvalidOperationException("the rig has errors:\n" + string.Join("\n", rig.Issues));
            Start(rig); Refresh();
        }
        /// <summary>Makes room for a rig. Swap calls it again for another one, so what is made here must be made anew, and numbers that are kept for longer stay as they are.</summary>
        void Start(Rig rig)
        {
            Rig = whole = rig; int n = rig.Bones.Count;
            World = new Mat[n]; Channels = new float[rig.ChannelCount]; controls = new float[rig.Controls.Count];
            manual = new float[rig.ChannelCount + rig.Controls.Count]; covered = new float[manual.Length]; covers = 0;
            rot = new float[n]; StartPlay();
            sinT = new float[n]; cosT = new float[n]; sinN = new float[n]; cosN = new float[n];
            balls = new Ball[n]; for (int i = 0; i < n; i++) { var v = rig.Bones[i].Volume; if (v != null) { balls[i].Cx = v.Cx; balls[i].Cy = v.Cy; } }
            StartPhysics(); StartHair(); StartIk(); StartPaths(); StartHelpers(); StartSkins(); StartOrder(); StartAreas(); StartForms(); StartLattices();
            verts = new float[rig.Layers.Count][]; dirty = new bool[verts.Length];
            runs = new int[verts.Length][];
            for (int i = 0; i < verts.Length; i++) { verts[i] = new float[2 * rig.Layers[i].Count]; runs[i] = Runs(rig.Layers[i]); }
            if (pulled.Length == 0) Rebind(); // Swap does so by itself, once everything is in its place
        }

        /// <summary>Hold a control or channel at a value, added on top of the clip. 0 releases it.</summary>
        public void Set(string name, float value)
        {
            if (!Rig.Targets.TryGetValue(name, out int i)) throw new ArgumentException($"nothing named \"{name}\" can be set. {Names.Hint(name, Rig.Targets.Keys)}");
            manual[i] = value;
        }
        public void ClearSet() { Array.Clear(manual, 0, manual.Length); }

        /// <summary>How much of what the clips do with a control or channel is hidden, 0..1, so that Set takes their place there and everything else plays on. 0 gives it back to them.
        /// Expressions still add to it, and it does not hide wind.</summary>
        public void Cover(string name, float share)
        {
            if (!Rig.Targets.TryGetValue(name, out int i)) throw new ArgumentException($"nothing named \"{name}\" can be covered. {Names.Hint(name, Rig.Targets.Keys)}");
            if (covered[i] > 0) covers--; covered[i] = share > 0 ? Math.Min(1, share) : 0; if (covered[i] > 0) covers++;
        }
        void Uncover() // the clips' share, once they are mixed
        {
            for (int i = 0; i < Channels.Length; i++) Channels[i] *= 1 - covered[i];
            for (int i = 0; i < controls.Length; i++) controls[i] *= 1 - covered[Channels.Length + i];
        }

        /// <summary>Jump to a time with the springs already settled into the clip's rhythm. Lanes above 0 stay at their own time. No event is told.</summary>
        public void Settle(float at = 0, float seconds = 0)
        {
            Land(); RestBends(); primed = false; Dress(); carry = 0; Array.Clear(angle, 0, angle.Length); Array.Clear(speed, 0, speed.Length);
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
                StepTurn(); carry -= Step; StepVoices(); StepFaces(); if (dents.Count > 0 || pulling) StepBends(); if (welds.Count > 0) StepWelds();
                Simulate();
            }
            if (carry < 0) carry = 0;
            if (falls.Count > 0 && dt > 0) { StepFalls(dt); StepHoldings(dt); } WrapVoices(); Refresh(); Listen(); Tell();
        }

        // ---- evaluation ----

        void Evaluate(float ahead)
        {
            Array.Clear(Channels, 0, Channels.Length); Array.Clear(controls, 0, controls.Length);
            MixVoices(ahead); if (covers > 0) Uncover();
            for (int i = 0; i < manual.Length; i++) if (manual[i] != 0) Put(i, manual[i]);
            driven = 0; if (faces.Length > 0) MixFaces(ahead);
            for (int i = 0; i < controls.Length; i++)
            {
                var c = Rig.Controls[i]; float v = Math.Min(c.Max, Math.Max(c.Min, controls[i])); controls[i] = v;
                if (v != 0) foreach (var (ch, g) in c.Drive) { Channels[ch] += v * g; if (ch == Rig.WindChannel) driven += v * g; }
            }
            if (kept.Count > 0) for (int i = 0; i < keptTurn.Length; i++) if (keptTurn[i] != 0) Channels[i * Rig.PerBone] += keptTurn[i] * (180 / MathF.PI);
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
            for (int i = 0; i < Rig.Bones.Count; i++)
            {
                if (Rig.Bones[i].Volume == null) continue; ref var v = ref balls[i]; v.Turned = Channels[i * Rig.PerBone + 5] != 0 || Channels[i * Rig.PerBone + 6] != 0; // not turned, Shift moves nothing
                v.SinT = sinT[i]; v.CosT = cosT[i]; v.SinN = sinN[i]; v.CosN = cosN[i];
            }
            posed++; welded++; // areas are worked out again when asked for
            for (int i = 0; i < dirty.Length; i++) dirty[i] = true; PickOrder(); if (faces.Length > 0) PickFaces(); foreach (var h in hands) ReachHand(h); if (joints.Count > 0) PlaceWelds();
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
                    if (simulate) { if (b.Chain.Mass != null) SwingMass(b, i, p, parentRot); else Swing(b, i, gx, gy, target); if (hands.Count > 0 && gripOf[b.Chain.First] is Grip grip) HoldLink(grip, b, i, gx, gy, parentRot, target); }
                    // drawn a little behind the last step, so that uneven frame times stay smooth
                    float a = simulate ? angle[i] : prevAngle[i] + (angle[i] - prevAngle[i]) * blend, e = simulate ? stretch[i] : prevStretch[i] + (stretch[i] - prevStretch[i]) * blend;
                    if (!simulate)
                    {
                        if (!primed) a = target; else if (turn != 0 && Physics == SkelPhysics.Run) a -= turn * b.Lags; // the figure has already turned on screen
                        // only drawn, so that the springs go on underneath
                        float mix = MixOf(b);
                        if (mix != 1) { a = rigid[i] + mix * (a - rigid[i]); e *= mix; }
                    }
                    e += pulled[i]; rot[i] = a; float s = MathF.Sin(a), k = MathF.Cos(a);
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
            dirty[l.Index] = false; Skin(l, Before(l, o), o, runs[l.Index]); return o;
        }

        /// <summary>The picture of a layer now, before the bones move it: Rest itself if it is as drawn, else o, filled.</summary>
        internal float[] Before(Layer l, float[] o)
        {
            var rest = BeforeWeld(l, o); var joint = jointOf[l.Index]; bool loose = joints.Count > 0 && HoldsPieces(l), dented = dentOf[l.Index].Length > 0; if (joint == null && !loose && !dented) return rest;
            if (rest != o) { Array.Copy(rest, o, 2 * l.Count); rest = o; } int n = 2 * (l.Count - l.Loose);
            if (joint != null) AddWeld(joint, l, o, n); if (loose) BendPieces(l, o); if (dented) AddDents(l, o, n); return rest;
        }
        /// <summary>The same without what holds it: welds and hands.</summary>
        float[] BeforeWeld(Layer l, float[] o)
        {
            var rest = l.Rest; int n = 2 * (l.Count - l.Loose); // pieces that have come off lie in the canvas, and nothing here moves them
            foreach (var t in l.Tucks)
            {
                if (!gathered[t.Index]) continue; Own(); var at = t.At; var dx = t.Dx; var dy = t.Dy;
                for (int k = 0; k < at.Length; k++) { int i = 2 * at[k]; o[i] += dx[k]; o[i + 1] += dy[k]; }
            }
            foreach (var s in l.Shapes)
            {
                float v = Channels[s.Channel]; if (v == 0) continue; Own(); var at = s.At; var dx = s.Dx; var dy = s.Dy;
                for (int k = 0; k < at.Length; k++) { int i = 2 * at[k]; o[i] += v * dx[k]; o[i + 1] += v * dy[k]; }
            }
            foreach (var f in l.Forms) { Own(); AddForm(f, o); }
            foreach (var warp in l.Warps) { float v = Channels[warp.Channel]; if (v == 0) continue; Own(); var dy = warp.Dy; for (int i = 1, k = 0; i < n; i += 2, k++) o[i] += v * dy[k]; }
            if (Motion(l, out var own)) { Own(); for (int i = 0; i < n; i += 2) { float x = o[i], y = o[i + 1]; o[i] = own.A * x + own.C * y + own.Tx; o[i + 1] = own.B * x + own.D * y + own.Ty; } }
            if (l.Lattice != null && Any(l.Lattice, bent)) { Own(); for (int i = 0; i < n; i += 2) Bend(l.Lattice, ref o[i], ref o[i + 1]); }
            return rest;

            void Own() { if (rest == o) return; Array.Copy(rest, o, 2 * l.Count); rest = o; }
        }

        /// <summary>The vertices of a layer in runs that one bone holds alone: first vertex and bone, or -1 for a run whose vertices hang from several.</summary>
        internal static int[] Runs(Layer l)
        {
            var to = new List<int>(); int last = -2;
            for (int i = 0; i < l.Count; i++) { int b = l.Weight[4 * i] == 1 && l.Weight[4 * i + 1] == 0 ? l.BoneIx[4 * i] : -1; if (b != last) { to.Add(i); to.Add(b); last = b; } }
            return to.ToArray();
        }

        /// <summary>Moves places of the picture along with the bones. This is where most of the time goes, so it is written out, and whatever is the same for many vertices is taken out of the loops.
        /// The casts are for Mono, which would keep more digits than a float has: with them every runtime gives what Shift, X and Y give.</summary>
        void Skin(Layer l, float[] rest, float[] o, int[] run)
        {
            var world = World; var ball = balls; var weight = l.Weight; var bone = l.BoneIx; var depth = l.Z;
            for (int r = 0; r < run.Length; r += 2)
            {
                int first = run[r], end = r + 2 < run.Length ? run[r + 2] : l.Count, only = run[r + 1];
                if (only >= 0 && !ball[only].Turned)
                {
                    var m = world[only]; float A = m.A, B = m.B, C = m.C, D = m.D, Tx = m.Tx, Ty = m.Ty;
                    for (int i = 2 * first; i < 2 * end; i += 2) { float x = rest[i], y = rest[i + 1]; o[i] = A * x + C * y + Tx; o[i + 1] = B * x + D * y + Ty; }
                    continue;
                }
                for (int i = first; i < end; i++)
                {
                    float x = rest[2 * i], y = rest[2 * i + 1], ox = 0, oy = 0;
                    for (int k = 4 * i, last = k + 4; k < last; k++)
                    {
                        float w = weight[k]; if (w == 0) break;
                        int b = bone[k]; float qx = x, qy = y; ref var v = ref ball[b];
                        if (v.Turned) // as in Shift
                        {
                            float dx = x - v.Cx, dy = y - v.Cy, z = depth[k], nx = dx * v.CosT + z * v.SinT, nz = z * v.CosT - dx * v.SinT;
                            qx = (float)(x + (nx - dx)); qy = (float)(y + (dy * v.CosN + nz * v.SinN - dy));
                        }
                        ref var m = ref world[b]; ox += w * (float)(m.A * qx + m.C * qy + m.Tx); oy += w * (float)(m.B * qx + m.D * qy + m.Ty);
                    }
                    o[2 * i] = ox; o[2 * i + 1] = oy;
                }
            }
        }
    }
}
