// Which looks of each form are mixed now, and how much of each.
using System;

namespace Woora
{
    public sealed partial class Skel
    {
        int[] formNode; float[] formShare; // four for every form: the corners of the cell of the grid that its controls are in

        void StartForms() { formNode = new int[4 * Rig.Forms.Count]; formShare = new float[4 * Rig.Forms.Count]; }

        /// <summary>After the channels and controls have their values.</summary>
        void PickForms()
        {
            foreach (var f in Rig.Forms)
            {
                Cell(f, 0, out int c, out float u); Cell(f, 1, out int r, out float v); int k = 4 * f.Index, cols = f.Stops[0].Length, at = c + r * cols;
                formNode[k] = at; formShare[k] = (1 - u) * (1 - v); formNode[k + 1] = at + 1; formShare[k + 1] = u * (1 - v);
                formNode[k + 2] = at + cols; formShare[k + 2] = (1 - u) * v; formNode[k + 3] = at + cols + 1; formShare[k + 3] = u * v;
            }
        }
        /// <summary>The stop at or below the value, and how far it is on the way to the next one. Past the last stop the look stays.</summary>
        void Cell(Form f, int axis, out int i, out float u)
        {
            i = 0; u = 0; var s = f.Stops[axis]; if (axis >= f.Target.Length) return;
            int t = f.Target[axis]; float v = t < Rig.ChannelCount ? Channels[t] : controls[t - Rig.ChannelCount];
            while (i + 1 < s.Length && s[i + 1] <= v) i++;
            if (i + 1 < s.Length && v > s[i]) u = (v - s[i]) / (s[i + 1] - s[i]);
        }

        /// <summary>Adds what the form does now to x, y pairs, of which At names the ones that move.</summary>
        void AddForm(FormUse use, float[] o)
        {
            for (int k = 4 * use.Form.Index, end = k + 4; k < end; k++)
            {
                float w = formShare[k]; if (w == 0) continue; var m = use.Move[formNode[k]]; if (m == null) continue; var at = use.At;
                for (int i = 0; i < at.Length; i++) { o[2 * at[i]] += w * m[2 * i]; o[2 * at[i] + 1] += w * m[2 * i + 1]; }
            }
        }
        void AddForm(FormUse use, ref float x, ref float y) // for the pivot of a bone
        {
            for (int k = 4 * use.Form.Index, end = k + 4; k < end; k++) { float w = formShare[k]; if (w == 0) continue; var m = use.Move[formNode[k]]; if (m != null) { x += w * m[0]; y += w * m[1]; } }
        }
        /// <summary>How far point i of a form is moved now, in pixels of the picture.</summary>
        public void FormPoint(Form f, int i, out float dx, out float dy)
        {
            dx = dy = 0; for (int k = 4 * f.Index, end = k + 4; k < end; k++) { float w = formShare[k]; if (w == 0) continue; var m = f.PointMoves[formNode[k]]; if (m != null) { dx += w * m[2 * i]; dy += w * m[2 * i + 1]; } }
        }
    }
}
