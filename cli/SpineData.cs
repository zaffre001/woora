// What a Spine export says, read from JSON into plain lists. SpineBinary reads the same from bytes. Nothing is worked out here: angles are in degrees counterclockwise, y goes up.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Woora.Cli
{
    static partial class Spine
    {
        internal enum Inherit { Normal, OnlyTranslation, NoRotationOrReflection, NoScale, NoScaleOrReflection }
        internal enum Kind { Region, Box, Mesh, Linked, Path, Point, Clipping }
        internal enum Pull { Ik, Transform, Path }

        internal sealed class Bone { public string Name; public int Parent = -1; public double Length, X, Y, Rot, Sx = 1, Sy = 1, Kx, Ky; public Inherit Inherit; public bool Skin; }
        /// <summary>Color: light r, g, b, alpha and dark r, g, b. Without Tinted dark is black.</summary>
        internal sealed class Slot { public string Name, Attachment; public int Bone, Blend; public double[] Color = { 1, 1, 1, 1, 0, 0, 0 }; public bool Tinted; }

        /// <summary>One constraint. Values: what its timelines can change. IK: mix, softness, bend (1 or -1), compress, stretch. Transform: mixes of rotation, x, y, scale x, scale y, shear y. Path: position, spacing, mixes of rotation, x, y.</summary>
        internal sealed class Constraint
        {
            public Pull Kind; public string Name; public int Order, Target, Index; public int[] Bones; public bool Skin; public double[] Values;
            public bool Uniform, Local, Relative; public double[] Offset = new double[6];
            public int PositionMode = 1, SpacingMode, RotateMode; public double Rotation; public bool[] Off; // fixed, percent | length, fixed, percent, proportional | tangent, chain, chainScale. Off: mixes that never count, also when a clip has keys for them
        }

        internal sealed class Attachment
        {
            public Kind Kind; public string Key, Name, Path, Skin; public int Slot; public double[] Color = { 1, 1, 1, 1 };
            public double X, Y, Rot, Sx = 1, Sy = 1, W, H;
            public double[] Uv; public int[] Tris;
            /// <summary>Each vertex is a sum over From[i]..From[i+1] of Share x the place (X, Y) on a bone; bone -1 is that of the slot.</summary>
            public int Count; public int[] From, On; public double[] At, Share;
            public int End = -1; public bool Closed, Even = true; public double[] Lengths;
            public string ParentKey, ParentSkin; public int ParentSkinNo = -1, ParentSlot = -1; public bool Follows = true;
            /// <summary>The attachment whose deform timelines count for this one: itself, or the source of a linked mesh.</summary>
            public Attachment Shaped; public Attachment Source;
            public int[] Frames;                // Frames: count, start, digits, setup of a sequence
            public string Region => Frames == null ? Path : Path + (Frames[1] + Frames[3]).ToString(CultureInfo.InvariantCulture).PadLeft(Frames[2], '0');
        }
        internal sealed class Skin { public string Name; public readonly HashSet<int> Bones = new HashSet<int>(); public readonly HashSet<(Pull, string)> Pulls = new HashSet<(Pull, string)>(); public readonly List<Attachment> Attachments = new List<Attachment>(); public Attachment Find(int slot, string key) => Attachments.Find(a => a.Slot == slot && a.Key == key); }

        internal enum Of { Bone, Slot, Ik, Transform, Path }
        /// <summary>Keys of one or more numbers. Ease: 0 linear, 1 stepped, 2 Bezier with Curve: seconds and value of both handles for each number.</summary>
        internal sealed class Timeline
        {
            public Of Of; public int Index; public int[] Fields; public string What;
            public double[] T; public double[][] V, Curve; public byte[] Ease;
            /// <summary>The last key that has come. Before: just before the time, so that a key at that very time has not come yet. -1: none.</summary>
            public static int At(double[] T, double t, bool before) { int lo = -1, hi = T.Length; while (hi - lo > 1) { int m = (lo + hi) / 2; if (before ? T[m] < t : T[m] <= t) lo = m; else hi = m; } return lo; }
            public double Value(int part, double t, bool before)
            {
                int i = At(T, t, before); if (i < 0) return double.NaN; if (i == T.Length - 1 || Ease[i] == 1 || Of == Of.Ik && part > 1) return V[i][part]; // yes or no does not glide
                double a = V[i][part], b = V[i + 1][part]; if (Ease[i] == 0) return a + (b - a) * (t - T[i]) / (T[i + 1] - T[i]);
                var c = Curve[i]; int o = 4 * part; return Bezier(T[i], a, c[o], c[o + 1], c[o + 2], c[o + 3], T[i + 1], b, t);
            }
        }
        /// <summary>The height of a curve at x. Its handles do not turn back in x.</summary>
        internal static double Bezier(double x0, double y0, double x1, double y1, double x2, double y2, double x3, double y3, double x)
        {
            double lo = 0, hi = 1, s = (x - x0) / (x3 - x0); double P(double a, double b, double c, double d) { double r = 1 - s; return r * r * r * a + 3 * r * r * s * b + 3 * r * s * s * c + s * s * s * d; }
            if (!(s > 0)) return y0; if (s >= 1) return y3;
            for (int i = 0; i < 60; i++) { double e = P(x0, x1, x2, x3) - x; if (Math.Abs(e) < 1e-12) break; if (e < 0) lo = s; else hi = s; double r = 1 - s, slope = 3 * (r * r * (x1 - x0) + 2 * r * s * (x2 - x1) + s * s * (x3 - x2)), next = s - e / slope; s = next > lo && next < hi ? next : (lo + hi) / 2; }
            return P(y0, y1, y2, y3);
        }

        /// <summary>Moves: for each key the offsets of the source's numbers in At, or null for none.</summary>
        internal sealed class Deform { public int Slot; public Attachment On; public double[] T; public double[][] Moves, Curve; public byte[] Ease; }
        internal sealed class Swap { public int Slot; public double[] T; public string[] Key; }
        internal sealed class Turned { public int Bone; public double[] T; public Inherit[] To; }
        internal sealed class Said { public double T, Number; public string Name, Text; public int Whole; }
        internal sealed class Anim
        {
            public string Name; public double Length; public readonly List<Timeline> Lines = new List<Timeline>(); public readonly List<Deform> Deforms = new List<Deform>(); public readonly List<Swap> Swaps = new List<Swap>(); public readonly List<Turned> Turns = new List<Turned>();
            public double[] OrderT = new double[0]; public List<int[]> Orders = new List<int[]>(); // slots from back to front. An empty array is that of the setup
            public readonly List<Said> Events = new List<Said>();
        }

        internal sealed class Data
        {
            public string Version; public int Major, Minor; public double X, Y, W, H; public string Images;
            public readonly List<Bone> Bones = new List<Bone>(); public readonly List<Slot> Slots = new List<Slot>(); public List<Constraint> Pulls = new List<Constraint>(); public readonly List<Skin> Skins = new List<Skin>();
            public readonly List<Said> Events = new List<Said>(); public readonly List<Anim> Anims = new List<Anim>(); public readonly List<(string what, string who)> Lost = new List<(string, string)>();
            public Skin Default => Skins.Find(s => s.Name == "default");
            public void SetVersion(string v)
            {
                Version = v; var p = (v ?? "").Split('.', '-'); if (p.Length < 2 || !int.TryParse(p[0], out Major) || !int.TryParse(p[1], out Minor)) throw new Fail($"the file does not say which version of Spine it is from (found \"{v}\"). Export it again from Spine 3.8 or newer");
                if (Major < 3 || Major == 3 && Minor < 8) throw new Fail($"this is an export of Spine {v}, and only 3.8 to 4.3 can be read. Open the project in a newer Spine and export it again"); if (Major > 4 || Major == 4 && Minor > 3) throw new Fail($"this is an export of Spine {v}, which is newer than what can be read. Export it for version 4.2");
            }
            public bool Before(int major, int minor) => Major < major || Major == major && Minor < minor;

            /// <summary>Once all skins are read, and before the clips, which move vertices by their number.</summary>
            public void LinkMeshes() { foreach (var a in Skins.SelectMany(s => s.Attachments)) Link(a, 0); foreach (var a in Skins.SelectMany(s => s.Attachments)) Fits(a); }
            /// <summary>What needs everything to be read: lengths of clips, the order of constraints.</summary>
            public void Finish()
            {
                for (int i = 0; i < Bones.Count; i++) if (Bones[i].Parent >= i) throw Bad($"bone {Bones[i].Name} comes before its parent");
                if (Bones.Count == 0) throw Bad("it has no bones"); if (Bones.Count > 5000 || Slots.Count > 20000) throw Bad("it has too many bones or slots");
                foreach (var a in Anims) a.Deforms.RemoveAll(d => { if (d.On == null) return true; int n = d.On.At?.Length ?? 0; foreach (var m in d.Moves) if (m != null && m.Length != n) throw Bad($"clip {a.Name} moves {m.Length} numbers of {d.On.Name}, which has {n}"); return false; });
                Pulls = Pulls.OrderBy(p => p.Order).ToList();
                foreach (var a in Anims)
                {
                    foreach (var t in a.Lines.Select(l => l.T).Concat(a.Deforms.Select(l => l.T)).Concat(a.Swaps.Select(l => l.T)).Concat(a.Turns.Select(l => l.T)).Append(a.OrderT)) for (int i = 0; i < t.Length; i++) { if (!(t[i] >= 0 && t[i] < 36000) || i > 0 && t[i] < t[i - 1]) throw Bad($"the times of clip {a.Name} are out of order"); a.Length = Math.Max(a.Length, t[i]); }
                    foreach (var e in a.Events) { if (!(e.T >= 0 && e.T < 36000)) throw Bad($"clip {a.Name} has an event at {e.T}"); a.Length = Math.Max(a.Length, e.T); }
                }
            }
            void Link(Attachment a, int deep)
            {
                if (a.Source != null || a.Kind != Kind.Linked) return; if (deep > 50) throw Bad($"the linked mesh {a.Name} is linked to itself");
                var skin = a.ParentSkinNo >= 0 ? a.ParentSkinNo < Skins.Count ? Skins[a.ParentSkinNo] : null : Skins.Find(s => s.Name == (a.ParentSkin ?? "default")); var p = skin?.Find(a.ParentSlot >= 0 ? a.ParentSlot : a.Slot, a.ParentKey);
                if (p == null || p.Kind != Kind.Mesh && p.Kind != Kind.Linked) throw Bad($"the mesh \"{a.ParentKey}\" that {a.Name} is linked to is missing"); Link(p, deep + 1);
                a.Source = p; a.Uv = p.Uv; a.Tris = p.Tris; a.Count = p.Count; a.From = p.From; a.On = p.On; a.At = p.At; a.Share = p.Share; a.Shaped = a.Follows ? p.Shaped : a;
            }
            void Fits(Attachment a)
            {
                if (a.On != null) foreach (int b in a.On) if (b < -1 || b >= Bones.Count) throw Bad($"{a.Name} hangs from bone {b}, which is not there");
                if (a.Kind == Kind.Mesh || a.Kind == Kind.Linked) { if (a.Uv == null || a.Uv.Length != 2 * a.Count) throw Bad($"the mesh {a.Name} has {a.Uv?.Length / 2} places in the picture for {a.Count} vertices"); foreach (int t in a.Tris) if (t < 0 || t >= a.Count) throw Bad($"the mesh {a.Name} has a triangle with vertex {t} of {a.Count}"); if (a.Tris.Length % 3 != 0) throw Bad($"the triangles of mesh {a.Name} are incomplete"); }
            }
            public int[] Reorder((int slot, int by)[] moved, string clip)
            {
                int n = Slots.Count; if (moved.Length == 0) return new int[0]; var to = Enumerable.Repeat(-1, n).ToArray(); var listed = new bool[n];
                foreach (var (s, by) in moved) { if (s < 0 || s >= n || s + (long)by < 0 || s + (long)by >= n || listed[s] || to[s + by] >= 0) throw Bad($"the drawing order of clip {clip} does not add up"); listed[s] = true; to[s + by] = s; }
                int at = 0; for (int s = 0; s < n; s++) if (!listed[s]) { while (to[at] >= 0) at++; to[at] = s; } return to;
            }
        }
        internal static InvalidDataException Bad(string why) => new InvalidDataException("the file is damaged: " + why);

        // ---- JSON ----

        sealed class Reader
        {
            public Data D = new Data(); readonly Dictionary<string, int> bones = new Dictionary<string, int>(), slots = new Dictionary<string, int>();
            static JObj Obj(object o, string what) => o as JObj ?? throw Bad($"{what} is not an object");
            static object Get(JObj o, string k) => o.Map.TryGetValue(k, out var v) ? v : null;
            static double Num(JObj o, string k, double d) { var v = Get(o, k); if (v == null) return d; if (v is double n && Math.Abs(n) < 1e12) return n; throw Bad($"\"{k}\" should be a number"); }
            static string Str(JObj o, string k, string d = null) { var v = Get(o, k); if (v == null) return d; return v as string ?? (v is double n ? n.ToString(CultureInfo.InvariantCulture) : throw Bad($"\"{k}\" should be text")); }
            static bool Yes(JObj o, string k, bool d) { var v = Get(o, k); if (v == null) return d; return v is bool b ? b : throw Bad($"\"{k}\" should be true or false"); }
            static int Int(JObj o, string k, int d) { double v = Num(o, k, d); return v == Math.Floor(v) && Math.Abs(v) < 1e9 ? (int)v : throw Bad($"\"{k}\" should be a whole number"); }
            static IEnumerable<JObj> List(JObj o, string k) { var v = Get(o, k); if (v == null) return new JObj[0]; return (v as List<object> ?? throw Bad($"\"{k}\" should be a list")).Select(x => Obj(x, k)); }
            static double[] Nums(JObj o, string k) { var v = Get(o, k); if (v == null) return null; return (v as List<object> ?? throw Bad($"\"{k}\" should be a list")).Select(x => x is double d && Math.Abs(d) < 1e12 ? d : throw Bad($"\"{k}\" should hold numbers")).ToArray(); }
            static IEnumerable<(string, JObj)> Each(JObj o, string k) { var v = Get(o, k); if (v == null) yield break; var m = Obj(v, k); foreach (var i in m.Keys) yield return (i, Obj(m.Map[i], i)); }
            static IEnumerable<(string, object)> Any(JObj o) { foreach (var i in o.Keys) if (o.Map[i] != null) yield return (i, o.Map[i]); }
            static IEnumerable<JObj> Keys(object v, string what) => (v as List<object> ?? throw Bad($"the keys of {what} should be a list")).Select(x => Obj(x, what));
            static double[] Hex(string s)
            {
                if (s == null) return null; if (s.StartsWith("#")) s = s.Substring(1); if (s.Length != 6 && s.Length != 8 || !uint.TryParse(s, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint v)) throw Bad($"\"{s}\" is not a colour");
                if (s.Length == 6) v = v << 8 | 255; return new[] { 24, 16, 8, 0 }.Select(k => (v >> k & 255) / 255.0).ToArray();
            }
            int Find(Dictionary<string, int> d, string name, string what) => name != null && d.TryGetValue(name, out int i) ? i : throw Bad($"there is no {what} \"{name}\"");
            int BoneOf(string n) => Find(bones, n, "bone"); int SlotOf(string n) => Find(slots, n, "slot");
            static T Choice<T>(string s, T d) where T : struct => s == null ? d : Enum.TryParse<T>(s, true, out var v) ? v : throw Bad($"\"{s}\" is not known");
            static int Choice(string s, int d, params string[] all) { if (s == null) return d; int i = Array.FindIndex(all, x => x.Equals(s.Replace(" ", ""), StringComparison.OrdinalIgnoreCase)); return i >= 0 ? i : throw Bad($"\"{s}\" is not known"); }
            static readonly string[] Blends = { "normal", "additive", "multiply", "screen" };

            public Data Read(string text)
            {
                object doc; try { doc = Json.Parse(text); } catch (FormatException e) { throw new Fail($"not valid JSON: {e.Message}. In Spine, export with the format JSON, not JavaScript or Minimal"); }
                var root = Obj(doc, "the document"); var head = Obj(Get(root, "skeleton") ?? throw Bad("\"skeleton\" is missing"), "skeleton"); D.SetVersion(Str(head, "spine")); D.X = Num(head, "x", 0); D.Y = Num(head, "y", 0); D.W = Num(head, "width", 0); D.H = Num(head, "height", 0); D.Images = Str(head, "images");
                foreach (var o in List(root, "bones"))
                {
                    var b = new Bone { Name = Str(o, "name") ?? throw Bad("a bone has no name"), Length = Num(o, "length", 0), X = Num(o, "x", 0), Y = Num(o, "y", 0), Rot = Num(o, "rotation", 0), Sx = Num(o, "scaleX", 1), Sy = Num(o, "scaleY", 1), Kx = Num(o, "shearX", 0), Ky = Num(o, "shearY", 0), Skin = Yes(o, "skin", false) };
                    b.Inherit = Choice(Str(o, "inherit") ?? Str(o, "transform"), Inherit.Normal); if (Str(o, "parent") is string p) b.Parent = BoneOf(p); else if (D.Bones.Count > 0) throw Bad($"bone {b.Name} has no parent"); if (!bones.TryAdd(b.Name, D.Bones.Count)) throw Bad($"there are two bones {b.Name}"); D.Bones.Add(b);
                }
                foreach (var o in List(root, "slots"))
                {
                    var s = new Slot { Name = Str(o, "name") ?? throw Bad("a slot has no name"), Bone = BoneOf(Str(o, "bone")), Attachment = Str(o, "attachment"), Blend = Choice(Str(o, "blend"), 0, Blends) };
                    (Hex(Str(o, "color")) ?? new double[] { 1, 1, 1, 1 }).CopyTo(s.Color, 0); var dark = Hex(Str(o, "dark")); if (dark != null) { s.Tinted = true; Array.Copy(dark, 0, s.Color, 4, 3); } if (!slots.TryAdd(s.Name, D.Slots.Count)) throw Bad($"there are two slots {s.Name}"); D.Slots.Add(s);
                }
                ReadConstraints(root); ReadSkins(Get(root, "skins")); D.LinkMeshes();
                foreach (var (name, o) in Each(root, "events")) { D.Events.Add(new Said { Name = name, Whole = Int(o, "int", 0), Number = Num(o, "float", 0), Text = Str(o, "string", "") }); if (Str(o, "audio") is string f && f.Length > 0) Sounds(name); }
                foreach (var (name, o) in Each(root, "animations")) ReadAnim(name, o);
                D.Finish(); return D;
            }
            void Sounds(string name) => D.Lost.Add(("events with a sound tell the game their name, but play no sound", name));

            void ReadConstraints(JObj root)
            {
                int n = 0;
                foreach (var k in new[] { "ik", "transform", "path", "physics" }) foreach (var o in List(root, k)) One(k, o, Int(o, "order", 0));
                foreach (var o in List(root, "constraints")) One(Str(o, "type"), o, n++);
                void One(string kind, JObj o, int order)
                {
                    string name = Str(o, "name", ""); if (kind == "physics") { D.Lost.Add((Physics, name)); return; } if (kind == "slider") { D.Lost.Add((Sliders, name)); return; }
                    var c = new Constraint { Name = name, Order = order, Skin = Yes(o, "skin", false), Bones = ((Get(o, "bones") as List<object>) ?? new List<object>()).Select(b => BoneOf(b as string)).ToArray() }; string at = Str(o, "target") ?? Str(o, "source") ?? Str(o, "slot");
                    if (kind == "ik") { c.Kind = Pull.Ik; c.Target = BoneOf(at); c.Uniform = Yes(o, "uniform", Str(o, "scaleY") == "uniform" || Str(o, "scaleYMode") == "uniform"); c.Values = new[] { Num(o, "mix", 1), Num(o, "softness", 0), Yes(o, "bendPositive", true) ? 1 : -1, Yes(o, "compress", false) ? 1 : 0, Yes(o, "stretch", false) ? 1 : 0 }; }
                    else if (kind == "path")
                    {
                        c.Kind = Pull.Path; c.Target = SlotOf(at); c.PositionMode = Choice(Str(o, "positionMode"), 1, "fixed", "percent"); c.SpacingMode = Choice(Str(o, "spacingMode"), 0, "length", "fixed", "percent", "proportional"); c.RotateMode = Choice(Str(o, "rotateMode"), 0, "tangent", "chain", "chainScale"); c.Rotation = Num(o, "rotation", 0);
                        double x = Num(o, "mixX", Num(o, "translateMix", 1)); c.Values = new[] { Num(o, "position", 0), Num(o, "spacing", 0), Num(o, "mixRotate", Num(o, "rotateMix", 1)), x, Num(o, "mixY", x) };
                    }
                    else if (kind == "transform")
                    {
                        c.Kind = Pull.Transform; c.Target = BoneOf(at); c.Local = Yes(o, "local", false); c.Relative = Yes(o, "relative", Yes(o, "additive", false)); c.Offset = new[] { "rotation", "x", "y", "scaleX", "scaleY", "shearY" }.Select(k => Num(o, k, 0)).ToArray(); c.Values = Mixes(o);
                        if (order >= 0 && Get(root, "constraints") != null) Mapped(c, o);
                    }
                    else { D.Lost.Add(($"a constraint of the kind \"{kind}\" is not known and was left out", name)); return; }
                    c.Index = D.Pulls.Count(p => p.Kind == c.Kind); D.Pulls.Add(c);
                }
            }
            static double[] Mixes(JObj o) { double x = Num(o, "mixX", Num(o, "translateMix", 1)), s = Num(o, "mixScaleX", Num(o, "scaleMix", 1)); return new[] { Num(o, "mixRotate", Num(o, "rotateMix", 1)), x, Num(o, "mixY", x), s, Num(o, "mixScaleY", s), Num(o, "mixShearY", Num(o, "shearMix", 1)) }; }
            /// <summary>From 4.3 on a constraint lists what is taken from where. What goes from a property to the same one is as before.</summary>
            void Mapped(Constraint c, JObj o)
            {
                bool from = Yes(o, "localSource", false), to = Yes(o, "localTarget", false); c.Local = from && to; if (from != to) D.Lost.Add(("a constraint that goes from local to world values is taken as one between world values", c.Name)); var names = new[] { "rotate", "x", "y", "scaleX", "scaleY", "shearY" }; var on = new bool[6];
                foreach (var (p, q) in Each(o, "properties"))
                    foreach (var (r, t) in Each(q, "to"))
                    {
                        int i = Array.IndexOf(names, p); if (i < 0 || p != r || Num(t, "scale", 1) != 1) { D.Lost.Add(("a constraint that turns one property into another was left out", $"{c.Name} ({p} to {r})")); continue; }
                        on[i] = true; if (Get(q, "offset") != null || Get(t, "offset") != null) c.Offset[i] = Num(q, "offset", 0) + Num(t, "offset", 0);
                    }
                c.Values = c.Values.Select((v, i) => on[i] ? v : 0).ToArray(); c.Off = on.Select(v => !v).ToArray();
            }

            void ReadSkins(object v)
            {
                if (v == null) return; var all = v is JObj old ? old.Keys.Select(k => (k, Obj(old.Map[k], k), Obj(old.Map[k], k))) : (v as List<object> ?? throw Bad("\"skins\" should be a list")).Select(x => Obj(x, "a skin")).Select(o => (Str(o, "name", "default"), o, Get(o, "attachments") == null ? new JObj() : Obj(Get(o, "attachments"), "attachments")));
                foreach (var (name, o, parts) in all)
                {
                    var s = new Skin { Name = name }; D.Skins.Add(s);
                    if (!(v is JObj)) { List<string> Names(string k) => (Get(o, k) as List<object> ?? new List<object>()).OfType<string>().ToList(); foreach (var b in Names("bones")) s.Bones.Add(BoneOf(b)); foreach (var (k, p) in new[] { ("ik", Pull.Ik), ("transform", Pull.Transform), ("path", Pull.Path) }) foreach (var n in Names(k)) s.Pulls.Add((p, n)); foreach (var n in Names("constraints")) foreach (Pull p in Enum.GetValues(typeof(Pull))) s.Pulls.Add((p, n)); }
                    foreach (var (slot, a) in Any(parts)) foreach (var (key, q) in Any(Obj(a, slot))) s.Attachments.Add(ReadAttachment(SlotOf(slot), key, name, Obj(q, key)));
                }
            }
            Attachment ReadAttachment(int slot, string key, string skin, JObj o)
            {
                var a = new Attachment { Slot = slot, Key = key, Skin = skin, Name = Str(o, "name", key) }; a.Path = Str(o, "path", a.Name); a.Shaped = a; a.Kind = (Kind)Choice(Str(o, "type"), 0, "region", "boundingbox", "mesh", "linkedmesh", "path", "point", "clipping"); a.Color = Hex(Str(o, "color")) ?? a.Color; a.W = Num(o, "width", 0); a.H = Num(o, "height", 0);
                if (Get(o, "sequence") is JObj q) a.Frames = new[] { Int(q, "count", 1), Int(q, "start", 1), Int(q, "digits", 0), Int(q, "setup", 0) };
                if (a.Frames != null && (a.Frames[2] < 0 || a.Frames[2] > 20)) throw Bad($"the sequence of {a.Name} has {a.Frames[2]} digits"); int Count() => Int(o, "vertexCount", 0);
                switch (a.Kind)
                {
                    case Kind.Region: case Kind.Point: a.X = Num(o, "x", 0); a.Y = Num(o, "y", 0); a.Rot = Num(o, "rotation", 0); a.Sx = Num(o, "scaleX", 1); a.Sy = Num(o, "scaleY", 1); break;
                    case Kind.Mesh: a.Uv = Nums(o, "uvs") ?? throw Bad($"the mesh {a.Name} has no uvs"); a.Tris = (Nums(o, "triangles") ?? new double[0]).Select(x => (int)x).ToArray(); Spread(a, Nums(o, "vertices"), a.Uv.Length / 2); break;
                    case Kind.Linked: a.ParentKey = Str(o, "source") ?? Str(o, "parent"); a.ParentSkin = Str(o, "skin"); a.Follows = Yes(o, "timelines", Yes(o, "deform", true)); if (Str(o, "slot") is string from) a.ParentSlot = SlotOf(from); break;
                    case Kind.Path: a.Closed = Yes(o, "closed", false); a.Even = Yes(o, "constantSpeed", true); a.Lengths = Nums(o, "lengths"); Spread(a, Nums(o, "vertices"), Count()); break;
                    case Kind.Clipping: if (Str(o, "end") is string e) a.End = SlotOf(e); if (Yes(o, "inverse", false)) D.Lost.Add(("a mask that shows what is outside of it was left out", a.Name)); Spread(a, Nums(o, "vertices"), Count()); if (Yes(o, "inverse", false)) a.Count = 0; break;
                    case Kind.Box: Spread(a, Nums(o, "vertices"), Count()); break;
                }
                return a;
            }

            // ---- clips ----

            void ReadAnim(string name, JObj o)
            {
                var a = new Anim { Name = name }; D.Anims.Add(a);
                foreach (var (slot, m) in Each(o, "slots")) foreach (var (what, v) in Any(m))
                {
                    int s = SlotOf(slot); var keys = Keys(v, slot).ToList(); if (keys.Count == 0) continue;
                    if (what == "attachment") a.Swaps.Add(new Swap { Slot = s, T = keys.Select(k => Num(k, "time", 0)).ToArray(), Key = keys.Select(k => Str(k, "name")).ToArray() });
                    else if (what == "alpha") Line(a, Of.Slot, s, what, new[] { 3 }, keys, k => new[] { Num(k, "value", 1) });
                    else if (what == "color" || what == "rgba" || what == "rgb") { int n = what == "rgb" ? 3 : 4; Line(a, Of.Slot, s, what, Enumerable.Range(0, n).ToArray(), keys, k => (Hex(Str(k, "color")) ?? new double[] { 1, 1, 1, 1 }).Take(n).ToArray()); }
                    else if (what == "twoColor" || what == "rgba2" || what == "rgb2") { var f = what == "rgb2" ? new[] { 0, 1, 2, 4, 5, 6 } : Enumerable.Range(0, 7).ToArray(); Line(a, Of.Slot, s, what, f, keys, k => (Hex(Str(k, "light")) ?? new double[] { 1, 1, 1, 1 }).Take(f.Length - 3).Concat((Hex(Str(k, "dark")) ?? new double[4]).Take(3)).ToArray()); }
                    else Unknown(name, what);
                }
                foreach (var (bone, m) in Each(o, "bones")) foreach (var (what, v) in Any(m))
                {
                    int b = BoneOf(bone); var keys = Keys(v, bone).ToList(); if (keys.Count == 0) continue;
                    if (what == "inherit") { a.Turns.Add(new Turned { Bone = b, T = keys.Select(k => Num(k, "time", 0)).ToArray(), To = keys.Select(k => Choice(Str(k, "inherit"), Inherit.Normal)).ToArray() }); continue; }
                    int i = Array.IndexOf(BoneLines, what); if (i < 0) { Unknown(name, what); continue; } var f = BoneFields[i]; double d = f[0] == 3 || f[0] == 4 ? 1 : 0;
                    Line(a, Of.Bone, b, what, f, keys, k => f.Length == 2 ? new[] { Num(k, "x", d), Num(k, "y", d) } : new[] { Num(k, "value", Num(k, "angle", d)) });
                }
                foreach (var (who, v) in Any(Get(o, "ik") is JObj ik ? ik : new JObj())) Line(a, Of.Ik, PullOf(Pull.Ik, who), "ik", new[] { 0, 1, 2, 3, 4 }, Keys(v, who).ToList(), k => new[] { Num(k, "mix", 1), Num(k, "softness", 0), Yes(k, "bendPositive", true) ? 1 : -1, Yes(k, "compress", false) ? 1 : 0, Yes(k, "stretch", false) ? 1 : 0 });
                foreach (var (who, v) in Any(Get(o, "transform") is JObj tr ? tr : new JObj())) Line(a, Of.Transform, PullOf(Pull.Transform, who), "transform", new[] { 0, 1, 2, 3, 4, 5 }, Keys(v, who).ToList(), Mixes);
                foreach (var (who, m) in Each(o, "path")) foreach (var (what, v) in Any(m))
                {
                    int p = PullOf(Pull.Path, who); var keys = Keys(v, who).ToList(); if (what == "position") Line(a, Of.Path, p, what, new[] { 0 }, keys, k => new[] { Num(k, "value", Num(k, "position", 0)) }); else if (what == "spacing") Line(a, Of.Path, p, what, new[] { 1 }, keys, k => new[] { Num(k, "value", Num(k, "spacing", 0)) });
                    else if (what == "mix") Line(a, Of.Path, p, what, new[] { 2, 3, 4 }, keys, k => { double x = Num(k, "mixX", Num(k, "translateMix", 1)); return new[] { Num(k, "mixRotate", Num(k, "rotateMix", 1)), x, Num(k, "mixY", x) }; }); else Unknown(name, what);
                }
                foreach (var (skin, m) in Each(o, D.Before(4, 1) ? "deform" : "attachments")) foreach (var (slot, n) in Any(m)) foreach (var (key, v) in Any(Obj(n, slot)))
                {
                    var on = (D.Skins.Find(s => s.Name == skin) ?? throw Bad($"there is no skin \"{skin}\"")).Find(SlotOf(slot), key); object keys = v;
                    if (v is JObj both) { if (Get(both, "sequence") != null) D.Lost.Add((Sequences, key)); keys = Get(both, "deform"); if (keys == null) continue; } if (on == null) continue;
                    var list = Keys(keys, key).ToList(); if (list.Count == 0) continue; var d = new Deform { Slot = SlotOf(slot), On = on, T = list.Select(k => Num(k, "time", 0)).ToArray(), Curve = new double[list.Count][], Ease = new byte[list.Count] }; int size = on.At?.Length ?? 0;
                    d.Moves = list.Select(k => { var w = Nums(k, "vertices"); if (w == null || w.Length == 0) return null; int from = Int(k, "offset", 0); if (from < 0 || from + (long)w.Length > size) throw Bad($"clip {name} moves more of {key} than it has"); var r = new double[size]; w.CopyTo(r, from); return r; }).ToArray();
                    for (int i = 0; i + 1 < list.Count; i++) ReadCurve(list[i], d.T, i, 1, p => 0, p => 1, d.Ease, d.Curve); a.Deforms.Add(d);
                }
                var order = Get(o, "drawOrder") ?? Get(o, "draworder");
                if (order != null) { var keys = Keys(order, "drawOrder").ToList(); a.OrderT = keys.Select(k => Num(k, "time", 0)).ToArray(); a.Orders = keys.Select(k => D.Reorder(List(k, "offsets").Select(f => (SlotOf(Str(f, "slot")), Int(f, "offset", 0))).ToArray(), name)).ToList(); }
                if (Get(o, "events") != null) foreach (var k in Keys(Get(o, "events"), "events")) { string who = Str(k, "name", ""); var e = D.Events.Find(x => x.Name == who) ?? throw Bad($"there is no event \"{who}\""); a.Events.Add(new Said { T = Num(k, "time", 0), Name = who, Whole = Int(k, "int", e.Whole), Number = Num(k, "float", e.Number), Text = Str(k, "string", e.Text) }); }
                if (Get(o, "physics") != null) D.Lost.Add((Physics, null)); if (Get(o, "slider") != null) D.Lost.Add((Sliders, null));
            }
            void Unknown(string clip, string what) => D.Lost.Add(("keys of a kind that is not known were left out", $"{what} in {clip}"));
            int PullOf(Pull k, string name) { int i = D.Pulls.FindIndex(p => p.Kind == k && p.Name == name); return i >= 0 ? D.Pulls[i].Index : throw Bad($"there is no constraint \"{name}\""); }

            void Line(Anim a, Of of, int index, string what, int[] fields, List<JObj> keys, Func<JObj, double[]> value)
            {
                int n = keys.Count; if (n == 0) return; var l = new Timeline { Of = of, Index = index, What = what, Fields = fields, T = keys.Select(k => Num(k, "time", 0)).ToArray(), V = keys.Select(value).ToArray(), Ease = new byte[n], Curve = new double[n][] };
                if (what == "rotate" && D.Before(4, 0)) for (int i = 1; i < n; i++) l.V[i][0] -= 360 * Math.Round((l.V[i][0] - l.V[i - 1][0]) / 360 - 1e-9); // until 4.0 the short way round counted
                int parts = of == Of.Ik ? 2 : fields.Length; for (int i = 0; i + 1 < n; i++) { ReadCurve(keys[i], l.T, i, parts, p => l.V[i][p], p => l.V[i + 1][p], l.Ease, l.Curve); } Steady(l); a.Lines.Add(l);
            }
            void ReadCurve(JObj k, double[] T, int i, int parts, Func<int, double> from, Func<int, double> to, byte[] ease, double[][] curve)
            {
                var v = Get(k, "curve"); if (v == null) return; if (v is string s) { if (s == "stepped") ease[i] = 1; return; }
                var c = v is double x ? new[] { x, Num(k, "c2", 0), Num(k, "c3", 1), Num(k, "c4", 1) } : Nums(k, "curve"); ease[i] = 2;
                if (D.Before(4, 0)) { if (c.Length != 4) throw Bad($"a curve has {c.Length} numbers"); curve[i] = Enumerable.Range(0, parts).SelectMany(p => new[] { T[i] + c[0] * (T[i + 1] - T[i]), from(p) + c[1] * (to(p) - from(p)), T[i] + c[2] * (T[i + 1] - T[i]), from(p) + c[3] * (to(p) - from(p)) }).ToArray(); }
                else { if (c.Length != 4 * parts) throw Bad($"a curve has {c.Length} numbers, and {4 * parts} are needed"); curve[i] = c; }
            }
        }

        internal const string Physics = "hair, cloth and other parts that physics moves there stand still here. Hang them on chains (SPEC 2.2)", Sliders = "sliders, which play a clip by the place of a bone, were left out", Sequences = "pictures that follow each other in a sequence: only the first one shown is there";
        internal static readonly string[] BoneLines = { "rotate", "translate", "translatex", "translatey", "scale", "scalex", "scaley", "shear", "shearx", "sheary" };
        internal static readonly int[][] BoneFields = { new[] { 0 }, new[] { 1, 2 }, new[] { 1 }, new[] { 2 }, new[] { 3, 4 }, new[] { 3 }, new[] { 4 }, new[] { 5, 6 }, new[] { 5 }, new[] { 6 } };

        /// <summary>The handles of a curve stay between its keys in time.</summary>
        internal static void Steady(Timeline l) { for (int i = 0; i + 1 < l.T.Length; i++) if (l.Ease[i] == 2) for (int k = 0; k < l.Curve[i].Length; k += 2) l.Curve[i][k] = Math.Min(l.T[i + 1], Math.Max(l.T[i], l.Curve[i][k])); }

        /// <summary>Takes a flat list apart: pairs, or for each vertex the number of bones and then bone, x, y and share of each.</summary>
        internal static void Spread(Attachment a, double[] v, int count)
        {
            v = v ?? new double[0]; if (count < 0 || count > v.Length) throw Bad($"{a.Name} should have {count} vertices"); a.Count = count; a.From = new int[count + 1]; var on = new List<int>(); var at = new List<double>(); var share = new List<double>();
            if (v.Length == 2 * count) for (int i = 0; i < count; i++) { on.Add(-1); at.Add(v[2 * i]); at.Add(v[2 * i + 1]); share.Add(1); a.From[i + 1] = i + 1; }
            else
            {
                int p = 0;
                for (int i = 0; i < count; i++)
                {
                    int n = p < v.Length ? (int)v[p++] : -1; if (n < 0 || p + 4L * n > v.Length) throw Bad($"the vertices of {a.Name} are cut short");
                    for (int k = 0; k < n; k++, p += 4) { on.Add((int)v[p]); at.Add(v[p + 1]); at.Add(v[p + 2]); share.Add(v[p + 3]); } a.From[i + 1] = on.Count;
                }
                if (p != v.Length) throw Bad($"{a.Name} has more vertices than it says");
            }
            a.On = on.ToArray(); a.At = at.ToArray(); a.Share = share.ToArray();
        }
    }
}
