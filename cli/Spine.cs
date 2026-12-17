// Spine to woora. What the figure is drawn with becomes layers with written meshes, every bone a bone, and the motion of constraints is written into the clips.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Woora.Cli
{
    static partial class Spine
    {
        public static Converted Convert(string file)
        {
            Data d; if (file.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) d = new Reader().Read(File.ReadAllText(file)); else d = new Bytes(File.ReadAllBytes(file)).Read();
            var parts = d.Skins.SelectMany(s => s.Attachments).Where(a => a.Kind == Kind.Region || a.Kind == Kind.Mesh || a.Kind == Kind.Linked).ToList();
            return new Maker(d, Pack.Find(file, d.Images, parts.Select(a => a.Region).Distinct().ToList())).Make();
        }

        /// <summary>One layer to be: an attachment with its colour worked into the picture. Light and Dark are the colours that the picture has at rest, Alpha the one that a full layer stands for.</summary>
        internal sealed class Look { public string Layer; public double[] Light, Dark; public double Alpha; public bool Hidden, Bright; }
        internal sealed class Part
        {
            public Attachment A; public Slot Slot; public int Cutter = -1; public bool Cut; // Cut: a vertex had more than four bones
            public readonly List<Look> Looks = new List<Look>(); public HashSet<Anim> BrightIn = new HashSet<Anim>();
            public double[] Rest; public int[] Ix; public double[] W;       // in the canvas; four bones for each vertex
            public bool Mask, Open; public string Opened; public double[] Wide; // Mask: cuts other layers. Opened: the shape that opens it so wide that nothing is cut, which a mask needs that does not always cut. Open: it is so at rest, and the shape closes it
        }

        internal sealed partial class Maker
        {
            readonly Data d; readonly Pack pack; readonly Converted c = new Converted(); readonly Pose rest; readonly List<Part> parts = new List<Part>();
            double left, top; Place[] at, back; string[] outer, inner; double[] reach; bool[] free; readonly Dictionary<Anim, (Moments m, double length, bool loop)> times = new Dictionary<Anim, (Moments, double, bool)>(); Map tracks;
            const double Px = 0.05;                                         // how far keys may stray from the source, in pixels at the farthest vertex of a bone
            static readonly Place Flip = new Place(1, 0, 0, -1);

            public Maker(Data d, Pack pack) { this.d = d; this.pack = pack; rest = new Pose(d, null, 0.01); rest.Set(null, 0); }

            Place Canvas(Place p) => new Place(p.A, p.B, -p.C, -p.D, p.X - left, top - p.Y);
            double[] Canvas(double[] p) { var r = new double[p.Length]; for (int i = 0; i < p.Length; i += 2) { r[i] = p[i] - left; r[i + 1] = top - p[i + 1]; } return r; }
            static float[] Floats(IEnumerable<double> v) => v.Select(x => (float)x).ToArray();
            static string Label(Attachment a) => a.Skin == "default" ? a.Key : $"{a.Key} ({a.Skin})";

            public Converted Make()
            {
                foreach (var (what, who) in d.Lost) c.Lose(what, who); FindParts(); if (parts.Count == 0) throw new Fail(pack.File == null ? "no pictures were found for this figure. Put the .atlas and its .png files beside it" : "this figure shows nothing: it has no pictures");
                foreach (var a in d.Anims) if (!(a.Length <= 3600)) throw Bad($"the clip \"{a.Name}\" is longer than an hour");
                foreach (var a in d.Anims) { double length = a.Length < 1e-4 ? 1 : Math.Round(a.Length, 6); times[a] = (new Moments(a, length, 120), length, Loops(a)); }
                Frame(); Bones(); Masks(); Layers(); Skins(); Places(); foreach (var a in d.Anims) Clip(a);
                var held = d.Pulls.Where(p => p.Bones.Length > 0).Select(p => p.Name).Distinct().ToList(); foreach (var n in held) c.Lose("what reaches for a target, follows a path or copies another bone does so in the clips only: the motion is written into them, and in a game it no longer answers when the target moves", n);
                c.Compare = Compare; return c;
            }

            // ---- pictures ----

            void FindParts()
            {
                var kinds = new HashSet<Kind> { Kind.Region, Kind.Mesh, Kind.Linked };
                if (d.Before(4, 0)) foreach (var page in pack.Regions.Values.Select(r => r.Page).Distinct().Where(p => !p.Multiplied && File.Exists(p.File))) { page.Picture = Png.Read(page.File); if (SeemsMultiplied(page.Picture)) { page.Multiplied = true; c.Lose("the colours of the atlas look as if they were multiplied by their alpha, so that was undone. If parts come out too bright, export the atlas without it", Path.GetFileName(page.File)); } }
                for (int s = 0; s < d.Slots.Count; s++)
                    foreach (var a in d.Skins.SelectMany(k => k.Attachments.Where(a => a.Slot == s).OrderBy(a => a.Key, StringComparer.Ordinal)))
                    {
                        if (a.Kind == Kind.Clipping && a.Count >= 3) { parts.Add(new Part { A = a, Slot = d.Slots[s], Mask = true }); continue; } if (!kinds.Contains(a.Kind)) continue;
                        if (a.Frames != null) c.Lose(Sequences, Label(a)); var r = pack.Get(a.Region); if (r == null) { c.Lose(pack.File == null ? "no atlas and no picture was found for" : $"pictures that are missing in {Path.GetFileName(pack.File)}, so these parts are left out", a.Region); continue; }
                        bool whole = false;
                        if (a.Kind == Kind.Region)
                        {
                            // what was cut off around the picture is left out of the square too
                            double fx = a.W / Math.Max(1, r.FullW), fy = a.H / Math.Max(1, r.FullH), x0 = -a.W / 2 + r.Left * fx, y0 = a.H / 2 - r.Top * fy, x1 = x0 + r.W * fx, y1 = y0 - r.H * fy; var turn = Place.Turn(a.Rot); turn.X = a.X; turn.Y = a.Y; var v = new List<double>();
                            foreach (var (x, y) in new[] { (x0, y0), (x1, y0), (x1, y1), (x0, y1) }) { turn.At(x * a.Sx, y * a.Sy, out double px, out double py); v.Add(px); v.Add(py); }
                            Spread(a, v.ToArray(), 4); a.Uv = new double[] { 0, 0, r.W, 0, r.W, r.H, 0, r.H }; a.Tris = new[] { 0, 1, 2, 0, 2, 3 };
                        }
                        else
                        {
                            if (a.Tris.Length == 0) continue; var uv = new double[a.Uv.Length]; for (int i = 0; i < uv.Length; i += 2) { uv[i] = a.Uv[i] * r.FullW - r.Left; uv[i + 1] = a.Uv[i + 1] * r.FullH - r.Top; whole |= uv[i] < -0.01 || uv[i] > r.W + 0.01 || uv[i + 1] < -0.01 || uv[i + 1] > r.H + 0.01; }
                            if (whole) for (int i = 0; i < uv.Length; i += 2) { uv[i] += r.Left; uv[i + 1] += r.Top; } a.Uv = uv;
                        }
                        parts.Add(new Part { A = a, Slot = d.Slots[s] }); cuts[a] = (r, whole);
                    }
                var scale = cuts.Values.Select(v => v.region.Page.Scale).Where(v => v < 0.999).ToList(); if (scale.Count > 0) c.Lose($"the atlas holds the pictures at {scale.Min() * 100:0.#}% of their size, so they are less sharp than the originals");
            }
            readonly Dictionary<Attachment, (Region region, bool whole)> cuts = new Dictionary<Attachment, (Region, bool)>(); readonly Dictionary<(string, bool), Picture> raw = new Dictionary<(string, bool), Picture>(); readonly Dictionary<string, string> files = new Dictionary<string, string>();
            /// <summary>Straight colours are often brighter than their alpha where a picture is half transparent, multiplied ones never are.</summary>
            static bool SeemsMultiplied(Picture p)
            {
                int half = 0; long light = 0, full = 0; for (int i = 0; i < p.Px.Length; i += 4) { int a = p.Px[i + 3], m = Math.Max(p.Px[i], Math.Max(p.Px[i + 1], p.Px[i + 2])); if (a > 8 && a < 240) { half++; if (m > a + 1) return false; } else if (a >= 240) { light += m; full++; } } return half > 200 && full > 0 && light / full > 70;
            }
            /// <summary>The picture of a look, with its colours: texture x (light - dark) + dark.</summary>
            string PictureOf(Part p, Look k)
            {
                var (r, whole) = cuts[p.A]; if (!raw.TryGetValue((r.Name, whole), out var q)) raw[(r.Name, whole)] = q = Cut(r, whole); int B(double v) => (int)Math.Round(Math.Min(1, Math.Max(0, v)) * 255); bool rest = !k.Bright; double alpha = rest ? k.Alpha : 1;
                string key = $"{r.Name}|{whole}|{string.Join(",", k.Light.Concat(k.Dark).Append(alpha).Select(B))}"; if (files.TryGetValue(key, out var f)) return f;
                if (k.Light.Any(v => B(v) < 255) || k.Dark.Any(v => B(v) > 0) || B(alpha) < 255)
                {
                    var o = new Picture(q.W, q.H); for (int i = 0; i < q.Px.Length; i++) o.Px[i] = i % 4 == 3 ? (byte)Math.Round(q.Px[i] * alpha) : (byte)B(q.Px[i] / 255.0 * (k.Light[i % 4] - k.Dark[i % 4]) + k.Dark[i % 4]); q = o;
                }
                return files[key] = c.Picture(r.Name, q);
            }

            /// <summary>Whether a clip ends as it begins, so that it can go round. A seam of a pixel or so in a whole figure is the animator's own, and stays.</summary>
            bool Loops(Anim a)
            {
                if (a.Length < 1e-4) return true; if (seam < 0) { var v = parts.Where(p => !p.Mask && rest.Shown[p.A.Slot] == p.A.Key).Select(p => rest.Points(p.A)).ToList(); double Wide(int axis) { var all = v.SelectMany(q => q.Where((x, i) => i % 2 == axis)).DefaultIfEmpty(0); return all.Max() - all.Min(); } seam = Math.Max(0.1, 0.004 * Math.Min(Wide(0), Wide(1))); }
                var p = new Pose(d); p.Set(a, 0); var q = new Pose(d); q.Set(a, a.Length); if (!(p.Order ?? Enumerable.Range(0, d.Slots.Count)).SequenceEqual(q.Order ?? Enumerable.Range(0, d.Slots.Count))) return false;
                foreach (var k in parts)
                {
                    int s = k.A.Slot; double[] See(Pose z) => z.Shown[s] == k.A.Key && Shade(k.A, z.Color[s])[3] > Shown ? z.Color[s] : null; var x = See(p); var y = See(q); if (x == null && y == null || (x == null || y == null) && k.Slot.Blend % 2 == 1) continue; // a glow may begin or end there
                    if (x == null || y == null || x.Zip(y, (g, h) => Math.Abs(g - h)).Max() > 0.01 || p.Points(k.A).Zip(q.Points(k.A), (g, h) => Math.Abs(g - h)).Max() > seam) return false;
                }
                return true;
            }
            double seam = -1;

            // ---- the canvas ----

            /// <summary>What a slot's colour and the attachment's make together: light r, g, b, alpha, dark r, g, b.</summary>
            static double[] Shade(Attachment a, double[] slot) => new[] { slot[0] * a.Color[0], slot[1] * a.Color[1], slot[2] * a.Color[2], slot[3] * a.Color[3], slot[4], slot[5], slot[6] };

            void Frame()
            {
                double[] Box() => new[] { double.MaxValue, double.MaxValue, double.MinValue, double.MinValue }; void Add(double[] b, Pose p)
                {
                    foreach (var q in parts) if (!q.Mask && p.Shown[q.A.Slot] == q.A.Key && p.Color[q.A.Slot][3] * q.A.Color[3] > 0.004) { var v = p.Points(q.A); for (int i = 0; i < v.Length; i += 2) { b[0] = Math.Min(b[0], v[i]); b[1] = Math.Min(b[1], v[i + 1]); b[2] = Math.Max(b[2], v[i]); b[3] = Math.Max(b[3], v[i + 1]); } }
                }
                var s = Box(); Add(s, rest); if (s[0] > s[2]) s = d.W > 0 && d.H > 0 ? new[] { d.X, d.Y, d.X + d.W, d.Y + d.H } : new[] { rest.World.Min(w => w.X) - 50, rest.World.Min(w => w.Y) - 50, rest.World.Max(w => w.X) + 50, rest.World.Max(w => w.Y) + 50 };
                var all = (double[])s.Clone(); var pose = new Pose(d); foreach (var a in d.Anims) { double length = times[a].length; int n = Math.Max(1, (int)Math.Ceiling(length * 30)); for (int i = 0; i <= n; i++) { pose.Set(a, length * i / n); Add(all, pose); } }
                double w = Math.Max(1, s[2] - s[0]), h = Math.Max(1, s[3] - s[1]); var most = new[] { s[0] - w, s[1] - h, s[2] + w, s[3] + h }; bool cut = false; for (int i = 0; i < 4; i++) { double v = i < 2 ? Math.Max(all[i], most[i]) : Math.Min(all[i], most[i]); cut |= Math.Abs(v - all[i]) > 1; all[i] = v; }
                if (cut) c.Lose("the canvas ends at three times the size of the setup pose, and some clips go past it. Nothing is cut off in a game, only in pictures of the canvas");
                left = Math.Floor(all[0]) - 2; top = Math.Ceiling(all[3]) + 2; c.W = (int)Math.Min(30000, Math.Ceiling(all[2]) + 2 - left); c.H = (int)Math.Min(30000, top - Math.Floor(all[1]) + 2);
            }

            // ---- bones ----

            void Bones()
            {
                int n = d.Bones.Count; at = rest.World.Select(Canvas).ToArray(); for (int i = 0; i < n; i++) if (Math.Abs(at[i].Det) < 1e-8) at[i] = new Place(0.01, 0, 0, -0.01, at[i].X, at[i].Y); back = at.Select(p => p.Inverse()).ToArray();
                // how far from its pivot a bone moves something
                reach = Enumerable.Repeat(20.0, n).ToArray(); void Far(int b, double x, double y) { for (; b >= 0; b = d.Bones[b].Parent) reach[b] = Math.Max(reach[b], Math.Sqrt(Sq(at[b].X - x) + Sq(at[b].Y - y))); }
                foreach (var p in parts) { p.Rest = Canvas(rest.Points(p.A, false)); Weigh(p); for (int i = 0; i < p.A.Count; i++) for (int k = 4 * i; k < 4 * i + 4; k++) if (p.W[k] > 0.01) Far(p.Ix[k], p.Rest[2 * i], p.Rest[2 * i + 1]); }
                for (int i = 0; i < n; i++) if (d.Bones[i].Parent >= 0) Far(d.Bones[i].Parent, at[i].X, at[i].Y);
                free = d.Bones.Select((b, i) => b.Inherit == Inherit.Normal && !d.Pulls.Any(p => p.Bones.Contains(i)) && !d.Anims.Any(a => a.Turns.Any(t => t.Bone == i))).ToArray(); moves = new Dictionary<(Anim, int), Move>();
                foreach (var a in d.Anims) Motion(a); outer = new string[n]; inner = new string[n];
                for (int i = 0; i < n; i++)
                {
                    var b = d.Bones[i]; outer[i] = inner[i] = c.Name(b.Name); var place = new[] { (float)at[i].X, (float)at[i].Y }; var m = new Map(); if (b.Parent >= 0) m.Put("parent", inner[b.Parent]); m.Put("at", place); if (b.Length * at[i].WideX > 1) m.Put("tip", new[] { (float)(at[i].X + at[i].A * b.Length), (float)(at[i].Y + at[i].C * b.Length) }); c.Bones.Put(outer[i], m);
                    if (d.Anims.Any(a => moves[(a, i)].Parts.Two)) { inner[i] = c.Name(b.Name + " slant"); c.Bones.Put(inner[i], new Map().Put("parent", outer[i]).Put("at", place)); }
                }
            }

            /// <summary>The four bones that carry a vertex most.</summary>
            void Weigh(Part p)
            {
                var a = p.A; p.Ix = new int[4 * a.Count]; p.W = new double[4 * a.Count]; double worst = 0;
                for (int i = 0; i < a.Count; i++)
                {
                    var w = new Dictionary<int, double>(); for (int k = a.From[i]; k < a.From[i + 1]; k++) { int b = a.On[k] < 0 ? d.Slots[a.Slot].Bone : a.On[k]; w.TryGetValue(b, out double o); w[b] = o + a.Share[k]; }
                    var best = w.Where(q => q.Value > 0).OrderByDescending(q => q.Value).ThenBy(q => q.Key).Take(4).ToArray(); double sum = best.Sum(q => q.Value), all = w.Values.Where(v => v > 0).Sum(); if (sum <= 0) { best = new[] { new KeyValuePair<int, double>(d.Slots[a.Slot].Bone, 1) }; all = sum = 1; }
                    worst = Math.Max(worst, 1 - sum / all); for (int k = 0; k < best.Length; k++) { p.Ix[4 * i + k] = best[k].Key; p.W[4 * i + k] = best[k].Value / sum; }
                }
                p.Cut = worst > 0; if (worst > 0.02) c.Lose("vertices on more than four bones keep the four that carry them most. The clips make up for it with shapes, but not where a game moves the bones", Label(a));
            }

            sealed class Move { public Parts Parts; public double[] X, Y; public Place[] Rel; public double Tol; }
            Dictionary<(Anim, int), Move> moves;

            /// <summary>Where every bone goes in a clip, seen from its parent in the picture.</summary>
            void Motion(Anim a)
            {
                var m = times[a].m; int n = d.Bones.Count; var pose = new Pose(d); Refine(m, t => { pose.Set(a, t.T, t.Before); return pose.World.Select(Canvas).ToArray(); }); var rel = new Place[n][]; var x = new double[n][]; var y = new double[n][]; var wide = new double[n]; for (int b = 0; b < n; b++) { rel[b] = new Place[m.Count]; x[b] = new double[m.Count]; y[b] = new double[m.Count]; }
                for (int k = 0; k < m.Count; k++)
                {
                    pose.Set(a, m.T[k], m.Before[k]);
                    for (int b = 0; b < n; b++)
                    {
                        int p = d.Bones[b].Parent; var w = Canvas(pose.World[b]); wide[b] = Math.Max(wide[b], Math.Max((w * back[b]).WideX, (w * back[b]).WideY)); Place frame = p < 0 ? Flip : at[p];
                        if (p < 0) { x[b][k] = w.X - at[b].X; y[b][k] = w.Y - at[b].Y; rel[b][k] = (w * back[b]).Linear; continue; }
                        var o = pose.Own[b]; var f = rest.Own[b]; frame.Linear.At(o[0] - f[0], o[1] - f[1], out x[b][k], out y[b][k]);
                        if (free[b]) rel[b][k] = frame.Linear * Shape(o) * back[b].Linear;
                        else { var parent = (Canvas(pose.World[p]) * back[p]).Linear; double size = Math.Max(parent.WideX, parent.WideY); rel[b][k] = Math.Abs(parent.Det) > 1e-7 * size * size && size > 1e-5 ? parent.Inverse() * (w * back[b]).Linear : k > 0 ? rel[b][k - 1] : new Place(1, 0, 0, 1); }
                    }
                }
                for (int b = 0; b < n; b++) { double tol = Px / (reach[b] * Math.Max(1, wide[b])); moves[(a, b)] = new Move { Parts = Split(rel[b], Slant(b, out _), tol, m.Before), X = x[b], Y = y[b], Rel = rel[b], Tol = tol }; }
            }
            /// <summary>More moments where things go too fast for straight lines between those there are.</summary>
            void Refine(Moments m, Func<(double T, bool Before), Place[]> see)
            {
                var known = new Dictionary<(double, bool), Place[]>(); Place[] See((double, bool) t) { if (!known.TryGetValue(t, out var p)) known[t] = p = see(t); return p; } HashSet<double> look = null;
                for (int round = 0; round < 5; round++)
                {
                    var add = new HashSet<int>(); var next = new HashSet<double>();
                    for (int i = 0; i + 1 < m.Count; i++)
                    {
                        double mid = (m.T[i] + m.T[i + 1]) / 2; if (m.T[i + 1] - m.T[i] < 4e-4 || look != null && !look.Contains(m.T[i]) && !look.Contains(m.T[i + 1])) continue; var p = See((m.T[i], false)); var q = See((m.T[i + 1], m.Before[i + 1])); var r = See((mid, false));
                        for (int b = 0; b < r.Length; b++) { double F(double x, double y, double z) => Math.Abs((x + y) / 2 - z); double far = reach[b] * Math.Max(back[b].WideX, back[b].WideY); if (F(p[b].X, q[b].X, r[b].X) + F(p[b].Y, q[b].Y, r[b].Y) + far * (F(p[b].A, q[b].A, r[b].A) + F(p[b].B, q[b].B, r[b].B) + F(p[b].C, q[b].C, r[b].C) + F(p[b].D, q[b].D, r[b].D)) > 0.3) { add.Add(i); next.Add(mid); break; } }
                    }
                    if (add.Count == 0) return; m.Add(add); look = next;
                }
            }
            static Place Shape(double[] o) => Pose.Shape(o);
            /// <summary>How far the own axes of a bone are turned from those of the picture, within 45 degrees. swapped: its x axis is then up or down.</summary>
            double Slant(int b, out bool swapped) { double v = Math.Atan2(at[b].C, at[b].A) / Rad, q = Math.Round(v / 90); swapped = ((int)q & 1) != 0; return v - 90 * q; }

            void BoneTracks(Anim a, int b)
            {
                var (m, length, loop) = times[a]; var v = moves[(a, b)]; var r = v.Parts; double deg = Math.Max(1e-4, v.Tol / Rad); int p = d.Bones[b].Parent; var frame = p < 0 ? Flip : at[p]; List<Key> rot = null, sx = null, sy = null, side = null;
                void Put(string channel, List<Key> k, double near, double still) { var w = Track.Write(k, length, loop, near, still); if (w != null) tracks.Put(channel, w); }
                Timeline Line(int field, out int part) { var l = a.Lines.Where(q => q.Of == Of.Bone && q.Index == b && q.Fields.Contains(field)).ToList(); part = l.Count == 1 ? Array.IndexOf(l[0].Fields, field) : -1; return l.Count == 1 ? l[0] : null; }
                bool Many(int field) => a.Lines.Count(q => q.Of == Of.Bone && q.Index == b && q.Fields.Contains(field)) > 1; double[] Gain(Timeline l, int part, double g) { var o = new double[l.Fields.Length]; o[part] = g; return o; }

                // the source's own keys for turn and scale
                if (free[b] && !Many(0) && !Many(3) && !Many(4))
                {
                    double own = r.Two ? Slant(b, out _) : 0; Slant(b, out bool swapped); double sign = frame.Det > 0 ? 1 : -1; var turn = Line(0, out int i); double plus = own; if (turn != null) { double begin = (turn.T[0] > 0 ? 0 : turn.V[0][i]) * sign + own; plus = own + Near(begin, own, 360) - begin; }
                    var one = new List<Key> { new Key(0, 0) }; rot = turn == null ? new List<Key> { new Key(0, plus) } : Track.Exact(turn, Gain(turn, i, sign), plus, plus); var wide = Line(swapped ? 4 : 3, out int ix); var tall = Line(swapped ? 3 : 4, out int iy); sx = wide == null ? one : Track.Exact(wide, Gain(wide, ix, 1), -1, 0); sy = tall == null ? one : Track.Exact(tall, Gain(tall, iy, 1), -1, 0);
                    if (rot != null && sx != null && sy != null) for (int k = 0; k < m.Count; k++)
                    {
                        double K(List<Key> l) => Track.Value(l, m.T[k], m.Before[k]); var got = Place.Turn(K(rot)) * new Place(1 + K(sx), 0, 0, 1 + K(sy)) * Place.Turn(-own); var want = v.Rel[k];
                        if (Math.Max(Math.Abs(got.A - want.A), Math.Max(Math.Abs(got.B - want.B), Math.Max(Math.Abs(got.C - want.C), Math.Abs(got.D - want.D)))) > v.Tol) { rot = null; break; }
                    }
                    if (rot == null || sx == null || sy == null) rot = sx = sy = null; else if (r.Two) side = new List<Key> { new Key(0, -own) };
                }
                if (rot == null) { rot = Track.Sampled(m, r.Rot, deg); sx = Track.Sampled(m, r.Sx.Select(q => q - 1).ToArray(), v.Tol); sy = Track.Sampled(m, r.Sy.Select(q => q - 1).ToArray(), v.Tol); if (r.Two) side = Track.Sampled(m, r.Inner, deg); }
                Put(outer[b] + ".rot", rot, 2 * deg, deg / 2); if (side != null) Put(inner[b] + ".rot", side, 2 * deg, deg / 2); Put(outer[b] + ".sx", sx, 2 * v.Tol, v.Tol / 2); Put(outer[b] + ".sy", sy, 2 * v.Tol, v.Tol / 2);

                // and for the place
                for (int axis = 0; axis < 2; axis++)
                {
                    var want = axis == 0 ? v.X : v.Y; double gx = axis == 0 ? frame.A : frame.C, gy = axis == 0 ? frame.B : frame.D; List<Key> k = null; var lx = Line(1, out int ix); var ly = Line(2, out int iy); double Size(Timeline l, int part, double g) => l == null ? 0 : Math.Abs(g) * l.V.Max(q => Math.Abs(q[part]));
                    if (free[b] && !Many(1) && !Many(2))
                    {
                        bool useX = Size(lx, ix, gx) > 2e-3, useY = Size(ly, iy, gy) > 2e-3; if (useX && useY && lx == ly) { var g = new double[2]; g[ix] = gx; g[iy] = gy; k = Track.Exact(lx, g, 0, 0); } else if (useX && !useY) k = Track.Exact(lx, Gain(lx, ix, gx), 0, 0); else if (useY && !useX) k = Track.Exact(ly, Gain(ly, iy, gy), 0, 0);
                        if (k != null) for (int i = 0; i < m.Count; i++) if (Math.Abs(Track.Value(k, m.T[i], m.Before[i]) - want[i]) > Px) { k = null; break; }
                    }
                    Put(outer[b] + (axis == 0 ? ".x" : ".y"), k ?? Track.Sampled(m, want, Px), 2 * Px, 1e-3);
                }
            }
        }
    }
}
