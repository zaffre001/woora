// Puts bones on the paths that they follow.
using System;

namespace Woora
{
    public sealed partial class Skel
    {
        Spline[] curves;        // by path: the curve as it is now, seen from the parent of the first bone
        double[][] onPath;      // by path, four for each place: where it is on the canvas, and the direction of the curve there
        float[] pathMix, pathPast, pathGain; // by path: how far it is on, how far a bone is past an end, and how much longer than drawn the way between two bones is
        float[] ownX, ownY;     // by bone: where it would be without its path
        float[] pathTurn;       // by bone: its turn at the last step, to see when it starts again after a whole one. Empty without paths

        void StartPaths()
        {
            int n = Rig.Paths.Count, all = n == 0 ? 0 : Rig.Bones.Count; curves = new Spline[n]; onPath = new double[n][]; pathMix = new float[n]; pathPast = new float[n]; pathGain = new float[n];
            ownX = new float[all]; ownY = new float[all]; pathTurn = new float[all];
            foreach (var p in Rig.Paths) { curves[p.Index] = new Spline(p.Count, p.Closed); onPath[p.Index] = new double[4 * p.Places.Length]; }
        }

        /// <summary>Canvas pixels by which a bone lies past an end of an open curve, beyond what it does in the picture. 0 on a closed one or when the path is off.</summary>
        public float PastEnd(BonePath p) => pathPast[p.Index];

        /// <summary>A place on the curve as it is now, told by its share of the way: 0 is the first point, 1 the last, or the first again on a closed curve. angle: the direction there, degrees clockwise from the right.</summary>
        public void PathPoint(BonePath p, float share, out float x, out float y, out float angle)
        {
            Shape(p, out var m); var c = curves[p.Index]; c.At(share * c.Length, out double lx, out double ly, out double tx, out double ty);
            x = (float)m.X(lx, ly); y = (float)m.Y(lx, ly); angle = (float)(Math.Atan2(m.B * tx + m.D * ty, m.A * tx + m.C * ty) * (180 / Math.PI));
        }
        /// <summary>Where one of the points that the curve goes through is now.</summary>
        public void PathKnot(BonePath p, int i, out float x, out float y) { Shape(p, out var m); var c = curves[p.Index]; x = (float)m.X(c.X[i], c.Y[i]); y = (float)m.Y(c.X[i], c.Y[i]); }

        /// <summary>From the space of the bones' parent to the canvas. A figure that is larger has longer paths, and one whose limb has lengthened does not.</summary>
        struct Space
        {
            public double A, B, C, D, Px, Py, Gx, Gy; // turn and size, the parent's pivot, and where that is now
            public double X(double x, double y) => A * (x - Px) + C * (y - Py) + Gx;
            public double Y(double x, double y) => B * (x - Px) + D * (y - Py) + Gy;
        }

        /// <summary>Works out the curve from the bones that carry it. False when their parent is squashed flat.</summary>
        bool Shape(BonePath p, out Space m)
        {
            m = new Space { A = 1, D = 1 }; int up = Rig.Bones[p.Bones[0]].Parent;
            if (up >= 0) { var f = frame[up]; var b = Rig.Bones[up]; m = new Space { A = f.A, B = f.B, C = f.C, D = f.D, Px = b.X, Py = b.Y, Gx = World[up].X(b.X, b.Y), Gy = World[up].Y(b.X, b.Y) }; }
            double det = m.A * m.D - m.C * m.B; if (Math.Abs(det) < 1e-9) return false;
            var c = curves[p.Index]; bool moved = c.Length == 0;
            for (int i = 0; i < p.Count; i++)
            {
                float x = p.Rest[2 * i], y = p.Rest[2 * i + 1]; double dx = 0, dy = 0;
                for (int k = 4 * i; k < 4 * i + 4; k++) // only what the bones add, so that the picture stays as it is to the last digit
                {
                    float w = p.Weight[k]; if (w == 0) break; int b = p.BoneIx[k]; float qx = x, qy = y; if (Rig.Bones[b].Volume != null) Shift(b, x, y, p.Z[k], ref qx, ref qy);
                    dx += w * ((double)World[b].X(qx, qy) - x); dy += w * ((double)World[b].Y(qx, qy) - y);
                }
                dx = x + dx - m.Gx; dy = y + dy - m.Gy; double lx = (m.D * dx - m.C * dy) / det + m.Px, ly = (m.A * dy - m.B * dx) / det + m.Py;
                if (lx != c.X[i] || ly != c.Y[i]) { c.X[i] = lx; c.Y[i] = ly; moved = true; }
            }
            if (moved) c.Fit(); return true;
        }

