// Works out where everything of a Spine figure is at a moment of a clip: bones, constraints, slots and vertices. The converter writes what it finds here, and compares the finished rig with it.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Woora.Cli
{
    static partial class Spine
    {
        /// <summary>x' = A x + B y + X, y' = C x + D y + Y</summary>
        internal struct Place
        {
            public double A, B, C, D, X, Y; public Place(double a, double b, double c, double d, double x = 0, double y = 0) { A = a; B = b; C = c; D = d; X = x; Y = y; }
            public double Det => A * D - B * C;
            public void At(double x, double y, out double ox, out double oy) { ox = A * x + B * y + X; oy = C * x + D * y + Y; }
            public static Place operator *(Place p, Place q) => new Place(p.A * q.A + p.B * q.C, p.A * q.B + p.B * q.D, p.C * q.A + p.D * q.C, p.C * q.B + p.D * q.D, p.A * q.X + p.B * q.Y + p.X, p.C * q.X + p.D * q.Y + p.Y);
            public Place Inverse() { double n = 1 / Det; return new Place(D * n, -B * n, -C * n, A * n, (B * Y - D * X) * n, (C * X - A * Y) * n); }
            public Place Linear => new Place(A, B, C, D);
            public double WideX => Math.Sqrt(A * A + C * C); public double WideY => Math.Sqrt(B * B + D * D);
            public static Place Turn(double degrees) { double r = degrees * Rad, s = Math.Sin(r), c = Math.Cos(r); return new Place(c, -s, s, c); }
        }
        const double Rad = Math.PI / 180;
        static double Half(double degrees) => degrees - 360 * Math.Round(degrees / 360); // into -180 to 180

        internal sealed class Pose
        {
            readonly Data d; readonly HashSet<string> worn; readonly bool[] bones, pulls; readonly double smallest;
            /// <summary>Each bone by itself, inside its parent, after the constraints: x, y, rotation, scale x and y, shear x and y.</summary>
            public readonly double[][] Own; public readonly Place[] World; public readonly double[][] Color; public readonly string[] Shown; public int[] Order; readonly Inherit[] inherit; readonly double[][] values;
            Anim anim; double time; bool before;

            /// <summary>worn: the skins that count besides the default one, or null for all of them at once. smallest: what stands in for a scale of 0.</summary>
            public Pose(Data d, IEnumerable<string> worn = null, double smallest = 0)
            {
                this.d = d; this.smallest = smallest; this.worn = worn == null ? null : new HashSet<string>(worn.Append("default")); int n = d.Bones.Count; Own = new double[n][]; for (int i = 0; i < n; i++) Own[i] = new double[7]; World = new Place[n]; inherit = new Inherit[n]; Color = d.Slots.Select(s => new double[7]).ToArray(); Shown = new string[d.Slots.Count]; values = d.Pulls.Select(p => new double[p.Values.Length]).ToArray();
                var on = d.Skins.Where(s => this.worn == null || this.worn.Contains(s.Name)).ToList(); bones = new bool[n]; for (int i = 0; i < n; i++) bones[i] = !d.Bones[i].Skin || on.Any(s => s.Bones.Contains(i));
                for (int i = 0; i < n; i++) if (bones[i]) for (int p = d.Bones[i].Parent; p >= 0 && !bones[p]; p = d.Bones[p].Parent) bones[p] = true;
                pulls = d.Pulls.Select(p => (!p.Skin || on.Any(s => s.Pulls.Contains((p.Kind, p.Name)))) && (p.Kind == Pull.Path ? bones[d.Slots[p.Target].Bone] : bones[p.Target])).ToArray();
            }
            public bool Acts(int pull) => pulls[pull];

            /// <summary>What a slot shows for a name: from the skins that are worn, then from the default one.</summary>
            public Attachment Find(int slot, string key)
            {
                if (key == null) return null; Attachment plain = null;
                foreach (var s in d.Skins) { if (worn != null && !worn.Contains(s.Name)) continue; var a = s.Find(slot, key); if (a == null) continue; if (s.Name != "default") return a; plain = a; } return plain;
            }

            /// <summary>clip null: the setup pose. before: just before that time, where what is keyed to jump there has not jumped yet.</summary>
            public void Set(Anim clip, double t, bool before = false)
            {
                anim = clip; time = t; this.before = before;
                for (int i = 0; i < Own.Length; i++) { var b = d.Bones[i]; var o = Own[i]; o[0] = b.X; o[1] = b.Y; o[2] = b.Rot; o[3] = b.Sx; o[4] = b.Sy; o[5] = b.Kx; o[6] = b.Ky; inherit[i] = b.Inherit; }
                for (int i = 0; i < Color.Length; i++) { d.Slots[i].Color.CopyTo(Color[i], 0); Shown[i] = d.Slots[i].Attachment; } for (int i = 0; i < values.Length; i++) d.Pulls[i].Values.CopyTo(values[i], 0); Order = null;
                if (clip != null)
                {
                    foreach (var l in clip.Lines)
                        for (int p = 0; p < l.Fields.Length; p++)
                        {
                            double v = l.Value(p, t, before); if (double.IsNaN(v)) break; int f = l.Fields[p]; if (l.Of == Of.Slot) { Color[l.Index][f] = v; continue; }
                            if (l.Of == Of.Bone) { var b = d.Bones[l.Index]; var o = Own[l.Index]; if (f == 0) o[2] = b.Rot + v; else if (f == 1) o[0] = b.X + v; else if (f == 2) o[1] = b.Y + v; else if (f == 3) o[3] = b.Sx * v; else if (f == 4) o[4] = b.Sy * v; else if (f == 5) o[5] = b.Kx + v; else o[6] = b.Ky + v; continue; }
                            var kind = l.Of == Of.Ik ? Pull.Ik : l.Of == Of.Transform ? Pull.Transform : Pull.Path;
                            int k = d.Pulls.FindIndex(c => c.Kind == kind && c.Index == l.Index); if (d.Pulls[k].Off == null || !d.Pulls[k].Off[f]) values[k][f] = v;
                        }
                    foreach (var s in clip.Swaps) { int i = Timeline.At(s.T, t, before); if (i >= 0) Shown[s.Slot] = s.Key[i]; } foreach (var s in clip.Turns) { int i = Timeline.At(s.T, t, before); if (i >= 0) inherit[s.Bone] = s.To[i]; }
                    int at = Timeline.At(clip.OrderT, t, before); if (at >= 0 && clip.Orders[at].Length > 0) Order = clip.Orders[at];
                }
                if (smallest > 0) foreach (var o in Own) for (int k = 3; k < 5; k++) if (Math.Abs(o[k]) < smallest) o[k] = o[k] < 0 ? -smallest : smallest;
                Follow(-1); for (int i = 0; i < values.Length; i++) if (pulls[i]) { var c = d.Pulls[i]; if (c.Kind == Pull.Ik) Reach(c, values[i]); else if (c.Kind == Pull.Transform) Copy(c, values[i]); else Lie(c, values[i]); }
            }

            // ---- bones ----

            internal static Place Shape(double[] o) { double x = (o[2] + o[5]) * Rad, y = (o[2] + 90 + o[6]) * Rad; return new Place(o[3] * Math.Cos(x), o[4] * Math.Cos(y), o[3] * Math.Sin(x), o[4] * Math.Sin(y)); }
            /// <summary>What a bone sees of its parent, apart from the place. Those without scale lose it along the bone, so they need the bone's turn too.</summary>
            Place Frame(int i, double turn)
            {
                int p = d.Bones[i].Parent; if (p < 0 || inherit[i] == Inherit.OnlyTranslation) return new Place(1, 0, 0, 1); var w = World[p].Linear; if (inherit[i] == Inherit.Normal) return w;
                if (inherit[i] == Inherit.NoRotationOrReflection)
                {
                    double wide = w.WideX, tall, at; if (wide > 1e-6) { tall = Math.Abs(w.Det) / wide; at = Math.Atan2(w.C, w.A) / Rad; } else { wide = 0; tall = w.WideY; at = Math.Atan2(w.D, w.B) / Rad - 90; }
                    return Place.Turn(at) * new Place(wide, 0, 0, tall) * Place.Turn(-at);
                }
                var r = Place.Turn(turn); double x = w.A * r.A + w.B * r.C, y = w.C * r.A + w.D * r.C, n = Math.Sqrt(x * x + y * y); if (n > 1e-9) { x /= n; y /= n; } else { x = 1; y = 0; }
                double flip = w.Det < 0 && inherit[i] == Inherit.NoScale ? -1 : 1; return new Place(x, -y * flip, y, x * flip) * Place.Turn(-turn);
            }
            void Work(int i)
            {
                var o = Own[i]; var w = Frame(i, o[2]) * Shape(o); int p = d.Bones[i].Parent; if (p < 0) { w.X = o[0]; w.Y = o[1]; } else World[p].At(o[0], o[1], out w.X, out w.Y); World[i] = w;
            }
            /// <summary>Everything below a bone, or everything for -1, goes where it belongs.</summary>
            void Follow(int from, bool itself = false)
            {
                var moved = new bool[World.Length]; if (from >= 0) { moved[from] = true; if (itself) Work(from); }
                for (int i = Math.Max(0, from + (from < 0 ? 0 : 1)); i < moved.Length; i++) if (from < 0 || d.Bones[i].Parent >= 0 && moved[d.Bones[i].Parent]) { moved[i] = true; Work(i); }
            }
            /// <summary>A constraint has put a bone somewhere: what its own values are then.</summary>
            void Settle(int i)
            {
                int p = d.Bones[i].Parent; var w = World[i]; var o = Own[i]; if (p < 0) { o[0] = w.X; o[1] = w.Y; } else if (Math.Abs(World[p].Det) > 1e-12) World[p].Inverse().At(w.X, w.Y, out o[0], out o[1]);
                Place f; if (inherit[i] == Inherit.NoScale || inherit[i] == Inherit.NoScaleOrReflection) { var q = World[p].Linear; if (Math.Abs(q.Det) < 1e-12) return; var x = q.Inverse() * w.Linear; f = Frame(i, o[2] = Math.Atan2(x.C, x.A) / Rad); } else f = Frame(i, 0);
                if (Math.Abs(f.Det) < 1e-12) return; var s = f.Inverse() * w.Linear; double wide = s.WideX; if (wide > 1e-9) { o[2] = Math.Atan2(s.C, s.A) / Rad; o[4] = s.WideY; if (s.Det < 0) o[4] = -o[4]; o[5] = 0; o[6] = o[4] == 0 ? 0 : Half(Math.Atan2(s.D * Math.Sign(o[4]), s.B * Math.Sign(o[4])) / Rad - 90 - o[2]); o[3] = wide; } else { o[3] = 0; o[4] = s.WideY; o[2] = Math.Atan2(s.D, s.B) / Rad - 90; o[5] = o[6] = 0; }
            }

            // ---- constraints ----

            void Reach(Constraint c, double[] v)
            {
                double mix = v[0]; if (mix == 0 || c.Bones.Length == 0) return; double tx = World[c.Target].X, ty = World[c.Target].Y; int a = c.Bones[0]; var o = Own[a]; var w = World[a];
                var f = inherit[a] == Inherit.NoScale || inherit[a] == Inherit.NoScaleOrReflection ? World[d.Bones[a].Parent].Linear : Frame(a, 0); if (Math.Abs(f.Det) < 1e-12) return; f.Inverse().At(tx - w.X, ty - w.Y, out tx, out ty); // seen from the first bone, in the space it turns in
                if (c.Bones.Length == 1)
                {
                    double far = inherit[a] == Inherit.NoScale || inherit[a] == Inherit.NoScaleOrReflection ? Math.Sqrt(Sq(World[c.Target].X - w.X) + Sq(World[c.Target].Y - w.Y)) : Math.Sqrt(tx * tx + ty * ty), length = d.Bones[a].Length * o[3];
                    if (far > 1e-9) o[2] += Half(Math.Atan2(ty, tx) / Rad - o[5] - o[2] + (o[3] < 0 ? 180 : 0)) * mix;
                    if (length > 1e-4 && (v[3] > 0 && far < length || v[4] > 0 && far > length)) { double s = (far / length - 1) * mix + 1; o[3] *= s; if (c.Uniform) o[4] *= s; }
                    Follow(a, true); return;
                }
                // two bones: find how far the second is bent so that its tip is as far away as the target, then turn the first to it
                int b = c.Bones[1]; var q = Own[b]; bool even = Math.Abs(Math.Abs(o[3]) - Math.Abs(o[4])) <= 1e-4; double soft = v[1]; bool stretch = v[4] > 0 && soft <= 0 && even; if (!even || v[4] > 0) q[1] = 0;
                double jx = o[3] * q[0], jy = o[4] * q[1], upper = Math.Sqrt(jx * jx + jy * jy), lower = d.Bones[b].Length * q[3], wideX = o[3], wideY = o[4], d2 = Math.Sqrt(tx * tx + ty * ty), reach = upper + Math.Abs(lower * wideX);
                if (soft > 0 && d2 > 1e-9) // comes to its full length gently: from so far before it to so far past it
                {
                    soft *= Math.Abs(o[3]) * (Math.Abs(q[3]) + 1) / 2; double past = d2 - (reach - soft); if (past > 0 && soft > 0) { double u = 1 - Math.Min(1, past / (2 * soft)); d2 = reach - soft + soft * (1 - u * u); }
                }
                double side = v[2] < 0 ? -1 : 1, bend, grow = 1; if (wideX * wideY < 0) side = -side; // mirrored, it folds the other way
                if (stretch && d2 > reach && reach > 1e-9) grow = (d2 / reach - 1) * mix + 1;
                double Tip(double at, out double x, out double y) { x = jx + wideX * lower * Math.Cos(at); y = jy + wideY * lower * Math.Sin(at); return Math.Sqrt(x * x + y * y); }
                double straight = (q[0] == 0 && q[1] == 0 ? 0 : Math.Atan2(q[1], q[0])) + (lower < 0 ? Math.PI : 0);
                if (even) { double k = upper * Math.Abs(lower * wideX) < 1e-12 ? 1 : (d2 * d2 - upper * upper - Sq(lower * wideX)) / (2 * upper * Math.Abs(lower * wideX)); bend = straight + side * Math.Acos(Math.Max(-1, Math.Min(1, k))); }
                else
                {
                    double best = 0, miss = double.MaxValue, last = 0; const int Steps = 180; bend = 0; // the tip runs on an ellipse: look along the side that it bends to
                    for (int i = 0; i <= Steps; i++)
                    {
                        double at = straight + side * Math.PI * i / Steps, e = Tip(at, out _, out _) - d2; if (Math.Abs(e) < miss) { miss = Math.Abs(e); best = at; }
                        if (i > 0 && e * last <= 0) { double lo = straight + side * Math.PI * (i - 1) / Steps, hi = at; for (int k = 0; k < 50; k++) { double m = (lo + hi) / 2; if ((Tip(m, out _, out _) - d2) * last > 0) lo = m; else hi = m; } best = (lo + hi) / 2; break; } last = e;
                    }
                    bend = best;
                }
                Tip(bend, out double x1, out double y1); if (x1 * x1 + y1 * y1 < 1e-18 || d2 < 1e-9) return; double turn = (Math.Atan2(ty, tx) - Math.Atan2(y1, x1)) / Rad;
                o[2] += Half(turn - o[2]) * mix; o[5] = o[6] = 0; if (grow != 1) { o[3] *= grow; if (c.Uniform) o[4] *= grow; } q[2] += Half(bend / Rad - q[5] - q[2]) * mix; Follow(a, true);
            }
            static double Sq(double v) => v * v;

            /// <summary>Absolute: goes towards what the target has, with the offset on top. Relative: that much is added.</summary>
            void Copy(Constraint c, double[] v)
            {
                if (v.All(m => m == 0)) return; var off = c.Offset;
                foreach (int i in c.Bones)
                {
                    if (c.Local)
                    {
                        var o = Own[i]; var g = Own[c.Target]; int[] at = { 2, 0, 1, 3, 4, 6 };
                        for (int k = 0; k < 6; k++)
                        {
                            if (v[k] == 0) continue; double want = g[at[k]] + off[k]; bool turn = k == 0 || k == 5;
                            if (c.Relative) { if (k == 3 || k == 4) o[at[k]] *= (want - 1) * v[k] + 1; else o[at[k]] += want * v[k]; } else { double by = want - o[at[k]]; o[at[k]] += (turn ? Half(by) : by) * v[k]; }
                        }
                        Follow(i, true); continue;
                    }
                    var w = World[i]; var t = World[c.Target]; double flip = t.Det > 0 ? 1 : -1, along = Math.Atan2(t.C, t.A) / Rad, up = Math.Atan2(t.D, t.B) / Rad;
                    if (v[0] != 0) w = Turned(w, Half(along + off[0] * flip - (c.Relative ? 0 : Math.Atan2(w.C, w.A) / Rad)) * v[0]);
                    if (v[1] != 0 || v[2] != 0) { t.At(off[1], off[2], out double x, out double y); w.X += (c.Relative ? x : x - w.X) * v[1]; w.Y += (c.Relative ? y : y - w.Y) * v[2]; }
                    if (v[3] != 0) { double now = w.WideX, s = c.Relative ? (t.WideX - 1 + off[3]) * v[3] + 1 : now > 1e-9 ? (now + (t.WideX + off[3] - now) * v[3]) / now : 1; w.A *= s; w.C *= s; }
                    if (v[4] != 0) { double now = w.WideY, s = c.Relative ? (t.WideY - 1 + off[4]) * v[4] + 1 : now > 1e-9 ? (now + (t.WideY + off[4] - now) * v[4]) / now : 1; w.B *= s; w.D *= s; }
                    if (v[5] != 0)
                    {
                        double now = Math.Atan2(w.D, w.B) / Rad, open = Half(up - along), by = c.Relative ? open - 90 + off[5] * flip : Half(open - (now - Math.Atan2(w.C, w.A) / Rad)) + off[5] * flip, to = (now + by * v[5]) * Rad, size = w.WideY; w.B = Math.Cos(to) * size; w.D = Math.Sin(to) * size;
                    }
                    World[i] = w; Settle(i); Follow(i);
                }
            }
            static Place Turned(Place w, double by) { var r = Place.Turn(by) * w.Linear; r.X = w.X; r.Y = w.Y; return r; }

            /// <summary>Bones on a path. Each has a place on it, so far after the one before.</summary>
            void Lie(Constraint c, double[] v)
            {
                var path = Find(c.Target, Shown[c.Target]); if (path == null || path.Kind != Kind.Path || path.Count < 6 || v[2] == 0 && v[3] == 0 && v[4] == 0) return; var way = new Way(path, Points(path)); if (way.Length < 1e-9) return;
                int n = c.Bones.Length; var long_ = new double[n]; var step = new double[n]; for (int i = 0; i < n; i++) long_[i] = World[c.Bones[i]].WideX * d.Bones[c.Bones[i]].Length; double sum = long_.Sum();
                for (int i = 0; i < n; i++)
                {
                    double length = d.Bones[c.Bones[i]].Length, size = World[c.Bones[i]].WideX;
                    step[i] = c.SpacingMode == 2 ? v[1] * way.Length : c.SpacingMode == 3 ? sum > 1e-9 ? long_[i] / sum * v[1] * way.Length : v[1] * way.Length : length < 1e-5 ? v[1] : ((c.SpacingMode == 0 ? length : 0) + v[1]) * size;
                }
                double s = v[0] * (c.PositionMode == 1 ? way.Length : 1), off = c.Rotation; way.At(s, out double px, out double py, out double angle); double goX = px, goY = py; bool joined = c.RotateMode == 1 && off == 0; if (World[d.Slots[c.Target].Bone].Det < 0) off = -off;
                for (int i = 0; i < n; i++)
                {
                    int b = c.Bones[i]; var w = World[b]; w.X += (goX - w.X) * v[3]; w.Y += (goY - w.Y) * v[4]; double here = angle; s += step[i]; way.At(s, out px, out py, out angle); double dx = px - goX, dy = py - goY;
                    if (c.RotateMode == 2 && long_[i] > 1e-9) { double k = (Math.Sqrt(dx * dx + dy * dy) / long_[i] - 1) * v[2] + 1; w.A *= k; w.C *= k; }
                    if (v[2] != 0)
                    {
                        double to = c.RotateMode == 0 ? here : Math.Abs(step[i]) < 1e-9 ? angle : Math.Atan2(dy, dx) / Rad, by = to - Math.Atan2(w.C, w.A) / Rad + off; w = Turned(w, Half(by) * v[2]);
                        // in a chain the next one begins at the tip of this one, not on the path
                        double length = d.Bones[b].Length; if (joined) { var full = Turned(World[b], Half(by)); goX += dx + (length * full.A - dx) * v[2]; goY += dy + (length * full.C - dy) * v[2]; } else { goX = px; goY = py; }
                    }
                    else { goX = px; goY = py; }
                    World[b] = w;
                }
                foreach (int b in c.Bones.OrderBy(b => b)) Settle(b); var set = new HashSet<int>(c.Bones); var moved = new bool[World.Length]; for (int i = 0; i < moved.Length; i++) { int p = d.Bones[i].Parent; if (set.Contains(i)) moved[i] = true; else if (p >= 0 && moved[p]) { moved[i] = true; Work(i); } }
            }

            /// <summary>A path as a run of curves, measured along their length.</summary>
            sealed class Way
            {
                const int Cuts = 48; readonly double[][] curve; readonly double[][] sums; readonly double[] ends; readonly bool closed; public readonly double Length; readonly bool even;
                public Way(Attachment a, double[] p) // knots with a handle before and after each
                {
                    int knots = a.Count / 3, n = a.Closed ? knots : knots - 1; closed = a.Closed; even = a.Even || a.Lengths == null || a.Lengths.Length < n; curve = new double[n][]; sums = new double[n][]; ends = new double[n];
                    for (int i = 0; i < n; i++) { curve[i] = new double[8]; for (int k = 0; k < 4; k++) { int v = (3 * i + 1 + k) % (3 * knots); curve[i][2 * k] = p[2 * v]; curve[i][2 * k + 1] = p[2 * v + 1]; } }
                    for (int i = 0; i < n; i++)
                    {
                        if (!even) { Length = ends[i] = a.Lengths[i]; continue; } sums[i] = new double[Cuts + 1]; double x0 = curve[i][0], y0 = curve[i][1];
                        for (int k = 1; k <= Cuts; k++) { On(i, (double)k / Cuts, out double x, out double y, out _); sums[i][k] = sums[i][k - 1] + Math.Sqrt(Sq(x - x0) + Sq(y - y0)); x0 = x; y0 = y; } Length = ends[i] = Length + sums[i][Cuts];
                    }
                }
                void On(int i, double u, out double x, out double y, out double angle)
                {
                    var c = curve[i]; double r = 1 - u, a = r * r * r, b = 3 * r * r * u, e = 3 * r * u * u, f = u * u * u; x = a * c[0] + b * c[2] + e * c[4] + f * c[6]; y = a * c[1] + b * c[3] + e * c[5] + f * c[7];
                    double dx = r * r * (c[2] - c[0]) + 2 * r * u * (c[4] - c[2]) + u * u * (c[6] - c[4]), dy = r * r * (c[3] - c[1]) + 2 * r * u * (c[5] - c[3]) + u * u * (c[7] - c[5]); if (dx * dx + dy * dy < 1e-12) { dx = u < 0.5 ? c[4] - c[0] : c[6] - c[2]; dy = u < 0.5 ? c[5] - c[1] : c[7] - c[3]; } angle = Math.Atan2(dy, dx) / Rad;
                }
                public void At(double s, out double x, out double y, out double angle)
                {
                    if (closed) { s %= Length; if (s < 0) s += Length; } else if (s < 0 || s > Length) { On(s < 0 ? 0 : curve.Length - 1, s < 0 ? 0 : 1, out x, out y, out angle); double past = s < 0 ? s : s - Length; x += past * Math.Cos(angle * Rad); y += past * Math.Sin(angle * Rad); return; }
                    int i = 0; while (i < curve.Length - 1 && s > ends[i]) i++; double from = i == 0 ? 0 : ends[i - 1], left = s - from, u; if (!even) u = ends[i] > from ? left / (ends[i] - from) : 0;
                    else { var c = sums[i]; int k = 0; while (k < Cuts - 1 && left > c[k + 1]) k++; u = (k + (c[k + 1] > c[k] ? (left - c[k]) / (c[k + 1] - c[k]) : 0)) / Cuts; } On(i, Math.Min(1, Math.Max(0, u)), out x, out y, out angle);
                }
            }

            // ---- what is seen ----

            /// <summary>How far the clip moves the numbers of an attachment now, or null.</summary>
            public double[] Bent(Attachment a)
            {
                if (anim == null || a.Shaped == null) return null; var f = anim.Deforms.Find(x => x.Slot == a.Slot && x.On == a.Shaped); if (f == null) return null; int i = Timeline.At(f.T, time, before); if (i < 0) return null;
                var m = f.Moves[i]; if (i == f.T.Length - 1 || f.Ease[i] == 1) return m; var n = f.Moves[i + 1]; if (m == null && n == null) return null;
                double u = f.Ease[i] == 0 ? (time - f.T[i]) / (f.T[i + 1] - f.T[i]) : Bezier(f.T[i], 0, f.Curve[i][0], f.Curve[i][1], f.Curve[i][2], f.Curve[i][3], f.T[i + 1], 1, time); var r = new double[a.At.Length]; for (int k = 0; k < r.Length; k++) r[k] = (m == null ? 0 : m[k] * (1 - u)) + (n == null ? 0 : n[k] * u); return r;
            }
            /// <summary>The vertices of an attachment, x and y of each.</summary>
            public double[] Points(Attachment a, bool bent = true)
            {
                var m = bent ? Bent(a) : null; var r = new double[2 * a.Count]; int own = d.Slots[a.Slot].Bone;
                for (int i = 0; i < a.Count; i++) for (int k = a.From[i]; k < a.From[i + 1]; k++) { World[a.On[k] < 0 ? own : a.On[k]].At(a.At[2 * k] + (m?[2 * k] ?? 0), a.At[2 * k + 1] + (m?[2 * k + 1] ?? 0), out double x, out double y); r[2 * i] += a.Share[k] * x; r[2 * i + 1] += a.Share[k] * y; }
                return r;
            }
        }
    }
}
