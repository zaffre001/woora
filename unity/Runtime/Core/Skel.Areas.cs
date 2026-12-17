// Where the areas and points of the rig are now.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Skel2D
{
    public sealed partial class Skel
    {
        float[][] outlines; int[] outlined; int posed; // the pose each outline was worked out for, and the pose now

        void StartAreas()
        {
            outlined = new int[Rig.Areas.Count]; outlines = new float[outlined.Length][];
            for (int i = 0; i < outlines.Length; i++) outlines[i] = new float[2 * Rig.Areas[i].Count];
        }

        /// <summary>The outline of an area as x, y pairs in canvas pixels. The array is reused every frame.</summary>
        public float[] Area(string name) => Area(Rig.FindArea(name));
        public float[] Area(Area a)
        {
            var o = outlines[a.Index]; if (outlined[a.Index] == posed) return o;
            outlined[a.Index] = posed;
            for (int i = 0; i < a.Count; i++) // as in Vertices, without warps
            {
                float x = a.Rest[2 * i], y = a.Rest[2 * i + 1], ox = 0, oy = 0;
                for (int k = 4 * i; k < 4 * i + 4; k++)
                {
                    float w = a.Weight[k]; if (w == 0) break;
                    int b = a.BoneIx[k]; float qx = x, qy = y;
                    if (Rig.Bones[b].Volume != null) Shift(b, x, y, a.Z[k], ref qx, ref qy);
                    ox += w * World[b].X(qx, qy); oy += w * World[b].Y(qx, qy);
                }
                o[2 * i] = ox; o[2 * i + 1] = oy;
            }
            return o;
        }

        /// <summary>Whether a canvas point is in an area. What an outline laps over twice, as in a deep fold, is inside too.</summary>
        public bool Inside(string name, float x, float y) => Inside(Rig.FindArea(name), x, y);
        public bool Inside(Area a, float x, float y)
        {
            var p = Area(a); int wind = 0; // how often the outline goes around the point; mirrored it goes the other way
            for (int i = 0, j = 2 * a.Count - 2; i < 2 * a.Count; j = i, i += 2)
            {
                float ay = p[j + 1], by = p[i + 1]; if (ay <= y == by <= y) continue;
                float side = (p[i] - p[j]) * (y - ay) - (x - p[j]) * (by - ay); // to the right of the point?
                if (by > ay) { if (side > 0) wind++; } else if (side < 0) wind--;
            }
            return wind != 0;
        }

        /// <summary>The area at a canvas point, or null. Where areas overlap it is the one written last.</summary>
        public string Hit(float x, float y)
        {
            for (int i = Rig.Areas.Count - 1; i >= 0; i--) if (Inside(Rig.Areas[i], x, y)) return Rig.Areas[i].Name;
            return null;
        }

        /// <summary>Where a point is in canvas pixels, and which way its own right-pointing axis points on screen: degrees clockwise, -180 to 180.</summary>
        public void Point(string name, out float x, out float y, out float angle) => Point(Rig.FindPoint(name), out x, out y, out angle);
        public void Point(AttachPoint p, out float x, out float y, out float angle)
        {
            int b = p.Bone; var m = World[b]; float px = p.X, py = p.Y, dx = p.Dx, dy = p.Dy;
            if (Rig.Bones[b].Volume != null) { Shift(b, p.X, p.Y, p.Z, ref px, ref py); dy = dy * cosN[b] - dx * sinT[b] * sinN[b]; dx *= cosT[b]; } // turns like something stiff that is fixed to the body
            x = m.X(px, py); y = m.Y(px, py);
            m = frame[b]; float u = m.A * dx + m.C * dy, v = m.B * dx + m.D * dy; // through scaling and mirroring too, but like a hand it does not skew with a limb that has lengthened
            angle = u * u + v * v > 1e-12f ? MathF.Atan2(v, u) * (180 / MathF.PI) : 180 / MathF.PI * rot[b] + p.Angle; // squashed flat: no way to see it
        }
    }
}
