// Places on the figure that the game asks about: areas that can be hit, and points to attach things to.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Skel2D
{
    /// <summary>A closed outline that moves like a layer with the same bind and depth.</summary>
    public sealed class Area
    {
        public string Name; public int Index; public Depth Depth; public bool Round;  // Round: written as an ellipse
        public int Count; public float[] Rest;                 // x, y pairs in the picture
        public int[] BoneIx; public float[] Weight, Z;         // four per point, as in a layer
        /// <summary>False when one matrix moves the whole outline, so that straight edges stay straight.</summary>
        public bool Bends;
    }

    /// <summary>A place and a direction on one bone.</summary>
    public sealed class AttachPoint
    {
        public string Name; public int Index, Bone; public float X, Y, Angle; public Depth Depth;
        internal float Z, Dx, Dy;                              // depth on the bone's volume, and the way the point's own right-pointing axis points
    }

    public sealed partial class Rig
    {
        /// <summary>Back to front: the last one written is on top.</summary>
        public readonly List<Area> Areas = new List<Area>();
        public readonly List<AttachPoint> Points = new List<AttachPoint>();

        /// <summary>An unknown name throws, with a hint.</summary>
        public Area FindArea(string name) { foreach (var a in Areas) if (a.Name == name) return a; throw Unknown("area", name, Areas.Select(a => a.Name).ToList()); }
        public AttachPoint FindPoint(string name) { foreach (var p in Points) if (p.Name == name) return p; throw Unknown("point", name, Points.Select(p => p.Name).ToList()); }
        static ArgumentException Unknown(string what, string name, List<string> known) =>
            new ArgumentException($"no {what} named \"{name}\". {(known.Count == 0 ? $"this rig has no {what}s" : Names.Hint(name ?? "", known) ?? $"{what}s: {string.Join(", ", known)}")}");

        void ReadAreas(Node rig) // and points
        {
            var taken = new Dictionary<string, Node>(); // the two share one set of names, apart from the bones' and the layers'
            bool Free(string name, Node at)
            {
                if (name.Length == 0 || name.Contains(".")) { at.Error($"name \"{name}\" must not be empty or contain a dot"); return false; }
                if (taken.TryGetValue(name, out var other)) { at.Error($"name \"{name}\" is already used at {other.Path}", "areas and points share one set of names"); return false; }
                taken[name] = at; return true;
            }
            foreach (var f in rig["areas"].Fields()) if (Free(f.Key, f.Value)) ReadArea(f.Key, f.Value);
            foreach (var f in rig["points"].Fields()) if (Free(f.Key, f.Value)) ReadPoint(f.Key, f.Value);
            rig["areas"].Done(); rig["points"].Done(); // every name was read, so this only finds one that is there twice
        }

        void ReadArea(string name, Node n)
        {
            if (!n.IsObj) { n.Error("expected { bind, ellipse or polygon }"); return; }
            Node round = n["ellipse"], poly = n["polygon"]; var a = new Area { Name = name, Index = Areas.Count, Depth = ReadDepth(n["depth"], 1), Round = round.Exists };
            var bind = ReadBind(n["bind"], false); var e = round.Nums(4, "an ellipse [x, y, rx, ry]"); var p = poly.Points(3); n.Done();
            if (round.Exists == poly.Exists) { n.Error(poly.Exists ? "an area is an ellipse or a polygon, not both" : "ellipse [x, y, rx, ry] or polygon [[x, y], ...] is required"); return; }
            a.Bends = bind.Chains.Count > 0 || bind.Limb != null || bind.Zones.Count > 0 || Bones[bind.Base].Volume != null;
            if (e != null)
            {
                if (!(e[2] > 0 && e[3] > 0)) { round.Error("the radii of an ellipse must be positive"); return; }
                a.Rest = Ellipse(e, a.Bends ? Spacing(bind, 2 * e[2], 2 * e[3]) : float.MaxValue);
            }
            else
            {
                int given = p.Count; // a point that repeats the one before adds nothing, such as the first one written again to close the outline
                for (int i = p.Count - 1; i >= 0 && p.Count > 1; i--) { var q = p[(i + 1) % p.Count]; if (p[i][0] == q[0] && p[i][1] == q[1]) p.RemoveAt(i); }
                if (p.Count < 3 || OnLine(p)) { if (given > 2) poly.Error("the outline has no area: its points are on one line"); return; }
                a.Rest = a.Bends ? Divided(p, Spacing(bind, p.Max(q => q[0]) - p.Min(q => q[0]), p.Max(q => q[1]) - p.Min(q => q[1]))) : p.SelectMany(q => q).ToArray();
            }
            a.Count = a.Rest.Length / 2; BuildWeights(a.Rest, a.Depth, bind, out a.BoneIx, out a.Weight, out a.Z); Areas.Add(a);
        }
        static bool OnLine(List<float[]> p)
        {
            float[] a = p[0], b = p[1]; // two different points
            return p.All(q => (b[0] - (double)a[0]) * (q[1] - (double)a[1]) == (q[0] - (double)a[0]) * (b[1] - (double)a[1]));
        }

        const int MostPoints = 256; // of an outline, beyond the corners it was given

        /// <summary>How far apart the points of a w x h outline may be, so that it still bends like the picture under it.</summary>
        float Spacing(Bind b, float w, float h)
        {
            float s = Math.Min(24, Math.Max(w, h) / 8);
            if (b.Chains.Count > 0 || b.Limb != null) s = Math.Min(s, b.Fade / 4); if (b.Limb != null) foreach (var (bone, _, _) in b.Limb.Joints) Curved(Bones[bone]);
            foreach (var c in b.Chains) s = Math.Min(s, c.Length / c.Count / 2);
            foreach (var (bone, e) in b.Zones) { s = Math.Min(s, Math.Min(e[2], e[3]) / 4); Curved(Bones[bone]); }
            Curved(Bones[b.Base]); return s;
            void Curved(Bone q) { if (q.Volume != null) s = Math.Min(s, Math.Min(q.Volume.Rx, q.Volume.Ry) / 6); }
        }

        /// <summary>Corners stay where they are; long edges get evenly spaced points.</summary>
        static float[] Divided(List<float[]> p, float step)
        {
            float around = 0; float Edge(int i) { var q = p[(i + 1) % p.Count]; return MathF.Sqrt(Sq(q[0] - p[i][0]) + Sq(q[1] - p[i][1])); }
            for (int i = 0; i < p.Count; i++) around += Edge(i); step = Math.Max(step, around / MostPoints); var r = new List<float>();
            for (int i = 0; i < p.Count; i++)
            {
                var q = p[(i + 1) % p.Count]; int n = Math.Max(1, (int)MathF.Ceiling(Edge(i) / step));
                for (int k = 0; k < n; k++) { float u = (float)k / n; r.Add(p[i][0] + (q[0] - p[i][0]) * u); r.Add(p[i][1] + (q[1] - p[i][1]) * u); }
            }
            return r.ToArray();
        }

        /// <summary>Clockwise on screen from the rightmost point. A multiple of four, so that it is exactly as wide and as high as it should be.</summary>
        static float[] Ellipse(float[] e, float step)
        {
            float big = Math.Max(e[2], e[3]), round = MathF.PI / MathF.Acos(1 - Math.Min(0.5f, 0.5f / big)), around = 2 * MathF.PI * MathF.Sqrt((e[2] * e[2] + e[3] * e[3]) / 2); // at most half a pixel inside the real curve
            int n = 4 * (int)MathF.Ceiling(Math.Min(MostPoints, Math.Max(16, Math.Max(round, around / step))) / 4); var r = new float[2 * n];
            for (int i = 0; i < n; i++)
            {
                int side = 4 * i / n; float t = 2 * MathF.PI * (i - side * n / 4) / n, c = MathF.Cos(t), s = MathF.Sin(t); // within a quarter, so the four ends are exact
                for (; side > 0; side--) (c, s) = (-s, c);
                r[2 * i] = e[0] + e[2] * c; r[2 * i + 1] = e[1] + e[3] * s;
            }
            return r;
        }

        void ReadPoint(string name, Node n)
        {
            if (!n.IsObj) { n.Error("expected { bone, at }"); return; }
            string s = n["bone"].Str(); var at = n["at"].Nums(2, "a point [x, y]"); if (!n["at"].Exists) n["at"].Error("at [x, y] is required");
            var p = new AttachPoint { Name = name, Index = Points.Count, Bone = s == null ? -1 : Bones.FindIndex(x => x.Name == s), Angle = n["angle"].Num(0), Depth = ReadDepth(n["depth"], 1) }; n.Done();
            if (p.Bone < 0)
            {
                var ch = Chains.Find(c => c.Name == s);
                if (ch != null) n["bone"].Error($"\"{s}\" is a chain of {ch.Count} bones", $"name one of them, like \"{s}_{ch.Count}\"");
                else if (s != null) n["bone"].Error($"no bone named \"{s}\"", Names.Hint(s, Bones.Select(x => x.Name)));
                else if (!n["bone"].Exists) n["bone"].Error("bone is required: the bone that carries the point");
            }
            if (p.Bone < 0 || at == null) return;
            p.X = at[0]; p.Y = at[1]; p.Dx = MathF.Cos(p.Angle * (MathF.PI / 180)); p.Dy = MathF.Sin(p.Angle * (MathF.PI / 180));
            var v = Bones[p.Bone].Volume; if (v != null) p.Z = p.Depth.At(v, p.X, p.Y); Points.Add(p);
        }
    }
}
