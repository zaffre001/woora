// The core for JavaScript: fills one vertex buffer per frame, which woora.js hands to WebGL.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices.JavaScript;

namespace Woora.Web
{
    [System.Runtime.Versioning.SupportedOSPlatform("browser")]
    static partial class Bridge
    {
        /// <summary>One figure. Vertices are x, y (canvas pixels), u, v (atlas page), alpha. They and the triangles stay at one place in memory, so that JavaScript can read them without a copy.</summary>
        sealed class Figure
        {
            public const int Floats = 5, Run = 12;
            public Skel Skel; public Atlas Atlas; public float[] Verts; public int[] Tris, First; public float[] Runs; public string Told = "";
            public Figure(Skel s, Atlas a)
            {
                Skel = s; Lay(a); s.Event += e => Told += "\n" + e.Name;
            }
            /// <summary>Makes room for the layers of the rig that the figure has now.</summary>
            void Lay(Atlas a)
            {
                Atlas = a; var ls = Skel.Rig.Layers; int nv = ls.Sum(l => l.Count), nt = ls.Sum(l => l.Tris.Length), v = 0, t = 0;
                Verts = GC.AllocateArray<float>(Math.Max(1, nv * Floats), true); Tris = GC.AllocateArray<int>(Math.Max(1, nt), true); First = new int[ls.Count]; Runs = GC.AllocateArray<float>(Math.Max(1, Run * ls.Count), true);
                foreach (var l in ls)
                {
                    First[l.Index] = t; foreach (int i in l.Tris) Tris[t++] = v + i; if (l.Count == 0) continue; var e = a.Images[l.Image]; var p = a.Pages[e.Page];
                    for (int i = 0; i < l.Count; i++, v++) { Verts[Floats * v + 2] = (e.X + l.Uv[2 * i]) / p.W; Verts[Floats * v + 3] = (e.Y + l.Uv[2 * i + 1]) / p.H; }
                }
            }

            /// <summary>The outfits that were added, with their atlases, and the atlas of the rig itself.</summary>
            readonly List<(string Name, Atlas Atlas)> extras = new List<(string, Atlas)>(); Atlas own;
            public string Add(string outfit, Atlas a)
            {
                var r = a.LoadOutfit(Skel.Rig, outfit); if (!r.Ok) throw new ArgumentException(Errors(r)); string name = r.Outfits[r.Outfits.Count - 1]; own ??= Atlas; extras.Add((name, a)); Go(r); return name;
            }
            public void Remove(string name)
            {
                var r = Skel.Rig.Without(name); if (!r.Ok) throw new ArgumentException($"\"{name}\" cannot be removed, another outfit needs it:\n" + Errors(r)); extras.RemoveAll(e => e.Name == name); Go(r);
            }
            void Go(Rig r) { var a = own; foreach (var e in extras) a = a.With(e.Name, e.Atlas); Skel.Swap(r); Lay(a); }
            /// <summary>Back to front, for each layer that is seen: its number, first index, index count, atlas page, the layer that clips it or -1 (or -2 - that layer, if it is seen outside of it), its blend mode, and what its colours are multiplied with and what is added to them. Returns how many there are.</summary>
            public int Fill()
            {
                int v = 0, n = 0;
                foreach (var l in Skel.Rig.Layers)
                {
                    float a = Skel.Alpha(l); if (a > 0 || l.Count > 0 && IsMask(l)) { var p = Skel.Vertices(l); for (int i = 0, k = Floats * v; i < l.Count; i++, k += Floats) { Verts[k] = p[2 * i]; Verts[k + 1] = p[2 * i + 1]; Verts[k + 4] = a; } }
                    v += l.Count;
                }
                var order = Skel.DrawOrder;
                for (int i = 0; i < order.Count; i++)
                {
                    var l = Skel.Rig.Layers[order[i]]; if (l.Count == 0 || Skel.Alpha(l) <= 0) continue;
                    Runs[n++] = l.Index; Runs[n++] = First[l.Index]; Runs[n++] = l.Tris.Length; Runs[n++] = Atlas.Images[l.Image].Page; Runs[n++] = l.Outside ? -2 - l.Clip : l.Clip; Runs[n++] = (int)l.Blend;
                    Skel.Colors(l, out Runs[n], out Runs[n + 1], out Runs[n + 2], out Runs[n + 3], out Runs[n + 4], out Runs[n + 5]); n += 6;
                }
                return n / Run;
            }
            /// <summary>After a cut the layers have other meshes.</summary>
            public void Again() => Lay(Atlas);
            bool IsMask(Layer l) { foreach (var o in Skel.Rig.Layers) if (o.Clip == l.Index) return true; return false; }
        }
        static string Errors(Rig r) => string.Join("\n", r.Issues.Where(i => i.Level == "error"));
        static readonly List<Figure> figures = new List<Figure>();

