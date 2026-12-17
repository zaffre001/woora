// Which looks of each form are mixed now, and how much of each: where its values put it on the grid, at once or through a spring.
using System;
using System.Linq;

namespace Woora
{
    public sealed partial class Skel
    {
        int[] formNode; float[] formShare; // eight for every form: the corners of the cell of the grid that its controls are in, the last four only with a third control
        // Three for every form. Only a spring needs them: the place on the grid, its speed, how far it was from the value of by at the last step, and that value in the old outfit
        float[] formAt, prevFormAt, formSpeed, formOffset, formOld;
        bool lateForms; float[] heldSwing;     // some form reads a swing. By the chain's first bone, the degrees it is to be taken for, NaN for as it is

        const int Corners = 8;
        void StartForms()
        {
            int n = Rig.Forms.Count; formNode = new int[Corners * n]; formShare = new float[Corners * n]; formAt = new float[3 * n]; prevFormAt = new float[3 * n]; formSpeed = new float[3 * n]; formOffset = new float[3 * n]; formOld = new float[3 * n];
            lateForms = Rig.Forms.Any(f => f.Late); heldSwing = new float[lateForms ? Rig.Bones.Count : 0]; for (int i = 0; i < heldSwing.Length; i++) heldSwing[i] = float.NaN;
        }

        /// <summary>Before the bones are posed, or after it for those that read a swing (late).</summary>
        void PickForms(bool late, bool simulate, float blend)
        {
            foreach (var f in Rig.Forms)
            {
                if (f.Late != late || simulate && late && f.Spring == null) continue; // no bone needs it, so it can wait until it is drawn
                Cell(f, 0, Place(f, 0, simulate, blend), out int c, out float u); Cell(f, 1, Place(f, 1, simulate, blend), out int r, out float v); int k = Corners * f.Index, cols = f.Stops[0].Length, at = c + r * cols;
                formNode[k] = at; formShare[k] = (1 - u) * (1 - v); formNode[k + 1] = at + 1; formShare[k + 1] = u * (1 - v);
                formNode[k + 2] = at + cols; formShare[k + 2] = (1 - u) * v; formNode[k + 3] = at + cols + 1; formShare[k + 3] = u * v;
                if (f.By.Length < 3) continue; Cell(f, 2, Place(f, 2, simulate, blend), out int z, out float w); int sheet = cols * f.Stops[1].Length;
                for (int i = k; i < k + 4; i++) { formNode[i] += z * sheet; formNode[i + 4] = formNode[i] + sheet; formShare[i + 4] = formShare[i] * w; formShare[i] *= 1 - w; }
            }
        }
        /// <summary>The stop at or below the value, and how far it is on the way to the next one. Past the last stop the look stays.</summary>
        static void Cell(Form f, int axis, float v, out int i, out float u)
        {
            i = 0; u = 0; var s = f.Stops[axis]; while (i + 1 < s.Length && s[i + 1] <= v) i++;
            if (i + 1 < s.Length && v > s[i]) u = (v - s[i]) / (s[i + 1] - s[i]);
        }

        /// <summary>Where a form is along one side of its grid: at the value of by, or on its way there. A spring here does in each case what those of the chains do.</summary>
        float Place(Form f, int axis, bool simulate, float blend)
        {
            if (axis >= f.By.Length) return 0; int t = f.Target[axis]; var sp = f.Spring;
            float v = f.Swings[axis] != null ? Swung(f.Swings[axis], simulate) : t < Rig.ChannelCount ? Channels[t] : controls[t - Rig.ChannelCount]; if (sp == null) return v;
            int i = 3 * f.Index + axis; if (float.IsNaN(formAt[i])) formAt[i] = prevFormAt[i] = v; // new after Swap
            if (!simulate) return !primed || Physics == SkelPhysics.Off ? v : prevFormAt[i] + (formAt[i] - prevFormAt[i]) * blend;
            if (dressing == 1) formOld[i] = v;
            else if (dressing == 2) { formAt[i] += v - formOld[i]; prevFormAt[i] += v - formOld[i]; } // other clothes are not a movement
            else if (!primed || resting) { formAt[i] = prevFormAt[i] = v; formSpeed[i] = formOffset[i] = 0; }
            else
            {
                float w = 2 * MathF.PI * sp.Freq, was = formAt[i]; prevFormAt[i] = was;
                if (Physics == SkelPhysics.Run)
                {
                    formSpeed[i] = (formSpeed[i] + w * w * Step * (v - was)) / (1 + 2 * sp.Damping * w * Step); // the drag of the new speed, so that no damping is too strong for a step
                    formAt[i] = was + formSpeed[i] * Step; formOffset[i] = formAt[i] - v;
                }
                else // goes along with the value, and let go it has that speed, but none that would carry it across the whole grid
                {
                    var s = f.Stops[axis]; float moved = v - (was - formOffset[i]), most = w * (s[s.Length - 1] - s[0]); if (Physics == SkelPhysics.Off) formOffset[i] = 0;
                    formAt[i] = v + formOffset[i]; prevFormAt[i] = formAt[i] - moved; formSpeed[i] = Math.Min(most, Math.Max(-most, moved / Step));
                }
            }
            return formAt[i];
        }