        /// <summary>Finds the places of all bones of a path, when the first one is about to be posed.</summary>
        void SolvePath(BonePath p)
        {
            int n = p.Index; float mix = Math.Min(1, Math.Max(0, p.Mix + Channels[p.MixChannel])); pathMix[n] = pathPast[n] = 0; pathGain[n] = 1;
            if (mix == 0 || !Shape(p, out var m)) return;
            var c = curves[n]; var at = onPath[n]; double all = c.Length, most = 1 + p.Stretch, grown = all / p.Line.Length, slide = Channels[p.SlideChannel] * all, apart = p.SpacingChannel < 0 ? 1 : Math.Max(0, 1 + Channels[p.SpacingChannel]), past = 0;
            grown = Math.Min(most, Math.Max(1 / most, grown)); // places keep their share of a curve that changes its length, as far as stretch goes
            for (int i = 0; i < p.Places.Length; i++)
            {
                ref var o = ref p.Places[i]; double s = grown * (o.First + o.Way * apart) + slide; c.At(s, out double x, out double y, out double tx, out double ty); Rig.Beside(ref o, x, y, tx, ty, out x, out y);
                if (!p.Closed) past = Math.Max(past, Math.Max(Math.Max(0, -s) - Math.Max(0, -o.S), Math.Max(0, s - all) - Math.Max(0, o.S - p.Line.Length)));
                x = o.X + (x - o.Fx); y = o.Y + (y - o.Fy); at[4 * i] = m.X(x, y); at[4 * i + 1] = m.Y(x, y); at[4 * i + 2] = m.A * tx + m.C * ty; at[4 * i + 3] = m.B * tx + m.D * ty;
            }
            pathMix[n] = mix; pathGain[n] = (float)(grown * apart); pathPast[n] = past > 1e-4 ? (float)past : 0;
        }

        /// <summary>Called for each bone of a path when it is about to be posed. (gx, gy) is where its parent and its own channels put the pivot.</summary>
        void FollowPath(Bone b, bool simulate, ref float gx, ref float gy)
        {
            var p = b.Path; int i = b.Index, k = b.PathLink; if (k == 0) SolvePath(p);
            ownX[i] = gx; ownY[i] = gy; ikTurn[i] = longer[i].Share = 0; float mix = pathMix[p.Index]; if (mix == 0 || !primed) ikFull[i] = 0;
            if (mix > 0)
            {
                var at = onPath[p.Index]; double x = at[4 * k], y = at[4 * k + 1]; gx += (float)(mix * (x - gx)); gy += (float)(mix * (y - gy));
                if (p.Turn != PathTurn.Keep)
                {
                    ref var o = ref p.Places[k]; int c = i * Rig.PerBone; bool next = k + 1 < p.Places.Length, aims = next && p.Turn == PathTurn.Chain;
                    // where it points in the picture, and where it should now; seen from its parent, where a stretched parent is no longer stretched
                    double wx = o.Tx, wy = o.Ty, dx = at[4 * k + 2], dy = at[4 * k + 3], lx = wx, ly = wy, far = pathGain[p.Index];
                    if (next)
                    {
                        ref var to = ref p.Places[k + 1]; lx = to.X - o.X; ly = to.Y - o.Y; double vx = at[4 * k + 4] - x, vy = at[4 * k + 5] - y, sx = (1 + Channels[c + 3]) * lx, sy = (1 + Channels[c + 4]) * ly;
                        if (aims) { wx = sx; wy = sy; dx = vx; dy = vy; }
                        double l = Math.Sqrt(sx * sx + sy * sy); far = l > 1e-6 && IntoParent(b, ref vx, ref vy, frame) ? Math.Sqrt(vx * vx + vy * vy) / l : 1;
                    }
                    if (IntoParent(b, ref dx, ref dy, frame) && dx * dx + dy * dy > 1e-10 && wx * wx + wy * wy > 1e-10) Turn(i, Math.Atan2(wx * dy - wy * dx, wx * dx + wy * dy), Own(i), mix);
                    else ikTurn[i] = mix * ikFull[i]; // no way to go: the last one stays
                    double most = 1 + p.Stretch, l2 = Math.Sqrt(lx * lx + ly * ly); far = mix * (Math.Min(most, Math.Max(1 / most, far)) - 1);
                    if (Math.Abs(far) > 1e-6 && l2 > 1e-6) longer[i] = new Longer { Share = (float)far, X = (float)(lx / l2), Y = (float)(ly / l2) };
                }
            }
            if (!simulate) return;
            // after most of a round the turn starts again from the other side. What hangs from the bone is told, as when the whole figure goes round
            if (primed && Math.Abs(ikFull[i] - pathTurn[i]) > MathF.PI) for (int j = 0; j < slack.Length; j++) slack[j] = Fresh;
            pathTurn[i] = ikFull[i];
        }

        /// <summary>For MoveTo: the way from where the bone would be without its path, as far as the path has taken it from there. Otherwise calls would add up.</summary>
        void FromPath(Bone b, float x, float y, ref double dx, ref double dy) { if (pathMix[b.Path.Index] > 0) { dx = (double)x - ownX[b.Index]; dy = (double)y - ownY[b.Index]; } }
    }
}