        static void Main() { }

        /// <summary>The number of a new figure. Throws with every problem of the rig.</summary>
        [JSExport] internal static int Load(string rig, string atlas)
        {
            var a = Atlas.Load(atlas); var r = a.LoadRig(rig); if (!r.Ok) throw new ArgumentException(Errors(r));
            figures.Add(new Figure(new Skel(r), a)); return figures.Count - 1;
        }
        /// <summary>The page pictures that an atlas.json names, before it is loaded.</summary>
        [JSExport] internal static string[] PagesOf(string atlas) => Atlas.Load(atlas).Pages.Select(p => p.Image).ToArray();
        /// <summary>Adds an outfit file and gives its name. Its pages come after all that are there. Sizes, Clips, Controls, Outfits and Memory are other ones after this and after RemoveOutfit.</summary>
        [JSExport] internal static string AddOutfit(int f, string outfit, string atlas) => figures[f].Add(outfit, atlas == null ? new Atlas() : Atlas.Load(atlas));
        [JSExport] internal static void RemoveOutfit(int f, string name) => figures[f].Remove(name);
        [JSExport] internal static void Free(int f) => figures[f] = null;
        /// <summary>Canvas width and height, then for every layer its first index and index count, for masks.</summary>
        [JSExport] internal static int[] Sizes(int f) { var r = figures[f].Skel.Rig; return new[] { r.Width, r.Height }.Concat(r.Layers.SelectMany(l => new[] { figures[f].First[l.Index], l.Tris.Length, l.Count == 0 ? 0 : figures[f].Atlas.Images[l.Image].Page })).ToArray(); }
        [JSExport] internal static string[] Pages(int f) => figures[f].Atlas.Pages.Select(p => p.Image).ToArray();
        [JSExport] internal static string[] Clips(int f) => figures[f].Skel.Rig.Clips.Keys.ToArray();
        /// <summary>name, min, max for each control.</summary>
        [JSExport] internal static string[] Controls(int f) => figures[f].Skel.Rig.Controls.Where(c => !c.Name.Contains('.')).SelectMany(c => new[] { c.Name, c.Min.ToString("R"), c.Max.ToString("R") }).ToArray();
        /// <summary>group=option for everything that can be worn.</summary>
        [JSExport] internal static string[] Outfits(int f) => figures[f].Skel.Rig.SkinGroups.SelectMany(g => g.Options.Select(o => g.Name + "=" + o.Name)).ToArray();
        /// <summary>Addresses of the vertices, triangles and runs, and the lengths of the first two.</summary>
        [JSExport] internal static unsafe int[] Memory(int f) { var g = figures[f]; fixed (float* v = g.Verts, r = g.Runs) fixed (int* t = g.Tris) return new[] { (int)v, (int)t, (int)r, g.Verts.Length, g.Tris.Length }; }

