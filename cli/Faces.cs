// Command line side of faces and of the cells of sheets.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Woora.Cli
{
    static partial class Program
    {
        static readonly Face Plain = new Face { Name = FaceGroup.Neutral };

        /// <summary>The fields of two objects as one, so that what a rig does not use need not be named in its report. B may be null.</summary>
        sealed class Both { public object A, B; }
        /// <summary>An object whose fields are only known while running.</summary>
        sealed class Fields { public List<(string, object)> All; }
        static IEnumerable<(string name, object value)> FieldsOf(object o) => o is Fields f ? f.All : o is Both b ? FieldsOf(b.A).Concat(b.B == null ? Enumerable.Empty<(string, object)>() : FieldsOf(b.B)) : o.GetType().GetProperties().Select(p => (p.Name, p.GetValue(o)));

        static object InfoFaces()
        {
            object cells = null, faces = null;
            if (rig.Layers.Any(l => l.Cell != null)) cells = new { cells = rig.Layers.Where(l => l.Cell != null).Select(l => new { layer = l.Name, image = l.File, cell = new[] { l.Cell.X, l.Cell.Y, l.Cell.W, l.Cell.H } }) };
            if (rig.FaceGroups.Count > 0) faces = new { faces = rig.FaceGroups.Select(g => new
            {
                name = g.Name, @default = Usual(g).Name, fade = g.Fade, blink = g.Blink?.Name,
                options = g.Options.Cast<Face>().Select(o => new { name = o.Name, show = o.Show.Select(i => rig.Layers[i].Name), hide = o.Hide.Select(i => rig.Layers[i].Name), set = o.Holds.Select(h => $"{h.Name} {h.Value:0.###}") }),
                clips = rig.Clips.Values.Where(c => c.Faces?[g.Index] != null).Select(c => new { name = c.Name, keys = c.Faces[g.Index].Time.Select((t, i) => $"{t:0.###} {NameAt(g, c.Faces[g.Index].Face[i])}") })
            }) };
            return cells == null ? faces : new Both { A = cells, B = faces };
        }
        static string NameAt(FaceGroup g, int face) => face < 0 ? "null" : face < g.Options.Count ? g.Options[face].Name : FaceGroup.Neutral;

        /// <summary>Applies --face smile or --face eyes=wink,mouth=smile</summary>
        static void FaceOption(Skel s)
        {
            foreach (var p in List("face") ?? new string[0])
            {
                var kv = p.Split('='); if (kv.Length > 2) throw new Fail($"--face expects a face or group=face, got \"{p}\"");
                if (kv.Length == 2) s.Face(kv[1].Trim(), kv[0].Trim(), 0); else s.Face(p, null, 0);
            }
        }

        /// <summary>Every expression that is not there at the start.</summary>
        static IEnumerable<(FaceGroup g, Skin o)> OtherFaces(Rig r) => r.FaceGroups.SelectMany(g => Choices(g).Where(o => o != Usual(g)).Select(o => (g, o)));

        /// <summary>Each expression by itself, for review.</summary>
        static IEnumerable<(string, Picture)> FaceCells(View v, float[] bg) => Together(OtherFaces(rig), q =>
        {
            var s = new Skel(rig); Clothe(s); s.Face(q.o.Name, q.g.Name, 0); s.Settle(); return ($"{q.g.Name} = {q.o.Name}", raster.Draw(s, v, bg));
        });

        static void CheckFaces(Action<string, string, string> add) => CheckFaces(rig, add);
        internal static void CheckFaces(Rig rig, Action<string, string, string> add)
        {
            foreach (var g in rig.FaceGroups)
            {
                foreach (var o in g.Options.Cast<Face>())
                {
                    string at = $"faces.{g.Name}.options.{o.Name}"; var s = new Skel(rig); s.Face(o.Name, g.Name, 0); s.Settle(); if (o.Holds.Length > 0) Folds(s, at, "with this face", add);
                    foreach (int i in o.Show)
                    {
                        var l = rig.Layers[i]; if (!s.Visible(l) || s.Alpha(l) > 0) continue;
                        add(at, $"layer \"{l.Name}\" is shown but cannot be seen: {(l.Hidden ? "it is marked hidden" : "its alpha is 0")}", l.Hidden ? "take \"hidden\" away from the layer; a drawing that belongs to a face shows only with that face" : null);
                    }
                }
                var all = Choices(g); if (g.Blink != null && all.All(a => all.All(b => a == b || SameLayers(a, b)))) add($"faces.{g.Name}.blink", "the eyes never shut: no expression changes a drawing", "leave it out, or list layers under show and hide");
                foreach (var c in rig.Clips.Values)
                {
                    var t = c.Faces?[g.Index]; if (t == null) continue;
                    for (int k = 1; k < t.Time.Length; k++) if (t.Face[k] == t.Face[k - 1]) add($"clips.{c.Name}.faces", $"the key at {t.Time[k]:0.##}s changes nothing: \"{g.Name}\" is already {NameAt(g, t.Face[k])}", "leave it out");
                }
            }
        }
        static bool SameLayers(Skin a, Skin b) => new HashSet<int>(a.Show).SetEquals(b.Show) && new HashSet<int>(a.Hide).SetEquals(b.Hide);
        static bool SameHolds(Skin a, Skin b) => !(a is Face x && b is Face y) || new HashSet<(int, float)>(x.Holds.Select(h => (h.Target, h.Value))).SetEquals(y.Holds.Select(h => (h.Target, h.Value)));

        /// <summary>Groups whose default, fade or blink changed. Only the game sees these.</summary>
        static object FaceSettings(Rig a, Rig b)
        {
            string[] Of(FaceGroup g) => new[] { "default " + Usual(g).Name, $"fade {g.Fade}", "blink " + (g.Blink?.Name ?? "none") };
            var other = b.FaceGroups.Select(y => (y, x: a.FaceGroups.Find(x => x.Name == y.Name))).Where(p => p.x != null && !Of(p.x).SequenceEqual(Of(p.y))).Select(p => new { name = p.y.Name, before = Of(p.x), after = Of(p.y) }).ToArray();
            return other.Length == 0 ? null : new { faceSettings = other };
        }
    }
}
