// The rig as data: reads the JSON, reports every problem, and builds meshes and weights.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Woora
{
    /// <summary>Alpha channel of one layer picture, row 0 at the top. A packed layer has no pixels, only which mesh cells are filled.</summary>
    public sealed class AlphaImage { public int W, H; public byte[] A; public int GridX, GridY; public bool[] Filled, Solid; }

    /// <summary>A rounded body. Turn and nod move each point by its depth on this surface.</summary>
    public sealed class Volume
    {
        public float Cx, Cy, Rx, Ry, Rz;
        /// <summary>Depth of the surface: Rz at the centre, 0 on the outline, gently negative outside it.</summary>
        public float Z(float x, float y)
        {
            float u = (x - Cx) / Rx, v = (y - Cy) / Ry, q = u * u + v * v;
            return Rz * (1 - q) / (1 + 0.25f * q * q);
        }
    }

    public struct Depth
    {
        public float Offset, Dome;
        public float At(Volume v, float x, float y) => Offset + (Dome == 0 ? 0 : Dome * v.Z(x, y));
    }

    public sealed class Spring { public float Freq, Soft, Damping, Hang, Swing, Wind, Stretch, Limit, Gravity, Root; }

    public sealed class Bone
    {
        public string Name; public int Index, Parent = -1;
        public float X, Y, TipX, TipY, Length; internal bool Pointed; // Pointed: the tip was given
        public Volume Volume; public Depth Depth; public float DepthInParent;
        /// <summary>Forms that carry the pivot along.</summary>
        public readonly List<FormUse> Forms = new List<FormUse>(); public Lattice Lattice;
        // set only for chain bones
        public Chain Chain; public int Link;
        public float Omega, Damp, WindRad, WindDelay, GravityRad, Hang;
        /// <summary>How much of a turn of the figure this link does not go along with at once.</summary>
        internal float Lags = 1;
        /// <summary>Set on the first bone of an IK limb.</summary>
        public Ik Ik;
        /// <summary>Set on a helper joint.</summary>
        public Helper Helper;
        /// <summary>Set on every bone that follows a path, with its place in the run.</summary>
        public BonePath Path; public int PathLink;
    }

    public sealed class Chain
    {
        public string Name; public int First, Count; public Spring Spring;
        /// <summary>The mass that moves this chain, or null when it swings by itself.</summary>
        public Mass Mass; internal int After; // After: how many links of the mass come before its own
        public List<float[]> Path; public float[] Arc; public float Length;

        /// <summary>Nearest point on the path: distance along it, and distance from it.</summary>
        public void Nearest(float x, float y, out float along, out float away)
        {
            along = 0; float best = float.MaxValue;
            for (int i = 0; i + 1 < Path.Count; i++)
            {
                float ax = Path[i][0], ay = Path[i][1], bx = Path[i + 1][0] - ax, by = Path[i + 1][1] - ay;
                float u = Math.Min(1, Math.Max(0, ((x - ax) * bx + (y - ay) * by) / Math.Max(1e-6f, bx * bx + by * by)));
                float dx = x - ax - u * bx, dy = y - ay - u * by, d = dx * dx + dy * dy;
                if (d < best) { best = d; along = Arc[i] + u * (Arc[i + 1] - Arc[i]); }
            }
            away = MathF.Sqrt(best);
        }
        public float[] PointAt(float s)
        {
            for (int i = 0; i + 1 < Path.Count; i++)
                if (s <= Arc[i + 1] || i + 2 == Path.Count)
                {
                    float u = (s - Arc[i]) / Math.Max(1e-6f, Arc[i + 1] - Arc[i]);
                    return new[] { Path[i][0] + u * (Path[i + 1][0] - Path[i][0]), Path[i][1] + u * (Path[i + 1][1] - Path[i][1]) };
                }
            return Path[0];
        }
    }

    public sealed class WarpUse { public int Channel; public float[] Dy; }

    public sealed class Layer
    {
        public string Name, Image; public int Index, W, H; public float X, Y;
        /// <summary>Where the picture comes from: File is the file. Image is the name of the picture in an atlas, which is the file too unless the layer shows one Cell of it.</summary>
        public string File; public Cell Cell;
        public Depth Depth; public int Clip = -1; public int AlphaChannel, MoveChannel, ColorChannel;
        /// <summary>Clip is the layer that cuts this one, or -1. It is seen only inside the alpha of that layer, or with Outside only where that alpha is not.</summary>
        public bool Outside;
        /// <summary>What the layer's own movement turns and scales around.</summary>
        public float PivotX, PivotY;
        /// <summary>Another drawing of a part, like a raised arm: not seen until its alpha channel goes up to 1.</summary>
        public bool Hidden;
        public Blend Blend;
        public int Count; public float[] Rest, Uv; public int[] Tris;
        public int[] BoneIx; public float[] Weight, Z;         // four per vertex
        public List<WarpUse> Warps = new List<WarpUse>();
        public List<ShapeUse> Shapes = new List<ShapeUse>();
        public List<TuckUse> Tucks = new List<TuckUse>();
        public List<FormUse> Forms = new List<FormUse>(); public Lattice Lattice;
        /// <summary>The mesh is written in the rig, not made from the alpha, so its vertices have the order they are written in and Uv need not lie like Rest.</summary>
        public bool Written;
        public int GridX, GridY; public bool[] Filled;         // the mesh grid: which cells have anything in them
        /// <summary>The outfit file that has brought this layer, or null for one of the rig.</summary>
        public string Outfit; internal Layer Beside;           // Beside: the layer that an outfit has put it next to
        internal string ClipName; internal Node Node;
        /// <summary>"cut" in the rig: the place that stays when a game cuts the layer, the place whose colour the line along a cut has, and how wide that line is. Solid: see Rig.SolidOf. Only there when Cuts is true.</summary>
        public float[] CutRoot, Ink; public float InkWide; public bool Cuts; public bool[] Solid;
        /// <summary>A game has cut this layer. Its last Loose vertices are pieces that have come off, which nothing of the rig moves any more.</summary>
        public bool Sliced; public int Loose;
        internal Layer Copy() => (Layer)MemberwiseClone();
    }

    /// <summary>The bones that carry a picture or an outline, as written in the rig.</summary>
    sealed class Bind { public int Base; public float Fade = 60; public Limb Limb; public readonly List<Chain> Chains = new List<Chain>(); public readonly List<(int bone, float[] e)> Zones = new List<(int, float[])>(); }

    public sealed class Control { public string Name; public float Min, Max; public List<(int channel, float gain)> Drive = new List<(int, float)>(); }

    /// <summary>One value over time: base + waves + keys + pulses.</summary>
    public sealed class Track
    {
        public string Name; public int Target;
        public float Base, Delay;
        public List<float[]> Waves = new List<float[]>();      // amplitude, cycles per length, phase 0..1
        public float[] KeyT, KeyV, KeyM; public byte[] KeyEase; // ease leaving each key: 0 smooth, 1 linear, 2 step, 3 the one in KeyCurve
        public Easing[] KeyCurve;
        public float[] PulseAt, PulseT, PulseV;
        internal bool GoesRound;                               // a whole number more or less is the same place, so a loop may end on it

        /// <summary>The same motion for another target, so much later.</summary>
        internal Track For(string name, int target, float later) { var t = (Track)MemberwiseClone(); t.Name = name; t.Target = target; t.Delay += later; return t; }

        public float Eval(float t, float length, bool loop)
        {
            t -= Delay;
            t = loop ? t - length * MathF.Floor(t / length) : Math.Min(length, Math.Max(0, t));
            float v = Base;
            foreach (var w in Waves) v += w[0] * MathF.Sin(2 * MathF.PI * (w[1] * t / length + w[2]));
            if (KeyT != null) v += Keys(t, length, loop);
            if (PulseAt != null) foreach (var a in PulseAt) { float d = t - a; if (loop && d < 0) d += length; v += Shape(d); }
            return v;
        }
        float Keys(float t, float length, bool loop)
        {
            int n = KeyT.Length; if (n == 1) return KeyV[0];
            int i = -1, j = n; while (j - i > 1) { int k = (i + j) / 2; if (KeyT[k] <= t) i = k; else j = k; } // the last key that has come, and the next
            float t0, t1;
            if (i < 0) { if (!loop) return KeyV[0]; i = n - 1; t0 = KeyT[i] - length; t1 = KeyT[0]; }
            else if (j == n) { if (!loop) return KeyV[i]; j = 0; t0 = KeyT[i]; t1 = KeyT[0] + length; }
            else { t0 = KeyT[i]; t1 = KeyT[j]; }
            float h = t1 - t0, u = h <= 0 ? 0 : (t - t0) / h, a = KeyV[i], b = KeyV[j];
            if (KeyEase[i] == 2) return t < t1 - Clip.Early ? a : b;
            if (KeyEase[i] == 1) return a + (b - a) * u;
            if (KeyEase[i] == 3) return a + (b - a) * KeyCurve[i].At(u);
            float u2 = u * u, u3 = u2 * u;
            return a * (2 * u3 - 3 * u2 + 1) + b * (3 * u2 - 2 * u3) + h * (KeyM[i] * (u3 - 2 * u2 + u) + KeyM[j] * (u3 - u2));
        }
        float Shape(float d)
        {
            int n = PulseT.Length; if (d <= PulseT[0] || d >= PulseT[n - 1]) return 0;
            int i = 0; while (PulseT[i + 1] < d) i++;
            float u = (d - PulseT[i]) / Math.Max(1e-6f, PulseT[i + 1] - PulseT[i]); u = u * u * (3 - 2 * u);
            return PulseV[i] + (PulseV[i + 1] - PulseV[i]) * u;
        }
    }

    public sealed partial class Clip
    {
        /// <summary>Times this close are the same moment, so that rounding cannot put an event, an order key or a step key off to the next frame.</summary>
        internal const float Early = 1e-4f;
        public string Name; public float Length, WindTravel; public bool Loop; public List<Track> Tracks = new List<Track>();
    }

    public sealed partial class Rig
    {
        public const int PerBone = 7; // rot x y sx sy turn nod
        public static readonly string[] BoneChannels = { "rot", "x", "y", "sx", "sy", "turn", "nod" };
        /// <summary>Channels of a whole chain. All but rot sit in the slots its first bone has no use for.</summary>
        public static readonly string[] ChainChannels = { "rot", "mix", "freq", "damping", "swing", "wind" };
        internal const int ChainMix = 1, ChainFreq = 2, ChainDamping = 3, ChainSwing = 4, ChainWind = 5;

        public int Width, Height; public string Images = "";
        public readonly List<Bone> Bones = new List<Bone>();
        public readonly List<Chain> Chains = new List<Chain>();
        public List<Layer> Layers { get; private set; } = new List<Layer>();
        public readonly List<string> Warps = new List<string>();
        public readonly List<Control> Controls = new List<Control>();
        public readonly Dictionary<string, Clip> Clips = new Dictionary<string, Clip>();
        public readonly List<Issue> Issues = new List<Issue>();
        /// <summary>Everything a track or Set() can name. Channels come first, then controls.</summary>
        public readonly Dictionary<string, int> Targets = new Dictionary<string, int>();
        public int ChannelCount, WindChannel, GravityChannel;
        /// <summary>The order bones are posed in: parents first, IK targets before the limbs that reach for them, what carries a path before the bones that follow it, and helpers after the bones they follow.</summary>
        public int[] Order = new int[0];
        public bool Ok => Issues.All(i => i.Level != "error");

        readonly Dictionary<string, Node> names = new Dictionary<string, Node>();

        /// <summary>images gives the picture of a file. With cut it is asked for Layer.Image instead, so that a cell of a sheet comes by itself.</summary>
        public static Rig Load(string json, Func<string, AlphaImage> images, bool cut = false)
        {
            var r = new Rig { cut = cut, text = json };
            object doc;
            try { doc = Json.Parse(json); }
            catch (FormatException e) { r.Issues.Add(new Issue { Level = "error", Path = "", Message = "not valid JSON: " + e.Message }); return r; }
            r.Read(new Node(doc, "", r.Issues), images);
            return r;
        }

        bool Name(string name, Node at)
        {
            if (name.Length == 0 || name.Contains(".")) { at.Error($"name \"{name}\" must not be empty or contain a dot"); return false; }
            if (names.TryGetValue(name, out var other)) { at.Error($"name \"{name}\" is already used at {other.Path}", "bones, helpers, chains, ik, paths, warps, shapes, forms, openings, lattices and controls share one set of names"); return false; }
            names[name] = at; return true;
        }

        void Read(Node n, Func<string, AlphaImage> images)
        {
            if (!n.IsObj) { n.Error("the document must be an object"); return; }
            if (n["woora"].Num(0) != 1) n["woora"].Error("format version must be 1", n["wooraOutfit"].Exists ? "this is an outfit file, which is added to a rig" : null);
            names["wind"] = new Node(null, "the built-in wind channel", Issues); names["gravity"] = new Node(null, "the built-in gravity channel", Issues);
            var c = n["canvas"].Nums(2, "[width, height]");
            if (c == null) { if (!n["canvas"].Exists) n["canvas"].Error("canvas [width, height] is required"); c = new float[] { 1, 1 }; }
            Width = (int)c[0]; Height = (int)c[1]; Images = n["images"].Str("");
            ReadBones(n["bones"], n["helpers"], n["chains"]); ReadHair(n["hair"]);
            if (Bones.Count == 0) { n["bones"].Error("at least one bone is required"); return; }
            Order = Enumerable.Range(0, Bones.Count).ToArray(); ReadIk(n["ik"]); ReadPaths(n["paths"]); ReadHelpers();
            if (Iks.Count > 0 || Helpers.Count > 0 || Paths.Count > 0) OrderBones();
            fine ??= Gathered(n.V); foreach (var l in n["layers"].Items()) ReadLayer(l, images);
            PlaceLayers();
            foreach (var l in Layers)
            {
                if (l.ClipName == null) continue;
                var m = Layers.Find(x => x.Name == l.ClipName); var at = l.Outside ? l.Node["clip"]["outside"] : l.Node["clip"];
                if (m == null) at.Error($"no layer named \"{l.ClipName}\"", Names.Hint(l.ClipName, Layers.Select(x => x.Name)));
                else if (m == l) at.Error("a layer cannot clip itself");
                else if (l.Outside && m.Count == 0) l.Outside = false; // an empty picture has nothing but outside, so there is nothing to clip
                else l.Clip = m.Index;
            }
            FitBends(); ReadSkins(n["skins"]);
            var warps = n["warps"].Fields().ToList();
            foreach (var w in warps) if (Name(w.Key, w.Value)) Warps.Add(w.Key);
            NameShapes(n); BuildTargets(); ReadShapes(n); ReadAreas(n);
            foreach (var w in warps) if (Warps.Contains(w.Key)) ReadWarp(w.Key, w.Value);
            foreach (var k in n["controls"].Fields()) ReadControl(k.Key, k.Value);
            foreach (var k in n["forms"].Fields()) ReadForm(k.Key, k.Value);
            n["forms"].Done();
            foreach (var k in n["openings"].Fields()) ReadOpening(k.Key, k.Value);
            n["openings"].Done();
            ReadLattices(n["lattices"]);
            ReadFaces(n["faces"]);
            foreach (var k in n["clips"].Fields()) ReadClip(k.Key, k.Value);
            n["notes"].Str(); // free text for whoever edits the file
            n.Done();
        }

        static Depth ReadDepth(Node n, float dome)
        {
            if (!n.IsObj) return new Depth { Offset = n.Num(0), Dome = dome };
            var d = new Depth { Offset = n["offset"].Num(0), Dome = n["dome"].Num(dome, -2, 2) }; n.Done(); return d;
        }

        void ReadBones(Node bones, Node helpers, Node chains)
        {
            var raw = new List<(Bone b, string parent, Node node)>();
            foreach (var (f, helper) in bones.Fields().Select(f => (f, false)).Concat(helpers.Fields().Select(f => (f, true))))
            {
                var n = f.Value; if (!Name(f.Key, n)) continue;
                var b = new Bone { Name = f.Key }; if (helper) b.Helper = new Helper { Node = n };
                var at = n["at"].Nums(2, "a point [x, y]");
                if (at == null) { if (!n["at"].Exists) n["at"].Error("at [x, y] is required"); at = new float[2]; }
                var tip = n["tip"].Nums(2, "a point [x, y]") ?? new[] { at[0], at[1] - 60 };
                b.X = at[0]; b.Y = at[1]; b.TipX = tip[0]; b.TipY = tip[1]; b.Pointed = n["tip"].Exists; b.Depth = ReadDepth(n["depth"], 1);
                if (helper) { if (n["volume"].Exists) n["volume"].Error("a helper cannot have a volume", "give the volume to its parent"); raw.Add((b, n["parent"].Str(), n)); continue; } // the rest is read once every bone is known
                var v = n["volume"];
                if (v.Exists)
                {
                    var vc = v["center"].Nums(2, "a point [x, y]"); var vr = v["radius"].Nums(3, "[x, y, depth] radii");
                    if (vc == null || vr == null || vr.Any(q => q <= 0)) v.Error("volume needs center [x, y] and positive radius [x, y, depth]");
                    else b.Volume = new Volume { Cx = vc[0], Cy = vc[1], Rx = vr[0], Ry = vr[1], Rz = vr[2] };
                    v.Done();
                }
                raw.Add((b, n["parent"].Str(), n)); n.Done();
            }
            // parents first
            var left = new List<(Bone b, string parent, Node node)>(raw);
            while (left.Count > 0)
            {
                int before = left.Count;
                for (int i = 0; i < left.Count; i++)
                {
                    var (b, parent, _) = left[i]; int p = parent == null ? -1 : Bones.FindIndex(x => x.Name == parent);
                    if (parent != null && p < 0) continue;
                    AddBone(b, p); left.RemoveAt(i--);
                }
                if (left.Count == before)
                {
                    foreach (var (b, parent, node) in left)
                    {
                        if (raw.Any(x => x.b.Name == parent)) node["parent"].Error($"\"{b.Name}\" is its own ancestor through \"{parent}\"");
                        else node["parent"].Error($"no bone named \"{parent}\"", Names.Hint(parent, raw.Select(x => x.b.Name)));
                        AddBone(b, -1);
                    }
                    break;
                }
            }
            foreach (var b in Bones) if (b.Helper != null) { b.Helper.Bone = b.Index; Helpers.Add(b.Helper); }
            var plain = Bones.Select(b => b.Name).ToList();
            foreach (var f in chains.Fields())
            {
                var n = f.Value; if (!Name(f.Key, n)) continue;
                string pn = n["parent"].Str(); int p = Bones.FindIndex(x => x.Name == pn);
                if (p < 0) { n["parent"].Error(pn == null ? "parent is required" : $"no bone named \"{pn}\"", pn == null ? null : Names.Hint(pn, plain)); p = 0; }
                var ch = new Chain { Name = f.Key, Path = n["path"].Points(2), Count = (int)n["bones"].Num(4, 1, 24), First = Bones.Count };
                if (!n["path"].Exists) n["path"].Error("path is required: points from root to tip");
                var depth = ReadDepth(n["depth"], 1);
                var s = n["spring"];
                ch.Spring = new Spring
                {
                    Freq = s["freq"].Num(1.2f, 0.05f, 12), Soft = s["soft"].Num(0.6f, 0.05f, 2), Damping = s["damping"].Num(0.35f, 0, 3),
                    Hang = s["hang"].Num(0.5f, 0, 1), Swing = s["swing"].Num(1, 0, 20), Wind = s["wind"].Num(4, -90, 90),
                    Stretch = s["stretch"].Num(0, 0, 1), Limit = s["limit"].Num(0, 0, 1e6f), Gravity = s["gravity"].Num(0, -90, 90), Root = s["root"].Num(0, 0, 1)
                };
                given[ch] = s; s.Done(); n.Done();
                if (ch.Path.Count < 2) continue;
                ch.Arc = new float[ch.Path.Count];
                for (int i = 1; i < ch.Arc.Length; i++) ch.Arc[i] = ch.Arc[i - 1] + MathF.Sqrt(Sq(ch.Path[i][0] - ch.Path[i - 1][0]) + Sq(ch.Path[i][1] - ch.Path[i - 1][1]));
                ch.Length = ch.Arc[ch.Arc.Length - 1];
                if (ch.Length < 1) { n["path"].Error("path has no length"); continue; }
                for (int i = 0; i < ch.Count; i++)
                {
                    var a = ch.PointAt(ch.Length * i / ch.Count); var b = ch.PointAt(ch.Length * (i + 1) / ch.Count);
                    float u = ch.Count == 1 ? 0 : (float)i / (ch.Count - 1), tip = (i + 1f) / ch.Count; // 0 at the root bone; 1 at the last bone's tip
                    float firm = ch.Count == 1 ? 0 : ch.Spring.Root, near = Sq(1 - u); // a single bone is root and tip at once
                    var bone = new Bone
                    {
                        Name = $"{f.Key}_{i + 1}", X = a[0], Y = a[1], TipX = b[0], TipY = b[1], Chain = ch, Link = i, Depth = depth,
                        Omega = 2 * MathF.PI * ch.Spring.Freq * (1 + (ch.Spring.Soft - 1) * u) * (1 + 1.5f * firm * near), Damp = ch.Spring.Damping, Hang = ch.Spring.Hang * (1 - firm * (1 - MathF.Sin(MathF.PI / 2 * (i + 0.5f) / ch.Count))),
                        WindRad = ch.Spring.Wind * MathF.PI / 180 * tip, WindDelay = 0.25f * u, GravityRad = ch.Spring.Gravity * MathF.PI / 180 * tip
                    };
                    if (names.ContainsKey(bone.Name)) n.Error($"chain bone \"{bone.Name}\" collides with another name");
                    names[bone.Name] = n;
                    AddBone(bone, i == 0 ? p : Bones.Count - 1);
                }
                Chains.Add(ch);
            }
        }
        static float Sq(float x) => x * x;
        void AddBone(Bone b, int parent)
        {
            b.Index = Bones.Count; b.Parent = parent;
            b.Length = Math.Max(1, MathF.Sqrt(Sq(b.TipX - b.X) + Sq(b.TipY - b.Y)));
            if (parent >= 0 && Bones[parent].Volume != null) b.DepthInParent = b.Depth.At(Bones[parent].Volume, b.X, b.Y);
            Bones.Add(b);
        }

        void ReadLayer(Node n, Func<string, AlphaImage> images)
        {
            string name = n["name"].Str(); if (name == null) { n["name"].Error("name is required"); return; }
            if (name.Length == 0 || name.Contains(".")) { n.Error($"name \"{name}\" must not be empty or contain a dot"); return; }
            if (Layers.Any(x => x.Name == name)) { n.Error($"there is already a layer named \"{name}\""); return; }
            var l = new Layer { Name = name, Image = n["image"].Str(name + ".png"), Index = Layers.Count, ClipName = ReadClipName(n["clip"], out bool outside), Outside = outside, Node = n, Depth = ReadDepth(n["depth"], 1) };
            var at = n["at"].Nums(2, "a point [x, y]"); if (at != null) { l.X = at[0]; l.Y = at[1]; } else if (!n["at"].Exists && !n["mesh"]["uv"].Exists) n["at"].Error("at [x, y] (top left corner) is required");
            bool written = n["mesh"].IsObj; float step = written ? 0 : n["mesh"].Num(0, 0, 400); var bind = n["bind"]; var mesh = written ? ReadMesh(n["mesh"], bind.Exists) : null; l.Hidden = n["hidden"].Bool(false); l.Blend = ReadBlend(n["blend"]); var pivot = n["pivot"].Nums(2, "a point [x, y]");
            ReadCut(l, n["cut"]); AlphaImage img = null;
            try { img = Fetch(l, n, images); } catch (Exception e) { n["image"].Error($"cannot read \"{(cut ? l.Image : l.File)}\": {e.Message}"); }
            Layers.Add(l);
            var held = written && n["mesh"]["weights"].Exists ? null : ReadBind(bind);
            n.Done();
            if (img == null || written && mesh == null) return;
            if (l.Cuts && (l.Solid = SolidOf(img)) == null) n["cut"].Warn("the atlas does not say where this picture is to be seen, so the line along a cut may reach past it", "pack the atlas again");
            if (written)
            {
                l.W = img.W; l.H = img.H; if (mesh.Tris.Length == 0) { n["mesh"].Warn("the mesh has no triangles, so nothing is drawn"); return; }
                Middle(mesh.Points, out l.PivotX, out l.PivotY); if (pivot != null) { l.PivotX = pivot[0]; l.PivotY = pivot[1]; } UseMesh(l, mesh, held); return;
            }
            l.W = img.W; l.H = img.H; l.PivotX = pivot?[0] ?? l.X + l.W * 0.5f; l.PivotY = pivot?[1] ?? l.Y + l.H * 0.5f;
            try { BuildMesh(l, img, step > 0 ? step : Math.Min(fine.Contains(l.Name) ? FineStep : 36, Math.Max(6, MathF.Sqrt(l.W * (float)l.H) / 16))); }
            catch (InvalidOperationException e) { n.Error(e.Message, "pack the atlas again"); return; }
            if (l.Count == 0) { n.Warn("layer picture is fully transparent"); return; }
            BuildWeights(l.Rest, l.Depth, held, out l.BoneIx, out l.Weight, out l.Z);
        }

        /// <summary>"layer", or { "outside": "layer" }.</summary>
        static string ReadClipName(Node n, out bool outside)
        {
            outside = n.IsObj; if (!outside) { if (n.Exists && !n.IsStr) n.Error("expected the name of a layer, or { \"outside\": the name of a layer }"); return n.IsStr ? n.Str() : null; }
            string name = n["outside"].Str(); if (!n["outside"].Exists) n["outside"].Error("outside is required: the name of the layer that cuts this one away", "to show it only inside that layer, write \"clip\": \"name\""); n.Done(); return name;
        }

        /// <summary>What a layer or an area is bound to.</summary>
        Bind ReadBind(Node bind, bool layer = true)
        {
            var r = new Bind();
            int Find(string b, Node where)
            {
                int i = Bones.FindIndex(x => x.Name == b); if (i >= 0) return i;
                where.Error(b == null ? "a bone name is required" : $"no bone named \"{b}\"", b == null ? null : Names.Hint(b, Bones.Where(x => x.Chain == null).Select(x => x.Name))); return 0;
            }
            if (bind.IsStr) r.Base = Find(bind.Str(), bind);
            else if (!bind.IsObj) bind.Error("bind is required: a bone name, or { base, chains, limb, zones }");
            else
            {
                r.Base = Find(bind["base"].Str(), bind["base"]); r.Fade = bind["fade"].Num(60, 1, 4000);
                foreach (var c in bind["chains"].Items())
                {
                    var s = c.Str(); var ch = Chains.Find(x => x.Name == s);
                    if (ch == null) c.Error($"no chain named \"{s}\"", s == null ? null : Names.Hint(s, Chains.Select(x => x.Name))); else r.Chains.Add(ch);
                }
                if (bind["limb"].Exists) { if (r.Chains.Count > 0) bind["limb"].Error((layer ? "a layer" : "an area") + " is bound to chains or to a limb, not to both"); else r.Limb = ReadLimbBind(bind["limb"], r.Base, r.Fade, layer); }
                foreach (var z in bind["zones"].Fields())
                {
                    var e = z.Value.Nums(4, "an ellipse [x, y, rx, ry]"); if (e != null && e[2] > 0 && e[3] > 0) r.Zones.Add((Find(z.Key, z.Value), e));
                    else if (!z.Value.Exists) z.Value.Error("expected an ellipse [x, y, rx, ry], got nothing");
                    else if (e != null && !layer) z.Value.Error("the radii of a zone must be positive");
                }
                bind.Done();
            }
            return r;
        }

        static void BuildMesh(Layer l, AlphaImage img, float step)
        {
            int nx = Math.Max(1, (int)MathF.Ceiling((l.W + 2) / step)), ny = Math.Max(1, (int)MathF.Ceiling((l.H + 2) / step));
            float X(int i) => -1 + (l.W + 2) * (float)i / nx; float Y(int j) => -1 + (l.H + 2) * (float)j / ny;
            if (img.A == null && (img.GridX != nx || img.GridY != ny)) throw new InvalidOperationException($"the atlas was packed for another mesh grid ({img.GridX}x{img.GridY}, now {nx}x{ny})");
            l.GridX = nx; l.GridY = ny; l.Filled = new bool[nx * ny];
            var id = new int[(nx + 1) * (ny + 1)]; var pos = new List<float>(); var tris = new List<int>();
            int V(int i, int j)
            {
                int k = j * (nx + 1) + i; if (id[k] != 0) return id[k] - 1;
                pos.Add(X(i)); pos.Add(Y(j)); id[k] = pos.Count / 2; return id[k] - 1;
            }
            for (int j = 0; j < ny; j++)
                for (int i = 0; i < nx; i++)
                {
                    int x0 = Math.Max(0, (int)X(i) - 1), x1 = Math.Min(l.W, (int)X(i + 1) + 2), y0 = Math.Max(0, (int)Y(j) - 1), y1 = Math.Min(l.H, (int)Y(j + 1) + 2);
                    bool any = img.A == null && img.Filled[j * nx + i];
                    if (img.A != null) for (int y = y0; y < y1 && !any; y++) for (int x = x0; x < x1; x++) if (img.A[y * l.W + x] > 2) { any = true; break; }
                    if (!any) continue; l.Filled[j * nx + i] = true;
                    int a = V(i, j), b = V(i + 1, j), c = V(i + 1, j + 1), d = V(i, j + 1);
                    if (((i + j) & 1) == 0) tris.AddRange(new[] { a, b, c, a, c, d }); else tris.AddRange(new[] { a, b, d, b, c, d });
                }
            l.Count = pos.Count / 2; l.Uv = pos.ToArray(); l.Tris = tris.ToArray(); l.Rest = new float[pos.Count];
            for (int i = 0; i < l.Count; i++) { l.Rest[2 * i] = l.Uv[2 * i] + l.X; l.Rest[2 * i + 1] = l.Uv[2 * i + 1] + l.Y; }
        }

        /// <summary>Which bones carry each of the points (x, y pairs of the picture): the four strongest, and how deep the point is on each one's volume.</summary>
        void BuildWeights(float[] rest, Depth depth, Bind bind, out int[] boneIx, out float[] weight, out float[] deep)
        {
            int count = rest.Length / 2; var chains = bind.Chains; var zones = bind.Zones; var limb = bind.Limb; float fade = bind.Fade;
            boneIx = new int[4 * count]; weight = new float[4 * count]; deep = new float[4 * count];
            var w = new Dictionary<int, float>();
            void Add(int b, float v) { if (v > 0) { w.TryGetValue(b, out var o); w[b] = o + v; } }
            for (int i = 0; i < count; i++)
            {
                float x = rest[2 * i], y = rest[2 * i + 1], left = 1; w.Clear();
                if (chains.Count > 0)
                {
                    float total = 0; var near = new (float s, float share)[chains.Count];
                    for (int c = 0; c < chains.Count; c++) { chains[c].Nearest(x, y, out var s, out var d); near[c] = (s, 1 / (d * d + 200)); total += near[c].share; }
                    for (int c = 0; c < chains.Count; c++)
                    {
                        var ch = chains[c]; float s = near[c].s, v = near[c].share / total * Smooth(s / fade); left -= v;
                        float u = Math.Min(ch.Count - 1, Math.Max(0, s / ch.Length * ch.Count - 0.5f)); int k = Math.Min(ch.Count - 1, (int)u); float f = u - k;
                        Add(ch.First + k, v * (1 - f)); if (k + 1 < ch.Count) Add(ch.First + k + 1, v * f);
                    }
                }
                if (zones.Count > 0)
                {
                    float sum = 0; var zs = new float[zones.Count];
                    for (int z = 0; z < zs.Length; z++) { var e = zones[z].e; zs[z] = Smooth(1 - MathF.Sqrt(Sq((x - e[0]) / e[2]) + Sq((y - e[1]) / e[3]))); sum += zs[z]; }
                    float k = left / Math.Max(1, sum), used = 0;
                    for (int z = 0; z < zs.Length; z++) { Add(zones[z].bone, zs[z] * k); used += zs[z] * k; }
                    left -= used;
                }
                if (limb == null) Add(bind.Base, Math.Max(0, left)); else limb.Split(x, y, Math.Max(0, left), Add);
                var top = w.OrderByDescending(p => p.Value).ThenBy(p => p.Key).Take(4).ToArray(); float n = top.Sum(p => p.Value);
                for (int k = 0; k < top.Length; k++)
                {
                    boneIx[4 * i + k] = top[k].Key; weight[4 * i + k] = top[k].Value / n;
                    var vol = Bones[top[k].Key].Volume; if (vol != null) deep[4 * i + k] = depth.At(vol, x, y);
                }
            }
        }
        static float Smooth(float u) { u = Math.Min(1, Math.Max(0, u)); return u * u * (3 - 2 * u); }

        void BuildTargets()
        {
            foreach (var b in Bones)
                for (int c = 0; c < PerBone; c++)
                {
                    bool real = b.Chain != null ? c == 0 : c < 5 || b.Volume != null;
                    if (real) Targets[b.Name + "." + BoneChannels[c]] = b.Index * PerBone + c;
                }
            foreach (var h in Helpers) foreach (string c in HelperChannels(h).Skip(5)) Targets[Bones[h.Bone].Name + "." + c] = h.Bone * PerBone + (c == "mix" ? HelperMix : HelperSwing);
            int at = Bones.Count * PerBone;
            foreach (var w in Warps) Targets[w] = at++;
            foreach (var w in Shapes) Targets[w] = at++;
            foreach (var l in Layers) { l.AlphaChannel = at; Targets[l.Name + ".alpha"] = at++; }
            foreach (var k in Iks) { k.MixChannel = at; Targets[k.Name + ".mix"] = at++; }
            at = PathTargets(at);
            WindChannel = at; Targets["wind"] = at++; GravityChannel = at; Targets["gravity"] = at++; at = LayerTargets(at);
            ChannelCount = at;
            foreach (var ch in Chains)
            {
                var c = new Control { Name = ch.Name + ".rot", Min = float.MinValue, Max = float.MaxValue };
                for (int i = 0; i < ch.Count; i++) c.Drive.Add(((ch.First + i) * PerBone, 1f / ch.Count));
                Targets[c.Name] = ChannelCount + Controls.Count; Controls.Add(c);
                for (int i = 1; i < ChainChannels.Length; i++) Targets[ch.Name + "." + ChainChannels[i]] = ch.First * PerBone + i;
            }
        }
        int Target(string name, Node where, bool channelOnly = false)
        {
            if (Targets.TryGetValue(name, out int i) && (!channelOnly || i < ChannelCount || name.EndsWith(".rot"))) return i;
            string why = null; int dot = name.IndexOf('.');
            if (dot > 0)
            {
                var b = Bones.Find(x => x.Name == name.Substring(0, dot)); string ch = name.Substring(dot + 1);
                if (Chains.Any(x => x.Name == name.Substring(0, dot))) why = "chain channels: " + string.Join(", ", ChainChannels);
                else if (Paths.Find(x => x.Name == name.Substring(0, dot)) is BonePath p) why = "channels of this path: " + string.Join(", ", PathChannels(p));
                else if (b != null && b.Chain != null) why = "chain bones only have .rot";
                else if (b != null && b.Helper != null) why = "channels of this helper: " + string.Join(", ", HelperChannels(b.Helper));
                else if (b != null && (ch == "turn" || ch == "nod")) why = $"bone \"{b.Name}\" has no volume";
                else if (b != null) why = "bone channels: " + string.Join(", ", BoneChannels);
            }
            if (ColorTarget(name) >= 0) { where.Error($"\"{name}\" is a colour, and a number is needed here", "one channel of it: " + string.Join(", ", ColorChannels)); return -1; }
            where.Error($"nothing named \"{name}\" can be animated", why ?? Names.Hint(name, Targets.Keys)); return -1;
        }

        void ReadWarp(string name, Node n)
        {
            var from = n["from"].Points(2); var to = n["to"].Points(2); var hold = n["hold"].Points(2); float thin = n["thin"].Num(1, 0.05f, 3);
            foreach (var k in new[] { "from", "to" }) if (!n[k].Exists) n[k].Error($"{k} is required: points along the line, left to right");
            var follow = n["follow"].Items(); var squash = n["squash"].Items(); n.Done();
            if (from.Count < 2 || to.Count < 2) return;
            if (squash.Count > 0 && hold.Count < 2) { n["hold"].Error("squash layers need a hold line"); return; }
            var f = new Curve(from, n["from"]); var t = new Curve(to, n["to"]); var h = hold.Count > 1 ? new Curve(hold, n["hold"]) : null;
            if (follow.Count + squash.Count == 0) n.Warn("warp moves no layer", "list layers under follow or squash");
            foreach (var (list, isFollow) in new[] { (follow, true), (squash, false) })
                foreach (var item in list)
                {
                    string ln = item.Str(); var l = Layers.Find(x => x.Name == ln);
                    if (l == null) { item.Error($"no layer named \"{ln}\"", ln == null ? null : Names.Hint(ln, Layers.Select(x => x.Name))); continue; }
                    if (l.Count == 0) continue;
                    var use = new WarpUse { Channel = Targets[name], Dy = new float[l.Count] };
                    for (int i = 0; i < l.Count; i++)
                    {
                        float x = l.Rest[2 * i], y = l.Rest[2 * i + 1], a = f.At(x), shift = t.At(x) - a;
                        if (isFollow) use.Dy[i] = shift + (thin - 1) * (y - a);
                        else { float b = h.At(x), gap = b - a; use.Dy[i] = Math.Abs(gap) < 0.5f ? 0 : shift * Math.Min(1, Math.Max(0, (b - y) / gap)); }
                    }
                    l.Warps.Add(use);
                }
        }

        /// <summary>y as a smooth function of x through points; flat past both ends.</summary>
        sealed class Curve
        {
            readonly float[] x, y, m;
            public Curve(List<float[]> p, Node n)
            {
                var s = p.OrderBy(q => q[0]).ToList();
                for (int i = 1; i < s.Count; i++) if (s[i][0] - s[i - 1][0] < 0.01f) { n.Error("two points share the same x", "a warp line gives one y for each x"); s.RemoveAt(i--); }
                x = s.Select(q => q[0]).ToArray(); y = s.Select(q => q[1]).ToArray(); m = new float[x.Length];
                for (int i = 0; i < x.Length; i++)
                {
                    int a = Math.Max(0, i - 1), b = Math.Min(x.Length - 1, i + 1);
                    m[i] = b > a ? (y[b] - y[a]) / (x[b] - x[a]) : 0;
                }
            }
            public float At(float v)
            {
                int n = x.Length; if (v <= x[0]) return y[0]; if (v >= x[n - 1]) return y[n - 1];
                int i = 0; while (x[i + 1] < v) i++;
                float h = x[i + 1] - x[i], u = (v - x[i]) / h, u2 = u * u, u3 = u2 * u;
                return y[i] * (2 * u3 - 3 * u2 + 1) + y[i + 1] * (3 * u2 - 2 * u3) + h * (m[i] * (u3 - 2 * u2 + u) + m[i + 1] * (u3 - u2));
            }
        }

        void ReadControl(string name, Node n)
        {
            if (!Name(name, n)) return;
            var r = n["range"].Nums(2, "[min, max]") ?? new float[] { 0, 1 };
            var c = new Control { Name = name, Min = r[0], Max = r[1] };
            if (c.Min > 0 || c.Max < 0 || c.Min >= c.Max) n["range"].Error("range must include 0, which is the original picture");
            foreach (var d in n["drive"].Fields())
            {
                int color = d.Value.IsStr ? ColorTarget(d.Key) : -1; if (color >= 0) { var v = ColorValues(d.Value.Str(), d.Key.EndsWith(".glow")); if (v == null) d.Value.Error("expected a colour", ColorHint); else for (int i = 0; i < 3; i++) if (v[i] != 0) c.Drive.Add((color + i, v[i])); continue; }
                int t = Target(d.Key, d.Value, true); float g = d.Value.Num(1); if (t < 0) continue;
                if (t < ChannelCount) c.Drive.Add((t, g)); else foreach (var (ch, k) in Controls[t - ChannelCount].Drive) c.Drive.Add((ch, g * k));
            }
            if (!n["drive"].Exists) n["drive"].Error("drive is required: { channel: gain }");
            n.Done(); Targets[name] = ChannelCount + Controls.Count; Controls.Add(c);
        }

        void ReadClip(string name, Node n)
        {
            var c = new Clip { Name = name, Length = n["length"].Num(0), Loop = n["loop"].Bool(true) };
            if (c.Length <= 0) { n["length"].Error("length in seconds is required"); c.Length = 1; }
            c.WindTravel = n["wind"]["travel"].Num(0.6f, -20, 20); n["wind"].Done();
            foreach (var f in n["tracks"].Fields())
            {
                var names = Targets.ContainsKey(f.Key) ? new[] { f.Key } : f.Key.Split(',').Select(x => x.Trim()).ToArray(); int colors = names.Count(x => ColorTarget(x) >= 0); if (colors > 0) { ReadColors(c, f.Value, names, colors); continue; }
                var targets = names.Select(x => Target(x, f.Value)).ToArray();
                float stagger = f.Value["stagger"].Num(0); if (names.Length == 1 && f.Value["stagger"].Exists) f.Value["stagger"].Error("stagger needs several targets", "name them with commas: \"a.rot, b.rot\"");
                var tr = new Track { GoesRound = targets.All(GoesRound) }; ReadTrack(tr, f.Value, c); AddTracks(c, tr, f.Value, names, targets, stagger);
            }
            ReadEvents(c, n); ReadOrder(c, n); ReadFaceKeys(c, n["faces"]); n.Done(); Clips[name] = c;
        }

        static void AddTracks(Clip c, Track tr, Node at, string[] names, int[] targets, float stagger)
        {
            for (int i = 0; i < names.Length; i++)
            {
                if (targets[i] < 0) continue; if (c.Tracks.Exists(x => x.Target == targets[i])) { at.Error($"\"{names[i]}\" already has a track in this clip", "base, wave, noise, keys and pulse of one track add up"); continue; }
                c.Tracks.Add(tr.For(names[i], targets[i], stagger < 0 ? (i + 1 - names.Length) * stagger : i * stagger));
            }
        }
        /// <summary>A track of colours is three tracks of numbers.</summary>
        void ReadColors(Clip c, Node n, string[] names, int colors)
        {
            bool glow = names.Any(x => x.EndsWith(".glow")); if (colors < names.Length || names.Any(x => x.EndsWith(".glow") != glow)) { n.Error("these targets cannot share a track", "give color, glow and numbers tracks of their own"); return; }
            float stagger = n["stagger"].Num(0); if (names.Length == 1 && n["stagger"].Exists) n["stagger"].Error("stagger needs several targets", "name them with commas: \"a.color, b.color\"");
            for (int part = 0; part < 3; part++)
            {
                var one = ColorTrack(n, glow, part); one["stagger"].Num(0); var tr = new Track(); ReadTrack(tr, one, c); int p = part; AddTracks(c, tr, one, names.Select(x => x.Substring(0, x.LastIndexOf('.') + 1) + ColorChannels[(glow ? 3 : 0) + p]).ToArray(), names.Select(x => ColorTarget(x) + p).ToArray(), stagger);
            }
        }

        static void ReadTrack(Track t, Node n, Clip c)
        {
            if (n.IsNum) { t.Base = n.Num(0); return; }
            t.Base = n["base"].Num(0); t.Delay = n["delay"].Num(0);
            foreach (var w in n["wave"].Items())
            {
                var a = w.Nums(3, "a wave [amplitude, cycles, phase]"); if (a == null) continue;
                if (c.Loop && (a[1] != MathF.Round(a[1]) || a[1] == 0)) w.Error($"cycles must be a whole number in a looping clip, got {a[1]}", $"cycles are counted over the whole {c.Length}s length");
                t.Waves.Add(a);
            }
            var no = n["noise"];
            if (no.Exists)
            {
                float amp = no["amp"].Num(1); var cy = no["cycles"].Nums(2, "[slowest, fastest] whole numbers") ?? new float[] { 1, 3 }; int seed = (int)no["seed"].Num(1); no.Done();
                int lo = (int)cy[0], hi = (int)cy[1];
                if (lo < 1 || hi < lo || lo != cy[0] || hi != cy[1]) no["cycles"].Error("cycles must be whole numbers, slowest first, at least 1");
                else
                {
                    uint s = (uint)seed * 2654435761u + 12345; float Rnd() { s ^= s << 13; s ^= s >> 17; s ^= s << 5; return (s & 0xFFFFFF) / 16777216f; }
                    var parts = new List<float[]>(); for (int k = lo; k <= hi; k++) { float g = 0.7f + 0.6f * Rnd(); parts.Add(new[] { g / MathF.Sqrt(k), k, Rnd() }); }
                    float peak = 1e-6f; for (int i = 0; i < 720; i++) { float v = 0; foreach (var p in parts) v += p[0] * MathF.Sin(2 * MathF.PI * (p[1] * i / 720f + p[2])); peak = Math.Max(peak, Math.Abs(v)); }
                    foreach (var p in parts) { p[0] *= amp / peak; t.Waves.Add(p); } // amp is the real peak
                }
            }
            if (n["keys"].Exists) ReadKeys(t, n, c);
            else foreach (var k in new[] { "ease", "repeat", "yoyo", "pause" }) if (n[k].Exists) n[k].Error($"{k} is for keys, and this track has none");
            var pu = n["pulse"];
            if (pu.Exists)
            {
                var at = new List<float>(); foreach (var a in pu["at"].Items()) at.Add(a.Num(0, 0, c.Length));
                var shape = pu["shape"].Points(2); pu.Done();
                if (at.Count > 0 && shape.Count > 1)
                {
                    for (int i = 1; i < shape.Count; i++) if (shape[i][0] <= shape[i - 1][0]) pu["shape"].Error("shape times must increase");
                    if (shape[0][1] != 0 || shape[shape.Count - 1][1] != 0) pu["shape"].Error("shape must start and end at 0");
                    t.PulseAt = at.ToArray(); t.PulseT = shape.Select(p => p[0]).ToArray(); t.PulseV = shape.Select(p => p[1]).ToArray();
                }
                else pu.Error("pulse needs at [times] and shape [[time, value], ...]");
            }
            n.Done();
        }

        static void ReadKeys(Track t, Node track, Clip c)
        {
            var n = track["keys"]; var T = new List<float>(); var V = new List<float>(); var E = new List<Easing>(); var usual = Easing.Read(track["ease"], Easing.Smooth);
            foreach (var k in n.Items())
            {
                var p = k.Items();
                if (p.Count < 2 || p.Count > 3) { k.Error("expected a key [time, value] or [time, value, ease]"); continue; }
                float time = p[0].Num(0, 0, c.Length); var ease = p.Count == 3 ? Easing.Read(p[2], usual) : usual;
                if (T.Count > 0 && time <= T[T.Count - 1]) { k.Error("key times must increase"); continue; }
                T.Add(time); V.Add(p[1].Num(0)); E.Add(ease);
            }
            if (T.Count == 0) { n.Error("keys is empty"); return; }
            int written = T.Count; Repeat(T, V, E, track, c); bool lap = false;
            if (c.Loop && T.Count > 1 && T[0] == 0 && T[T.Count - 1] == c.Length)
            {
                float gone = V[V.Count - 1] - V[0]; lap = t.GoesRound && gone != 0 && gone == MathF.Round(gone); // ends where it began, after whole laps
                if (gone != 0 && !lap) n.Error($"the loop jumps: first value {V[0]}, last value {V[V.Count - 1]}", t.GoesRound ? "on a closed curve a whole number more or less is the same place, so end on one of these" : written == T.Count ? "leave out the last key; the clip returns to the first key by itself" : "play them an even number of times, or leave time after the last play to return in");
                if (!lap) { T.RemoveAt(T.Count - 1); V.RemoveAt(V.Count - 1); E.RemoveAt(E.Count - 1); }
            }
            int m = T.Count; t.KeyT = T.ToArray(); t.KeyV = V.ToArray(); t.KeyEase = E.Select(e => e.Kind).ToArray(); t.KeyCurve = E.ToArray(); t.KeyM = new float[m];
            if (m < 2) return;
            // tangents that never overshoot (Fritsch-Carlson), wrapping around when the clip loops
            for (int i = 0; i < m; i++)
            {
                if (!c.Loop && (i == 0 || i == m - 1)) continue;
                int a = (i + m - 1) % m, b = (i + 1) % m; float h0 = T[i] - T[a], h1 = T[b] - T[i]; if (h0 <= 0) h0 += c.Length; if (h1 <= 0) h1 += c.Length;
                float d0 = (V[i] - V[a]) / h0, d1 = (V[b] - V[i]) / h1;
                if (lap && (i == 0 || i == m - 1)) { h0 = T[m - 1] - T[m - 2]; h1 = T[1] - T[0]; d0 = (V[m - 1] - V[m - 2]) / h0; d1 = (V[1] - V[0]) / h1; } // the two are one moment
                if (d0 * d1 <= 0) continue;
                float w0 = 2 * h1 + h0, w1 = h1 + 2 * h0; t.KeyM[i] = (w0 + w1) / (w0 / d0 + w1 / d1);
            }
        }
    }
}