        [JSExport] internal static int Frame(int f, float dt) { var g = figures[f]; g.Skel.Update(dt); return g.Fill(); }
        [JSExport] internal static string Told(int f) { var t = figures[f].Told; figures[f].Told = ""; return t; }
        [JSExport] internal static void Play(int f, string clip, float fade, int lane, bool add) => figures[f].Skel.Play(clip, fade, lane, add);
        [JSExport] internal static void Stop(int f, int lane, float fade) => figures[f].Skel.Stop(lane, fade);
        [JSExport] internal static void Set(int f, string name, float value) => figures[f].Skel.Set(name, value);
        [JSExport] internal static void SetColor(int f, string name, string color) => figures[f].Skel.Set(name, color);
        [JSExport] internal static void Wear(int f, string group, string option) => figures[f].Skel.Wear(group, option);
        /// <summary>into: 1 in, 0 over, -1 as they were put on.</summary>
        [JSExport] internal static void Tuck(int f, string group, int into) => figures[f].Skel.Tuck(group, into < 0 ? (bool?)null : into > 0);
        [JSExport] internal static bool Tucked(int f, string group) => figures[f].Skel.Tucked(group);
        /// <summary>Takes hold of layers, or with null of whatever is in front, at a place of the canvas. 0 when nothing is there.</summary>
        [JSExport] internal static int Grab(int f, string[] layers, double x, double y, double radius) => figures[f].Skel.Grab(layers, (float)x, (float)y, (float)radius);
        [JSExport] internal static bool Drag(int f, int hand, double x, double y) => figures[f].Skel.Drag(hand, (float)x, (float)y);
        [JSExport] internal static bool Drop(int f, int hand, bool keep) => figures[f].Skel.Drop(hand, keep);
        [JSExport] internal static bool Unbend(int f, bool all) => figures[f].Skel.Unbend(all);
        [JSExport] internal static int Bends(int f) => figures[f].Skel.Bends;
        /// <summary>Picks up a piece that has come off. 0 when none is there.</summary>
        [JSExport] internal static int Pick(int f, double x, double y) => figures[f].Skel.Pick((float)x, (float)y);
        [JSExport] internal static bool Turn(int f, int hand, double degrees) => figures[f].Skel.Turn(hand, (float)degrees);
        /// <summary>Welds one layer onto another, along a seam of x, y pairs or, with null, where they meet.</summary>
        [JSExport] internal static bool Weld(int f, string layer, string onto, double fade, double[] seam) => figures[f].Skel.Weld(layer, onto, (float)fade, seam == null ? null : Array.ConvertAll(seam, v => (float)v));
        [JSExport] internal static bool WeldPiece(int f, int hand, string[] onto) => figures[f].Skel.Weld(hand, onto);
        [JSExport] internal static bool Unweld(int f, string layer, bool all) => layer == null ? figures[f].Skel.Unweld(all) : figures[f].Skel.Unweld(layer);
        [JSExport] internal static int Welds(int f) => figures[f].Skel.Welds;
        /// <summary>Cuts layers along x, y pairs of the canvas and gives the number of pieces that come off. Sizes and Memory are other ones after this, and after Uncut, Mend and Sweep.</summary>
        [JSExport] internal static int Cut(int f, string[] layers, double[] stroke) { int n = figures[f].Skel.Cut(layers, Array.ConvertAll(stroke, v => (float)v)); figures[f].Again(); return n; }
        [JSExport] internal static bool Uncut(int f) { bool any = figures[f].Skel.Uncut(); figures[f].Again(); return any; }
        [JSExport] internal static void Mend(int f, string layer) { figures[f].Skel.Mend(layer); figures[f].Again(); }
        [JSExport] internal static void Sweep(int f) { figures[f].Skel.Sweep(); figures[f].Again(); }
        [JSExport] internal static void SetFloor(int f, double y) => figures[f].Skel.Floor = (float)y;
        [JSExport] internal static bool Covers(int f, string layer, double x, double y) => figures[f].Skel.Covers(layer, (float)x, (float)y);
        [JSExport] internal static double[] Reach(int f, string[] layers, double[] xs) => Array.ConvertAll(figures[f].Skel.Reach(layers, Array.ConvertAll(xs, v => (float)v)), v => (double)v);
        [JSExport] internal static int Cuts(int f) => figures[f].Skel.Cuts;
        [JSExport] internal static int Pieces(int f) => figures[f].Skel.Pieces;
        /// <summary>The expression, in one group or, with null, in every group that has it. A null name leaves it to the clips. fade below 0: as long as the rig says.</summary>
        [JSExport] internal static void ShowFace(int f, string name, string group, float fade) => figures[f].Skel.Face(name, group, fade);
        [JSExport] internal static void Moved(int f, float dx, float dy) => figures[f].Skel.Moved(dx, dy);
        [JSExport] internal static void Turned(int f, float degrees, float x, float y) => figures[f].Skel.Turned(degrees, x, y);
        [JSExport] internal static void Settle(int f, float at) => figures[f].Skel.Settle(at);
        [JSExport] internal static string Hit(int f, float x, float y) => figures[f].Skel.Hit(x, y);
    }
}
