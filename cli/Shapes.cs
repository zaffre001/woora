// Command line side of shapes.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Skel2D.Cli
{
    static partial class Program
    {
        /// <summary>Shapes that no control drives: range shows them as they are.</summary>
        static IEnumerable<string> LooseShapes() => rig.Shapes.Where(n => !rig.Controls.Any(c => c.Drive.Any(d => d.channel == rig.Targets[n])));

        /// <summary>add(path, message, hint)</summary>
        static void CheckShapes(Action<string, string, string> add)
        {
            foreach (var n in rig.Shapes)
            {
                var s = new Skel(rig); s.Set(n, 1); s.Update(0);
                foreach (var (l, bad, x, y) in Folded(s, true)) // warps are at 0 here, so nothing folds on purpose
                    if (l.Shapes.Any(u => u.Channel == rig.Targets[n])) add("shapes." + n, $"layer \"{l.Name}\" folds or tears at 1: {bad} triangles, near ({x:0}, {y:0})", "move less, or spread the move with points and a larger radius");
            }
        }

        /// <summary>A dot on every mesh vertex, and where it is in the picture as far as there is room. X and Y turn canvas pixels into picture pixels.</summary>
        static void OverlayVertices(Pen pen, Skel s, Func<float, float> X, Func<float, float> Y)
        {
            var taken = new HashSet<(int, int)>(); // squares of 4 pixels that hold a dot or a number
            IEnumerable<(int, int)> Box(float x, float y, float w, float h) { for (int j = (int)y / 4; j <= (int)(y + h) / 4; j++) for (int i = (int)x / 4; i <= (int)(x + w) / 4; i++) yield return (i, j); }
            var dots = new List<(Layer l, int i, float x, float y)>();
            foreach (var l in rig.Layers.Where(l => l.Count > 0 && s.Alpha(l) > 0 && (raster.Only == null || raster.Only.Contains(l.Name)) && (raster.Hide == null || !raster.Hide.Contains(l.Name))))
            {
                var v = s.Vertices(l); for (int i = 0; i < l.Count; i++) { float x = X(v[2 * i]), y = Y(v[2 * i + 1]); if (x >= 0 && y >= 0 && x < pen.W && y < pen.H) dots.Add((l, i, x, y)); }
            }
            foreach (var d in dots) { pen.Circle(d.x, d.y, 2.6f, 0xFFFFFF); pen.Circle(d.x, d.y, 1.8f, Hue[d.l.Index % Hue.Length]); taken.UnionWith(Box(d.x - 1, d.y - 1, 2, 2)); }
            foreach (var d in dots)
            {
                string t = $"{d.l.Rest[2 * d.i]:0},{d.l.Rest[2 * d.i + 1]:0}"; float w = Pen.Width(t, 1), x = d.x + 3, y = d.y + 4; // below its dot, between two rows of the mesh
                if (x + w > pen.W || y + 8 > pen.H || Box(x, y, w, 7).Any(taken.Contains)) continue;
                pen.Text(x, y, t, Hue[d.l.Index % Hue.Length], 1, 0xFFFFFF); taken.UnionWith(Box(x, y, w, 7));
            }
        }
    }
}