        /// <summary>How far a chain swings, in degrees: the turn of each link away from where the stiff chain would have it, averaged as directions.
        /// For a chain drawn straight that is how far the line from root to tip has turned. 0 when the chain is stiff or off.</summary>
        float Swung(Chain c, bool simulate)
        {
            if (!float.IsNaN(heldSwing[c.First])) return heldSwing[c.First]; if (!live[c.First]) return 0;
            float mix = simulate ? MixOf(Rig.Bones[c.First]) : 1, s = 0, k = 0; // what is drawn is mixed already
            for (int i = c.First; i < c.First + c.Count; i++) { float a = mix * (rot[i] - rigid[i]); s += MathF.Sin(a); k += MathF.Cos(a); }
            return MathF.Atan2(s, k) * (180 / MathF.PI);
        }
        /// <summary>How far a chain swings as it is drawn now. Only in a rig with a form that reads a swing.</summary>
        internal float SwingOf(Chain c) => Swung(c, false);
        /// <summary>Forms take the chain to swing this far from the next Update or Settle on, whatever it does, so that a look can be shown.</summary>
        internal void HoldSwing(Chain c, float degrees) { if (heldSwing.Length > 0) heldSwing[c.First] = degrees; }

        /// <summary>Adds what forms do to the opacity, colours and places of layers. Only for drawing, once after Evaluate.</summary>
        void SetForms(bool late)
        {
            foreach (var f in Rig.Forms)
            {
                if (f.Late != late || f.Sets.Length == 0) continue;
                for (int k = Corners * f.Index, end = k + Corners; k < end; k++) { float w = formShare[k]; if (w == 0) continue; var to = f.SetTo[formNode[k]]; if (to != null) for (int i = 0; i < to.Length; i++) Channels[f.Sets[i]] += w * to[i]; }
            }
        }

        /// <summary>Adds what the form does now to x, y pairs, of which At names the ones that move.</summary>
        void AddForm(FormUse use, float[] o)
        {
            for (int k = Corners * use.Form.Index, end = k + Corners; k < end; k++)
            {
                float w = formShare[k]; if (w == 0) continue; var m = use.Move[formNode[k]]; if (m == null) continue; var at = use.At;
                for (int i = 0; i < at.Length; i++) { o[2 * at[i]] += w * m[2 * i]; o[2 * at[i] + 1] += w * m[2 * i + 1]; }
            }
        }
        void AddForm(FormUse use, ref float x, ref float y) // for the pivot of a bone
        {
            for (int k = Corners * use.Form.Index, end = k + Corners; k < end; k++) { float w = formShare[k]; if (w == 0) continue; var m = use.Move[formNode[k]]; if (m != null) { x += w * m[0]; y += w * m[1]; } }
        }
        /// <summary>How far point i of a form is moved now, in pixels of the picture.</summary>
        public void FormPoint(Form f, int i, out float dx, out float dy)
        {
            dx = dy = 0; for (int k = Corners * f.Index, end = k + Corners; k < end; k++) { float w = formShare[k]; if (w == 0) continue; var m = f.PointMoves[formNode[k]]; if (m != null) { dx += w * m[2 * i]; dy += w * m[2 * i + 1]; } }
        }
    }
}
