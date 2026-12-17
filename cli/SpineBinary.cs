// The same export as bytes: .skel of Spine 4.0, 4.1 and 4.2.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Woora.Cli
{
    static partial class Spine
    {
        /// <summary>Counts are checked against what is left of the file before anything is made for them.</summary>
        sealed class Bytes
        {
            readonly byte[] b; int at; public readonly Data D = new Data(); string[] table = new string[0]; bool extra;
            public Bytes(byte[] b) { this.b = b; }
            void Need(long n) { if (n < 0 || n > b.Length - at) throw Bad($"it ends in the middle (byte {at} of {b.Length})"); }
            int Byte() { Need(1); return b[at++]; }
            bool Yes() { int v = Byte(); return v < 2 ? v == 1 : throw Bad($"unexpected value at byte {at - 1}"); }
            uint Whole() { Need(4); at += 4; return (uint)(b[at - 4] << 24 | b[at - 3] << 16 | b[at - 2] << 8 | b[at - 1]); }
            double Num() { float f = BitConverter.Int32BitsToSingle((int)Whole()); if (!(Math.Abs(f) < 1e12)) throw Bad($"a number at byte {at - 4} is out of range"); return f; }
            double[] Nums(int n) { Need(4L * n); var r = new double[n]; for (int i = 0; i < n; i++) r[i] = Num(); return r; }
            int Var() { uint r = 0; for (int k = 0; k < 35; k += 7) { int v = Byte(); r |= (uint)(v & 127) << k; if (v < 128) break; } return (int)r; }
            int Signed() { int v = Var(); return (int)((uint)v >> 1) ^ -(v & 1); }
            /// <summary>How many of something follow that take at least so many bytes each.</summary>
            int Count(int size = 1) { int n = Var(); if (n < 0 || (long)n * size > b.Length - at) throw Bad($"a count at byte {at} is larger than the file"); return n; }
            string Text() { int n = Var(); if (n == 0) return null; Need(--n); at += n; return Encoding.UTF8.GetString(b, at - n, n); }
            string Ref() { int n = Var(); if (n == 0) return null; return n > 0 && n <= table.Length ? table[n - 1] : throw Bad($"there is no text {n} (byte {at})"); }
            double[] Color() { uint v = Whole(); return new[] { 24, 16, 8, 0 }.Select(k => (v >> k & 255) / 255.0).ToArray(); }
            double[] Shades(int n) => Enumerable.Range(0, n).Select(_ => Byte() / 255.0).ToArray();
            int In<T>(List<T> list, string what) { int i = Var(); return i >= 0 && i < list.Count ? i : throw Bad($"there is no {what} {i} (byte {at})"); }
            T Choice<T>(int v) where T : Enum => Enum.IsDefined(typeof(T), v) ? (T)(object)v : throw Bad($"unknown {typeof(T).Name} {v} at byte {at}");
            int[] SomeBones() => Enumerable.Range(0, Count()).Select(_ => In(D.Bones, "bone")).ToArray();
            static double If(bool on, Func<double> read, double d = 0) => on ? read() : d;

            /// <summary>The version of an export in bytes, or null when the place for it holds no version. 3.8 writes a text first instead of eight bytes.</summary>
            string FindVersion()
            {
                foreach (int skip in new[] { 8, -1 })
                    try { at = skip < 0 ? 0 : skip; if (skip < 0) Text(); string v = Text(); if (v != null && v.Length < 30 && v.Contains(".") && char.IsDigit(v[0])) return v; } catch (Exception e) when (e is System.IO.InvalidDataException || e is ArgumentException) { }
                return null;
            }

            public Data Read()
            {
                string v = FindVersion() ?? throw new Fail("this is no .skel file of Spine, or a damaged one"); D.SetVersion(v); if (D.Before(4, 0) || !D.Before(4, 3)) throw new Fail($"a .skel file of Spine {v} cannot be read, only those of 4.0 to 4.2. Export it as JSON"); bool two = !D.Before(4, 2), one = !D.Before(4, 1);
                D.X = Num(); D.Y = Num(); D.W = Num(); D.H = Num(); if (two) Num(); extra = Yes(); if (extra) { Num(); D.Images = Text(); Text(); }
                table = new string[Count()]; for (int i = 0; i < table.Length; i++) table[i] = Text();
                for (int i = 0, n = Count(34); i < n; i++)
                {
                    var o = new Bone { Name = Text() ?? "" }; if (i > 0) o.Parent = In(D.Bones, "bone"); o.Rot = Num(); o.X = Num(); o.Y = Num(); o.Sx = Num(); o.Sy = Num(); o.Kx = Num(); o.Ky = Num(); o.Length = Num();
                    o.Inherit = Choice<Inherit>(Var()); o.Skin = Yes(); if (extra) { Whole(); if (two) { Text(); Yes(); } } D.Bones.Add(o);
                }
                for (int i = 0, n = Count(12); i < n; i++)
                {
                    var o = new Slot { Name = Text() ?? "", Bone = In(D.Bones, "bone") }; Color().CopyTo(o.Color, 0); uint dark = Whole(); if (dark != uint.MaxValue) { o.Tinted = true; for (int k = 0; k < 3; k++) o.Color[4 + k] = (dark >> (16 - 8 * k) & 255) / 255.0; }
                    o.Attachment = Ref(); o.Blend = Var(); if (o.Blend < 0 || o.Blend > 3) throw Bad($"unknown blend mode {o.Blend}"); if (two && extra) Yes(); D.Slots.Add(o);
                }
                Constraints(two); int none = Count(); if (none > 0) ReadSkin(new Skin { Name = "default" }, none, two, one);
                for (int i = 0, n = Count(5); i < n; i++)
                {
                    var s = new Skin { Name = (two ? Text() : Ref()) ?? "" }; if (two && extra) Whole(); foreach (int k in SomeBones()) s.Bones.Add(k);
                    foreach (Pull p in new[] { Pull.Ik, Pull.Transform, Pull.Path }) for (int k = Count(); k > 0; k--) { int j = Var(); s.Pulls.Add((p, (D.Pulls.Find(c => c.Kind == p && c.Index == j) ?? throw Bad($"there is no constraint {j}")).Name)); }
                    if (two) for (int k = Count(); k > 0; k--) Var(); ReadSkin(s, Count(), two, one);
                }
                D.LinkMeshes(); var loud = new List<bool>();
                for (int i = 0, n = Count(7); i < n; i++) { var e = new Said { Name = (two ? Text() : Ref()) ?? "", Whole = Signed(), Number = Num(), Text = Text() ?? "" }; string f = Text(); loud.Add(f != null); if (f != null) { Num(); Num(); D.Lost.Add(("events with a sound tell the game their name, but play no sound", e.Name)); } D.Events.Add(e); }
                for (int n = Count(11); n > 0; n--) ReadAnim(two, one, loud);
                if (at != b.Length) throw Bad($"{b.Length - at} bytes are left over at its end"); D.Finish(); return D;
            }

            void Constraints(bool two)
            {
                for (int i = 0, n = Count(8); i < n; i++)
                {
                    var c = new Constraint { Kind = Pull.Ik, Index = i, Name = Text() ?? "", Order = Var() }; D.Pulls.Add(c); if (!two) c.Skin = Yes(); c.Bones = SomeBones(); c.Target = In(D.Bones, "bone");
                    if (!two) { double mix = Num(), soft = Num(); int bend = (sbyte)Byte(); c.Values = new[] { mix, soft, bend > 0 ? 1 : -1, Yes() ? 1 : 0, Yes() ? 1 : 0 }; c.Uniform = Yes(); continue; }
                    int f = Byte(); c.Skin = (f & 1) != 0; c.Uniform = (f & 16) != 0; c.Values = new[] { If((f & 32) != 0, () => If((f & 64) != 0, Num, 1)), If((f & 128) != 0, Num), (f & 2) != 0 ? 1 : -1, (f & 4) != 0 ? 1 : 0, (f & 8) != 0 ? 1 : 0 };
                }
                for (int i = 0, n = Count(6); i < n; i++)
                {
                    var c = new Constraint { Kind = Pull.Transform, Index = i, Name = Text() ?? "", Order = Var() }; D.Pulls.Add(c); if (!two) c.Skin = Yes(); c.Bones = SomeBones(); c.Target = In(D.Bones, "bone");
                    if (!two) { c.Local = Yes(); c.Relative = Yes(); c.Offset = Nums(6); c.Values = Nums(6); continue; }
                    int f = Byte(); c.Skin = (f & 1) != 0; c.Local = (f & 2) != 0; c.Relative = (f & 4) != 0; for (int k = 0; k < 5; k++) c.Offset[k] = If((f >> 3 + k & 1) != 0, Num);
                    f = Byte(); c.Offset[5] = If((f & 1) != 0, Num); c.Values = new double[6]; for (int k = 0; k < 6; k++) c.Values[k] = If((f >> 1 + k & 1) != 0, Num);
                }
                for (int i = 0, n = Count(26); i < n; i++)
                {
                    var c = new Constraint { Kind = Pull.Path, Index = i, Name = Text() ?? "", Order = Var(), Skin = Yes(), Bones = SomeBones(), Target = In(D.Slots, "slot") }; D.Pulls.Add(c); bool turned = true;
                    if (two) { int f = Byte(); c.PositionMode = f & 1; c.SpacingMode = f >> 1 & 3; c.RotateMode = f >> 3 & 3; turned = (f & 128) != 0; } else { c.PositionMode = Var(); c.SpacingMode = Var(); c.RotateMode = Var(); }
                    if (c.PositionMode < 0 || c.PositionMode > 1 || c.SpacingMode < 0 || c.SpacingMode > 3 || c.RotateMode < 0 || c.RotateMode > 2) throw Bad($"the path constraint {c.Name} has an unknown mode"); c.Rotation = If(turned, Num); c.Values = Nums(5);
                }
                if (two) for (int n = Count(23); n > 0; n--) { D.Lost.Add((Physics, Text())); Var(); In(D.Bones, "bone"); int f = Byte(); for (int k = 1; k < 7; k++) if ((f >> k & 1) != 0) Num(); Byte(); Nums(3); if ((f & 128) != 0) Num(); Nums(2); if ((Byte() & 128) != 0) Num(); }
            }

            // ---- skins ----

            void ReadSkin(Skin s, int slots, bool two, bool one)
            {
                D.Skins.Add(s); for (; slots > 0; slots--) { int slot = In(D.Slots, "slot"); for (int n = Count(2); n > 0; n--) { string key = Ref() ?? throw Bad("an attachment has no name"); s.Attachments.Add(two ? Read42(slot, key, s.Name) : Read40(slot, key, s.Name, one)); } }
            }
            int[] Sequence(string who) { var f = new[] { Var(), Var(), Var(), Var() }; return f[2] >= 0 && f[2] <= 20 ? f : throw Bad($"the sequence of {who} has {f[2]} digits"); }
            void Vertices(Attachment a, int count, bool weighted)
            {
                if (!weighted) { Spread(a, Nums(2 * count), count); return; } var v = new List<double>();
                for (int i = 0; i < count; i++) { int n = Count(13); v.Add(n); for (; n > 0; n--) { v.Add(In(D.Bones, "bone")); v.AddRange(Nums(3)); } } Spread(a, v.ToArray(), count);
            }
            void Place(Attachment a) { a.X = Num(); a.Y = Num(); a.Sx = Num(); a.Sy = Num(); a.W = Num(); a.H = Num(); }
            Attachment Read42(int slot, string key, string skin)
            {
                int f = Byte(); var a = new Attachment { Slot = slot, Key = key, Skin = skin, Kind = Choice<Kind>(f & 7) }; a.Shaped = a; a.Name = (f & 8) != 0 ? Ref() ?? key : key; a.Path = a.Name;
                if (a.Kind == Kind.Region || a.Kind == Kind.Mesh || a.Kind == Kind.Linked) { if ((f & 16) != 0) a.Path = Ref() ?? a.Name; if ((f & 32) != 0) a.Color = Color(); if ((f & 64) != 0) a.Frames = Sequence(key); }
                switch (a.Kind)
                {
                    case Kind.Region: a.Rot = If((f & 128) != 0, Num); Place(a); break;
                    case Kind.Mesh:
                        int hull = Var(), n = Count(8); Vertices(a, n, (f & 128) != 0); a.Uv = Nums(2 * n); long corners = 3 * (2L * n - hull - 2); Need(corners); a.Tris = Enumerable.Range(0, (int)corners).Select(_ => Var()).ToArray();
                        if (extra) { for (int e = Count(); e > 0; e--) Var(); a.W = Num(); a.H = Num(); } break;
                    case Kind.Linked: a.Follows = (f & 128) != 0; a.ParentSkinNo = Var(); a.ParentKey = Ref(); if (extra) { a.W = Num(); a.H = Num(); } break;
                    case Kind.Path: a.Closed = (f & 16) != 0; a.Even = (f & 32) != 0; n = Count(8); Vertices(a, n, (f & 64) != 0); a.Lengths = Nums(n / 3); if (extra) Whole(); break;
                    case Kind.Point: a.Rot = Num(); a.X = Num(); a.Y = Num(); if (extra) Whole(); break;
                    case Kind.Clipping: a.End = In(D.Slots, "slot"); n = Count(8); Vertices(a, n, (f & 16) != 0); if (extra) Whole(); break;
                    case Kind.Box: n = Count(8); Vertices(a, n, (f & 16) != 0); if (extra) Whole(); break;
                }
                return a;
            }
            Attachment Read40(int slot, string key, string skin, bool one)
            {
                var a = new Attachment { Slot = slot, Key = key, Skin = skin, Name = Ref() ?? key }; a.Shaped = a; a.Path = a.Name; a.Kind = Choice<Kind>(Byte()); void Frames() { if (one && Yes()) a.Frames = Sequence(key); } int n;
                switch (a.Kind)
                {
                    case Kind.Region: a.Path = Ref() ?? a.Name; a.Rot = Num(); Place(a); a.Color = Color(); Frames(); break;
                    case Kind.Mesh:
                        a.Path = Ref() ?? a.Name; a.Color = Color(); n = Count(8); a.Uv = Nums(2 * n); a.Tris = Enumerable.Range(0, Count(2)).Select(_ => Byte() << 8 | Byte()).ToArray(); Vertices(a, n, Yes()); Var(); Frames();
                        if (extra) { for (int e = Count(2); e > 0; e--) { Byte(); Byte(); } a.W = Num(); a.H = Num(); } break;
                    case Kind.Linked: a.Path = Ref() ?? a.Name; a.Color = Color(); a.ParentSkin = Ref(); a.ParentKey = Ref(); a.Follows = Yes(); Frames(); if (extra) { a.W = Num(); a.H = Num(); } break;
                    case Kind.Path: a.Closed = Yes(); a.Even = Yes(); n = Count(8); Vertices(a, n, Yes()); a.Lengths = Nums(n / 3); if (extra) Whole(); break;
                    case Kind.Point: a.Rot = Num(); a.X = Num(); a.Y = Num(); if (extra) Whole(); break;
                    case Kind.Clipping: a.End = In(D.Slots, "slot"); n = Count(8); Vertices(a, n, Yes()); if (extra) Whole(); break;
                    case Kind.Box: n = Count(8); Vertices(a, n, Yes()); if (extra) Whole(); break;
                }
                return a;
            }

            // ---- clips ----

            /// <summary>Between the keys stands how the one before goes on.</summary>
            Timeline Line(Of of, int index, string what, int[] fields, Func<double[]> value, bool counted = true)
            {
                int n = Count(4); Var(); var l = new Timeline { Of = of, Index = index, What = what, Fields = fields, T = new double[n], V = new double[n][], Ease = new byte[n], Curve = new double[n][] };
                for (int i = 0; i < n; i++) { l.T[i] = Num(); l.V[i] = value(); if (i > 0) Ease(l.Ease, l.Curve, i - 1, fields.Length); } Steady(l); return l;
            }
            void Ease(byte[] ease, double[][] curve, int i, int parts) { int c = Byte(); if (c > 2) throw Bad($"unknown curve {c} at byte {at}"); ease[i] = (byte)c; if (c == 2) curve[i] = Nums(4 * parts); }

            void ReadAnim(bool two, bool one, List<bool> loud)
            {
                var a = new Anim { Name = Text() ?? "" }; D.Anims.Add(a); Var(); void Add(Timeline l) { if (l.T.Length > 0) a.Lines.Add(l); }
                for (int k = Count(); k > 0; k--)
                {
                    int s = In(D.Slots, "slot");
                    for (int m = Count(); m > 0; m--)
                    {
                        int what = Byte(); if (what == 0) { int n = Count(5); var w = new Swap { Slot = s, T = new double[n], Key = new string[n] }; for (int i = 0; i < n; i++) { w.T[i] = Num(); w.Key[i] = Ref(); } if (n > 0) a.Swaps.Add(w); continue; }
                        if (what > 5) throw Bad($"unknown keys {what} of a slot at byte {at}"); var f = new[] { null, new[] { 0, 1, 2, 3 }, new[] { 0, 1, 2 }, new[] { 0, 1, 2, 3, 4, 5, 6 }, new[] { 0, 1, 2, 4, 5, 6 }, new[] { 3 } }[what]; Add(Line(Of.Slot, s, "color", f, () => Shades(f.Length)));
                    }
                }
                for (int k = Count(); k > 0; k--)
                {
                    int o = In(D.Bones, "bone");
                    for (int m = Count(); m > 0; m--)
                    {
                        int what = Byte(); if (what == 10) { int n = Count(5); var w = new Turned { Bone = o, T = new double[n], To = new Inherit[n] }; for (int i = 0; i < n; i++) { w.T[i] = Num(); w.To[i] = Choice<Inherit>(Byte()); } if (n > 0) a.Turns.Add(w); continue; }
                        if (what > 9) throw Bad($"unknown keys {what} of a bone at byte {at}"); Add(Line(Of.Bone, o, BoneLines[what], BoneFields[what], () => Nums(BoneFields[what].Length)));
                    }
                }
                int PullOf(Pull p) { int i = Var(); return D.Pulls.Exists(c => c.Kind == p && c.Index == i) ? i : throw Bad($"there is no constraint {i} (byte {at})"); }
                for (int k = Count(); k > 0; k--)
                {
                    int who = PullOf(Pull.Ik), n = Count(5); Var(); var l = new Timeline { Of = Of.Ik, Index = who, What = "ik", Fields = new[] { 0, 1, 2, 3, 4 }, T = new double[n], V = new double[n][], Ease = new byte[n], Curve = new double[n][] };
                    for (int i = 0; i < n; i++)
                    {
                        if (!two) { l.T[i] = Num(); double mix = Num(), soft = Num(); if (i > 0) Ease(l.Ease, l.Curve, i - 1, 2); int bend = (sbyte)Byte(); l.V[i] = new[] { mix, soft, bend > 0 ? 1 : -1, Yes() ? 1 : 0, Yes() ? 1 : 0 }; continue; }
                        int f = Byte(); l.T[i] = Num(); l.V[i] = new[] { If((f & 1) != 0, () => If((f & 2) != 0, Num, 1)), If((f & 4) != 0, Num), (f & 8) != 0 ? 1 : -1, (f & 16) != 0 ? 1 : 0, (f & 32) != 0 ? 1 : 0 };
                        if (i > 0 && (f & 64) != 0) l.Ease[i - 1] = 1; else if ((f & 128) != 0) { var c = Nums(8); if (i > 0) { l.Ease[i - 1] = 2; l.Curve[i - 1] = c; } }
                    }
                    Steady(l); Add(l);
                }
                for (int k = Count(); k > 0; k--) Add(Line(Of.Transform, PullOf(Pull.Transform), "transform", new[] { 0, 1, 2, 3, 4, 5 }, () => Nums(6)));
                for (int k = Count(); k > 0; k--) { int who = PullOf(Pull.Path); for (int m = Count(); m > 0; m--) { int what = Byte(); if (what > 2) throw Bad($"unknown keys {what} of a path at byte {at}"); Add(Line(Of.Path, who, what == 0 ? "position" : what == 1 ? "spacing" : "mix", what == 2 ? new[] { 2, 3, 4 } : new[] { what }, () => Nums(what == 2 ? 3 : 1))); } }
                if (two) for (int k = Count(); k > 0; k--) { D.Lost.Add((Physics, null)); Var(); for (int m = Count(); m > 0; m--) { int what = Byte(); if (what == 8) Nums(Count(4)); else Line(Of.Path, 0, null, new[] { 0 }, () => Nums(1)); } }
                for (int k = Count(); k > 0; k--)
                {
                    var skin = D.Skins[In(D.Skins, "skin")];
                    for (int m = Count(); m > 0; m--)
                    {
                        int slot = In(D.Slots, "slot");
                        for (int q = Count(); q > 0; q--)
                        {
                            string key = Ref(); int what = one ? Byte() : 0, n = Count(5); if (what > 1) throw Bad($"unknown keys {what} of an attachment at byte {at}"); if (what == 1) { D.Lost.Add((Sequences, key)); for (; n > 0; n--) { Num(); Whole(); Num(); } continue; }
                            var on = skin.Find(slot, key); Var(); var d = new Deform { Slot = slot, On = on, T = new double[n], Moves = new double[n][], Curve = new double[n][], Ease = new byte[n] }; int size = on?.At?.Length ?? 0;
                            for (int i = 0; i < n; i++)
                            {
                                d.T[i] = Num(); if (i > 0) Ease(d.Ease, d.Curve, i - 1, 1);
                                int c = Count(4); if (c == 0) continue; int from = Var(); var v = Nums(c); if (from < 0 || from + (long)c > size) { if (on == null) continue; throw Bad($"clip {a.Name} moves more of {key} than it has"); } d.Moves[i] = new double[size]; v.CopyTo(d.Moves[i], from);
                            }
                            if (n > 0) a.Deforms.Add(d);
                        }
                    }
                }
                int turns = Count(5); a.OrderT = new double[turns]; for (int i = 0; i < turns; i++) { a.OrderT[i] = Num(); a.Orders.Add(D.Reorder(Enumerable.Range(0, Count(2)).Select(_ => (In(D.Slots, "slot"), Var())).ToArray(), a.Name)); }
                for (int n = Count(10); n > 0; n--)
                {
                    double t = Num(); int i = In(D.Events, "event"); var e = new Said { T = t, Name = D.Events[i].Name, Whole = Signed(), Number = Num(), Text = D.Events[i].Text }; if (two) e.Text = Text() ?? e.Text; else if (Yes()) e.Text = Text(); if (loud[i]) { Num(); Num(); } a.Events.Add(e);
                }
            }
        }
    }
}
