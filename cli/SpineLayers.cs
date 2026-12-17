// Layers, masks, outfits and places of a Spine figure, and what its clips do to them.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Woora.Cli
{
    static partial class Spine
    {
        internal sealed partial class Maker
        {
            const double Shown = 0.004;                                      // less alpha than one step of 255 is nothing
            readonly Dictionary<Anim, (string[][] shown, double[][][] color)> seen = new Dictionary<Anim, (string[][], double[][][])>();
            /// <summary>What a slot shows and its colour, at every moment of a clip.</summary>
            (string[][] shown, double[][][] color) See(Anim a)
            {
                if (seen.TryGetValue(a, out var r)) return r; var m = times[a].m; int n = d.Slots.Count; r = (new string[n][], new double[n][][]); var lines = a.Lines.Where(l => l.Of == Of.Slot).ToLookup(l => l.Index); var swaps = a.Swaps.ToLookup(l => l.Slot);
                for (int s = 0; s < n; s++)
                {
                    r.shown[s] = new string[m.Count]; r.color[s] = new double[m.Count][];
                    for (int k = 0; k < m.Count; k++)
                    {
                        string key = d.Slots[s].Attachment; foreach (var w in swaps[s]) { int i = Timeline.At(w.T, m.T[k], m.Before[k]); if (i >= 0) key = w.Key[i]; } var v = d.Slots[s].Color;
                        foreach (var l in lines[s]) for (int p = 0; p < l.Fields.Length; p++) { double x = l.Value(p, m.T[k], m.Before[k]); if (double.IsNaN(x)) break; if (ReferenceEquals(v, d.Slots[s].Color)) v = (double[])v.Clone(); v[l.Fields[p]] = x; }
                        r.shown[s][k] = key; r.color[s][k] = v;
                    }
                }
                return seen[a] = r;
            }
            bool Starts(Part p) => p.Slot.Attachment == p.A.Key;

            // ---- masks ----

            void Masks()
            {
                foreach (var p in parts.Where(p => p.Mask).ToList())
                {
                    bool on = Starts(p); if (!on && !d.Anims.Any(a => See(a).shown[p.A.Slot].Contains(p.A.Key))) { c.Lose("a mask that nothing ever switches on was left out", Label(p.A)); parts.Remove(p); continue; }
                    int s = p.A.Slot, end = p.A.End > s ? p.A.End : d.Slots.Count - 1; bool always = on && d.Anims.All(a => See(a).shown[s].All(k => k == p.A.Key)); p.A.Tris = Triangles(p.Rest);
                    foreach (var q in parts) if (!q.Mask && q.A.Slot > s && q.A.Slot <= end && (p.A.Skin == "default" || p.A.Skin == q.A.Skin)) { if (q.Cutter < 0) q.Cutter = parts.IndexOf(p); else c.Lose("a layer can have one mask only, and these would need another one at other times", Label(q.A)); }
                    foreach (var a in d.Anims) if (a.Orders.Any(o => o.Length > 0 && See(a).shown[s].Contains(p.A.Key) && !new HashSet<int>(o.SkipWhile(x => x != s).Skip(1).TakeWhile(x => x != end).Append(end)).SetEquals(Enumerable.Range(s + 1, end - s)))) c.Lose("a mask keeps cutting the same layers where a clip changes the drawing order", $"{Label(p.A)} in {a.Name}");
                    if (always) continue;
                    // off, it opens so wide that the whole picture is inside of it
                    double x = 0, y = 0, best = -1; for (int t = 0; t < p.A.Tris.Length; t += 3) { double cx = 0, cy = 0; for (int k = 0; k < 3; k++) { cx += p.Rest[2 * p.A.Tris[t + k]] / 3; cy += p.Rest[2 * p.A.Tris[t + k] + 1] / 3; } double room = Room(p.Rest, cx, cy); if (room > best) { best = room; x = cx; y = cy; } }
                    double grow = 1 + Math.Min(5000, 8 * (c.W + c.H) / Math.Max(0.5, best)); p.Wide = p.Rest.Select((v, i) => (i % 2 == 0 ? x : y) + grow * (v - (i % 2 == 0 ? x : y))).ToArray(); p.Open = !on; p.Opened = c.Name(p.A.Key + (on ? " off" : " on"));
                }
                for (int i = 0; i < parts.Count; i++) if (parts[i].Cutter >= 0 && !parts[parts[i].Cutter].Mask) throw new InvalidOperationException("masks");
            }
            /// <summary>How far a place is from the outline.</summary>
            static double Room(double[] p, double x, double y)
            {
                double best = double.MaxValue; int n = p.Length / 2; for (int i = 0; i < n; i++) { int j = (i + 1) % n; double ax = p[2 * i], ay = p[2 * i + 1], bx = p[2 * j] - ax, by = p[2 * j + 1] - ay, u = Math.Min(1, Math.Max(0, ((x - ax) * bx + (y - ay) * by) / Math.Max(1e-12, bx * bx + by * by))); best = Math.Min(best, Math.Sqrt(Sq(ax + u * bx - x) + Sq(ay + u * by - y))); } return best;
            }
            /// <summary>A simple polygon in triangles: cuts off one corner after another that has no other corner inside.</summary>
            internal static int[] Triangles(double[] p)
            {
                int n = p.Length / 2; var left = Enumerable.Range(0, n).ToList(); var r = new List<int>(); double area = 0; for (int i = 0; i < n; i++) { int j = (i + 1) % n; area += p[2 * i] * p[2 * j + 1] - p[2 * j] * p[2 * i + 1]; } double way = area < 0 ? -1 : 1;
                double Side(int a, int b, int e) => way * ((p[2 * b] - p[2 * a]) * (p[2 * e + 1] - p[2 * a + 1]) - (p[2 * b + 1] - p[2 * a + 1]) * (p[2 * e] - p[2 * a]));
                while (left.Count > 3)
                {
                    int cut = -1; for (int i = 0; i < left.Count && cut < 0; i++) { int a = left[(i + left.Count - 1) % left.Count], b = left[i], e = left[(i + 1) % left.Count]; if (Side(a, b, e) <= 0) continue; if (left.All(q => q == a || q == b || q == e || Side(a, b, q) < 0 || Side(b, e, q) < 0 || Side(e, a, q) < 0 || p[2 * q] == p[2 * a] && p[2 * q + 1] == p[2 * a + 1] || p[2 * q] == p[2 * e] && p[2 * q + 1] == p[2 * e + 1])) cut = i; }
                    if (cut < 0) cut = Enumerable.Range(0, left.Count).OrderBy(i => Math.Abs(Side(left[(i + left.Count - 1) % left.Count], left[i], left[(i + 1) % left.Count]))).First(); // it crosses itself, or the corner is flat
                    r.Add(left[(cut + left.Count - 1) % left.Count]); r.Add(left[cut]); r.Add(left[(cut + 1) % left.Count]); left.RemoveAt(cut);
                }
                r.AddRange(left); return r.ToArray();
            }

            // ---- layers ----

            /// <summary>Whether a look can take on a colour: only darker and less than it is, with light added.</summary>
            static bool Fits(Look k, double[] v, out bool never)
            {
                never = false; if (v[3] > k.Alpha + 0.002) return false;
                for (int i = 0; i < 3; i++) { double span = k.Light[i] - k.Dark[i]; if ((v[i] - v[4 + i]) * (span == 0 ? 1 : span) < -0.002) never = true; double scale = Math.Abs(span) > 1.0 / 512 ? (v[i] - v[4 + i]) / span : 1, glow = v[4 + i] - scale * k.Dark[i]; if (scale < -0.004 || scale > 1.004 || glow < -0.004 || Math.Abs(scale * span + scale * k.Dark[i] + glow - v[i]) > 0.004) return false; } return true;
            }

            void Layers()
            {
                string blank = null;
                foreach (var p in parts)
                {
                    var a = p.A;
                    if (p.Mask) { p.Looks.Add(new Look { Hidden = true, Layer = c.LayerName(Label(a) + " mask") }); continue; }
                    var v = Shade(a, p.Slot.Color); bool on = Starts(p) && v[3] > Shown; var k = new Look { Light = v.Take(3).ToArray(), Dark = v.Skip(4).ToArray(), Alpha = v[3] > Shown ? v[3] : 1, Hidden = !on }; p.Looks.Add(k); bool never = false; var up = new double[3]; var down = new double[3];
                    foreach (var clip in d.Anims) if (clip.Lines.Any(l => l.Of == Of.Slot && l.Index == a.Slot)) { var (shown, color) = See(clip); for (int i = 0; i < shown[a.Slot].Length; i++) { if (shown[a.Slot][i] != a.Key) continue; var s = Shade(a, color[a.Slot][i]); if (s[3] <= Shown) continue; if (!Fits(k, s, out _)) p.BrightIn.Add(clip); for (int q = 0; q < 3; q++) { up[q] = Math.Max(up[q], s[q] - s[4 + q]); down[q] = Math.Max(down[q], s[4 + q] - s[q]); } } }
                    for (int q = 0; q < 3; q++) never |= p.BrightIn.Count > 0 && Math.Min(up[q], down[q]) > 0.01;
                    if (never) c.Lose("a tint that turns the light and dark of a picture round for a part of the time only is drawn flat then", p.Slot.Name);
                    if (p.BrightIn.Count > 0) { var turned = down.Select((v, q) => v > up[q] ? 1.0 : 0).ToArray(); var full = new Look { Light = turned.Select(v => 1 - v).ToArray(), Dark = turned, // light and dark change places where the tint wants it
                         Alpha = 1, Hidden = true, Bright = true }; if (k.Hidden) p.Looks.Clear(); p.Looks.Add(full); if (!k.Hidden) c.Lose("a layer cannot get brighter than it is at rest, so clips that need it switch to a second, brighter layer", p.Slot.Name); }
                    foreach (var q in p.Looks) q.Layer = c.LayerName((a.Key == p.Slot.Name ? a.Key : $"{p.Slot.Name} {a.Key}") + (a.Skin == "default" ? "" : $" ({a.Skin})") + (p.Looks.Count > 1 && q.Bright ? " bright" : "")); // names that people find again
                }
                foreach (var p in parts)
                {
                    var a = p.A; var place = p.Mask && p.Open ? p.Wide : p.Rest;
                    foreach (var k in p.Looks)
                    {
                        string file; double[] uv = a.Uv; if (p.Mask) { if (blank == null) { var o = new Picture(4, 4); for (int i = 0; i < o.Px.Length; i++) o.Px[i] = 255; blank = c.Picture("mask", o); } file = blank; uv = Enumerable.Repeat(2.0, 2 * a.Count).ToArray(); } else file = PictureOf(p, k);
                        var mesh = new Map().Put("points", Floats(place)).Put("uv", Floats(uv)).Put("triangles", a.Tris); var l = new Map().Put("name", k.Layer).Put("image", file); int one = p.Ix[0];
                        if (Enumerable.Range(0, a.Count).All(i => p.Ix[4 * i] == one && p.W[4 * i + 1] == 0)) l.Put("bind", inner[one]);
                        else
                        {
                            var used = Enumerable.Range(0, p.Ix.Length).Where(i => p.W[i] > 0).Select(i => p.Ix[i]).Distinct().OrderBy(i => i).ToList(); mesh.Put("bones", used.Select(b => inner[b]).ToArray());
                            mesh.Put("weights", Enumerable.Range(0, a.Count).Select(i => { var w = new List<object>(); for (int q = 4 * i; q < 4 * i + 4; q++) if (p.W[q] > 5e-6) { w.Add(used.IndexOf(p.Ix[q])); w.Add(Track.N(p.W[q])); } return w; }).ToArray());
                        }
                        l.Put("mesh", mesh); if (p.Slot.Blend > 0 && !p.Mask) l.Put("blend", new[] { null, "add", "multiply", "screen" }[p.Slot.Blend]); if (p.Cutter >= 0) l.Put("clip", parts[p.Cutter].Looks[0].Layer); if (k.Hidden) l.Put("hidden", true); c.Layers.Add(l);
                    }
                    if (p.Opened != null) c.Shapes.Put(p.Opened, new Map().Put("vertices", new Map().Put(p.Looks[0].Layer, Floats(p.Rest.Zip(p.Wide, (r, w) => p.Open ? r - w : w - r)))));
                }
            }

            // ---- outfits ----

            /// <summary>For each skin besides the default one, the group and the option to wear.</summary>
            readonly Dictionary<string, (string group, string option)> wear = new Dictionary<string, (string, string)>();
            static string Plain(string s) { s = s.Replace('.', '_').Trim(); return s.Length == 0 ? "x" : s == "none" ? "none " : s; }

            /// <summary>Skins in folders are made to be combined: a group for each folder. Where two groups have the same part, the one with fewer parts wins, as a hat does over a whole outfit.</summary>
            void Skins()
            {
                var skins = d.Skins.Where(s => s.Name != "default").ToList(); if (skins.Count == 0) return; string Folder(string n) { int i = n.IndexOf('/'); return i > 0 && i < n.Length - 1 ? n.Substring(0, i) : null; }
                List<Part> Of(Skin s) => parts.Where(p => p.A.Skin == s.Name).ToList(); var groups = skins.GroupBy(s => Folder(s.Name) ?? "").OrderByDescending(g => g.Max(s => Of(s).Count)).ToList(); var names = new HashSet<string>(); var before = new List<Part>(parts.Where(p => p.A.Skin == "default"));
                bool bare = !parts.Any(p => p.A.Skin == "default" && p.Looks.Any(k => !k.Hidden)), first = true;
                foreach (var g in groups)
                {
                    string name = g.Key == "" ? "skin" : Plain(g.Key); while (!names.Add(name)) name += " 2"; var options = new Map(); var mine = new List<Part>();
                    foreach (var s in g)
                    {
                        string option = Plain(g.Key == "" ? s.Name : s.Name.Substring(g.Key.Length + 1)); while (options.Any(o => o.key == option)) option += " 2"; var of = Of(s); wear[s.Name] = (name, option); mine.AddRange(of); var keys = new HashSet<(int, string)>(of.Select(p => (p.A.Slot, p.A.Key)));
                        var show = of.SelectMany(p => p.Looks).Select(k => k.Layer).ToArray(); var hide = before.Where(p => keys.Contains((p.A.Slot, p.A.Key))).SelectMany(p => p.Looks).Select(k => k.Layer).ToArray(); options.Put(option, hide.Length == 0 ? (object)show : new Map().Put("show", show).Put("hide", hide));
                    }
                    var group = new Map(); if (bare && first) group.Put("default", options[0].key); else group.Add(("default", null)); group.Put("options", options); c.Skins.Put(name, group); before.AddRange(mine); first = false;
                }
                foreach (var p in d.Pulls.Where(p => p.Skin)) // a clip moves a bone in the same way whatever is worn
                {
                    var without = skins.Where(s => !s.Pulls.Contains((p.Kind, p.Name)) && p.Bones.Any(s.Bones.Contains)).Select(s => s.Name).ToList(); if (without.Count > 0 || p.Bones.Any(b => !d.Bones[b].Skin)) c.Lose("a constraint that counts only in some outfits moves its bones in all of them", p.Name + (without.Count > 0 ? ", which is not in " + string.Join(" and ", without) : ""));
                }
            }

            // ---- points and areas ----

            void Places()
            {
                var names = new HashSet<string>(); string Free(string s) { s = s.Replace('.', '_').Trim(); if (s.Length == 0) s = "x"; string u = s; for (int k = 2; !names.Add(u); k++) u = $"{s} {k}"; return u; }
                foreach (var a in d.Skins.SelectMany(s => s.Attachments))
                {
                    int b = d.Slots[a.Slot].Bone; if (a.Kind == Kind.Point) { at[b].At(a.X, a.Y, out double x, out double y); var t = at[b].Linear * Place.Turn(a.Rot); c.Points.Put(Free(a.Key), new Map().Put("bone", inner[b]).Put("at", new[] { (float)x, (float)y }).Put("angle", (float)(Math.Atan2(t.C, t.A) / Rad))); }
                    if (a.Kind != Kind.Box || a.Count < 3) continue; var share = new Dictionary<int, double>(); for (int k = 0; k < a.On.Length; k++) { int on = a.On[k] < 0 ? b : a.On[k]; share.TryGetValue(on, out double v); share[on] = v + a.Share[k]; }
                    if (share.Count(s => s.Value > 1e-3) > 1) c.Lose("an area on several bones goes with the one that carries it most", Label(a)); var p = Canvas(rest.Points(a, false)); c.Areas.Put(Free(a.Key), new Map().Put("bind", inner[share.OrderByDescending(s => s.Value).First().Key]).Put("polygon", Enumerable.Range(0, a.Count).Select(i => new[] { (float)p[2 * i], (float)p[2 * i + 1] }).ToArray()));
                }
                if (d.Anims.Any(a => a.Swaps.Any(s => s.Key.Concat(new[] { d.Slots[s.Slot].Attachment }).Any(k => k != null && d.Skins.Any(q => q.Find(s.Slot, k)?.Kind == Kind.Box)) && s.Key.Distinct().Count() > 1))) c.Lose("areas that a clip switches on and off are always there");
            }

            // ---- clips ----

            void Clip(Anim a)
            {
                var (m, length, loop) = times[a]; tracks = new Map(); for (int b = 0; b < d.Bones.Count; b++) BoneTracks(a, b);
                var drawn = new List<(string name, object track)>(); foreach (var p in parts) if (p.Mask) MaskTrack(a, p, drawn); else LookTracks(a, p, drawn); foreach (var f in a.Deforms) Bend(a, f, drawn); foreach (var p in parts) Mend(a, p, drawn);
                foreach (var g in drawn.GroupBy(t => Text(t.track))) tracks.Put(string.Join(", ", g.Select(t => t.name)), g.First().track); // layers that change alike share a track
                var clip = new Map().Put("length", Track.N(length, 6)).Put("loop", loop); clip.Add(("tracks", tracks)); clip.Put("order", Order(a, length, loop)).Put("events", Events(a, length, loop)); string name = a.Name.Trim().Length == 0 ? "clip" : a.Name; while (c.Clips.Any(k => k.key == name)) name += " 2"; named[a] = name; c.Clips.Put(name, clip);
            }
            readonly Dictionary<Anim, string> named = new Dictionary<Anim, string>();
            static string Text(object o) => o is Map m ? string.Join(";", m.Select(p => p.key + Text(p.value))) : o is System.Collections.IEnumerable e && !(o is string) ? "[" + string.Join(",", e.Cast<object>().Select(Text)) + "]" : System.Convert.ToString(o, System.Globalization.CultureInfo.InvariantCulture);

            void LookTracks(Anim a, Part p, List<(string, object)> to)
            {
                int s = p.A.Slot; bool swaps = a.Swaps.Any(w => w.Slot == s); if (!swaps && !a.Lines.Any(l => l.Of == Of.Slot && l.Index == s)) return; var (m, length, loop) = times[a]; var (shown, color) = See(a); var att = p.A.Color;
                foreach (var k in p.Looks)
                {
                    bool on = (p.Looks.Count == 1 || k.Bright == p.BrightIn.Contains(a)) && shown[s].Contains(p.A.Key); double rest = k.Hidden ? 0 : 1; void Put(string ch, List<Key> q) { var w = Track.Write(q, length, loop, 0.02, 1e-3); if (w != null) to.Add((k.Layer + ch, w)); }
                    if (!on) { Put(".alpha", new List<Key> { new Key(0, -rest) }); continue; } double[] G(int f, double g, int f2 = 0, double g2 = 0) { var o = new double[7]; o[f] = g; o[f2] += g2; return o; }
                    var alpha = swaps ? null : Keys(G(3, att[3] / k.Alpha), -rest); if (alpha == null) alpha = Track.Sampled(m, shown[s].Select((x, i) => (x == p.A.Key ? color[s][i][3] * att[3] / k.Alpha : 0) - rest).ToArray(), 0.002); Put(".alpha", alpha);
                    for (int i = 0; i < 3; i++)
                    {
                        double span = k.Light[i] - k.Dark[i]; if (Math.Abs(span) > 1.0 / 512) Both(".rgb"[i + 1].ToString(), G(i, att[i] / span, 4 + i, -1 / span), -1); double part = Math.Abs(span) > 1.0 / 512 ? k.Dark[i] / span : 0; Both("glow" + "RGB"[i], G(i, -att[i] * part, 4 + i, 1 + part), Math.Abs(span) > 1.0 / 512 ? 0 : -k.Dark[i]);
                        void Both(string ch, double[] g, double plus) => Put("." + ch, Keys(g, plus) ?? Track.Sampled(m, color[s].Select(v => plus + g.Zip(v, (x, y) => x * y).Sum()).ToArray(), 0.002));
                    }
                    // the keys of the source, when one of its tracks says it all
                    List<Key> Keys(double[] gain, double plus)
                    {
                        var need = a.Lines.Where(l => l.Of == Of.Slot && l.Index == s && l.Fields.Any(f => gain[f] != 0)).ToList(); var set = d.Slots[s].Color; double still = plus + gain.Zip(set, (x, y) => x * y).Sum(); if (need.Count == 0) return new List<Key> { new Key(0, still) }; if (need.Count > 1) return null;
                        double other = plus; for (int f = 0; f < 7; f++) if (!need[0].Fields.Contains(f)) other += gain[f] * set[f]; return Track.Exact(need[0], need[0].Fields.Select(f => gain[f]).ToArray(), other, still);
                    }
                }
            }
            void MaskTrack(Anim a, Part p, List<(string, object)> to)
            {
                if (p.Opened == null) return; var (m, length, loop) = times[a]; var w = Track.Write(Track.Sampled(m, See(a).shown[p.A.Slot].Select(x => x == p.A.Key == p.Open ? 1.0 : 0).ToArray(), 0.01), length, loop, 0.01); if (w != null) to.Add((p.Opened, w));
            }

            // ---- deformed meshes ----

            /// <summary>The shapes so far: which layers each bends, and how far.</summary>
            readonly List<(string name, Deform of, Dictionary<Part, double[]> moves)> shapes = new List<(string, Deform, Dictionary<Part, double[]>)>();

            /// <summary>Each look that a mesh is keyed to becomes a shape, and the keys go from one shape to the next.</summary>
            void Bend(Anim a, Deform f, List<(string, object)> to)
            {
                var bent = parts.Where(p => p.A.Shaped == f.On && p.A.Slot == f.Slot).ToList(); if (bent.Count == 0) return; var (_, length, loop) = times[a]; var pose = new Pose(d); var look = new string[f.T.Length];
                for (int i = 0; i < look.Length; i++)
                {
                    if (f.Moves[i] == null || f.Moves[i].All(v => v == 0)) continue; pose.Set(a, f.T[i]); var moves = bent.ToDictionary(p => p, p => Shift(p, f.Moves[i], pose)); if (moves.Values.All(v => v.All(x => Math.Abs(x) < 0.01))) continue;
                    var same = shapes.Find(s => s.of.On == f.On && s.of.Slot == f.Slot && bent.All(p => s.moves.TryGetValue(p, out var o) && o.Zip(moves[p], (x, y) => Math.Abs(x - y)).Max() < 0.02));
                    if (same.name == null) { same = (c.Name($"{f.On.Key} {shapes.Count(s => s.of.On == f.On && s.of.Slot == f.Slot) + 1}"), f, moves); shapes.Add(same); var v = new Map(); foreach (var p in bent) foreach (var k in p.Looks) v.Put(k.Layer, Floats(moves[p].Select(x => Math.Round(x, 3)))); c.Shapes.Put(same.name, new Map().Put("vertices", v)); } look[i] = same.name;
                }
                foreach (string s in look.Where(s => s != null).Distinct())
                {
                    var keys = new List<Key>(); if (f.T[0] > 0) keys.Add(new Key(0, 0, 1));
                    for (int i = 0; i < look.Length; i++) { var k = new Key(f.T[i], look[i] == s ? 1 : 0, f.Ease[i]); if (k.Ease == 2) { var q = f.Curve[i]; double span = f.T[i + 1] - f.T[i]; if (look[i] == look[i + 1] || span <= 0) k.Ease = 0; else { k.X1 = (q[0] - f.T[i]) / span; k.Y1 = q[1]; k.X2 = (q[2] - f.T[i]) / span; k.Y2 = q[3]; } } keys.Add(k); }
                    var w = Track.Write(keys, length, loop, 0.01); if (w != null) to.Add((s, w));
                }
            }
            /// <summary>How far the vertices go in the picture at rest, so that they are exactly right in the pose that the key was made in.</summary>
            double[] Shift(Part p, double[] by, Pose pose)
            {
                var a = p.A; var r = new double[2 * a.Count]; int own = d.Slots[a.Slot].Bone;
                for (int i = 0; i < a.Count; i++)
                    foreach (var q in new[] { pose, rest })
                    {
                        double x = 0, y = 0; for (int k = a.From[i]; k < a.From[i + 1]; k++) { Canvas(q.World[a.On[k] < 0 ? own : a.On[k]]).Linear.At(by[2 * k], by[2 * k + 1], out double ox, out double oy); x += a.Share[k] * ox; y += a.Share[k] * oy; } var sum = new Place();
                        for (int k = 4 * i; k < 4 * i + 4; k++) if (p.W[k] > 0) { var w = Canvas(q.World[p.Ix[k]]) * back[p.Ix[k]]; sum.A += p.W[k] * w.A; sum.B += p.W[k] * w.B; sum.C += p.W[k] * w.C; sum.D += p.W[k] * w.D; }
                        if (Math.Abs(sum.Det) < 1e-3) continue; sum.Inverse().At(x, y, out r[2 * i], out r[2 * i + 1]); break;
                    }
                return r;
            }

            /// <summary>A vertex on several bones has a place on each. Constraints that bend the setup pose draw these places apart, and no mesh on bones can follow that: shapes that the clip blends in make up for it.</summary>
            void Mend(Anim a, Part p, List<(string, object)> to)
            {
                var t = p.A; int own = d.Slots[t.Slot].Bone, n = t.Count; double apart = p.Cut ? Mended : 0; for (int i = 0; i < n; i++) for (int k = t.From[i]; k < t.From[i + 1]; k++) if (t.Share[k] > 0) { rest.World[t.On[k] < 0 ? own : t.On[k]].At(t.At[2 * k], t.At[2 * k + 1], out double x, out double y); apart = Math.Max(apart, Math.Abs(x - left - p.Rest[2 * i]) + Math.Abs(top - y - p.Rest[2 * i + 1])); } if (apart < Mended) return;
                var (m, length, loop) = times[a]; var shown = See(a).shown[t.Slot]; if (!shown.Contains(t.Key)) return; var pose = new Pose(d); var off = new List<(double t, double[] v)>(); var still = new double[2 * n]; double last = -1, most = 0;
                for (int i = 0; i < m.Count; i++) { if (i + 1 < m.Count && m.T[i] - last < 1 / 70.0 && !m.Before[i] && !(i > 0 && m.Before[i - 1])) continue; last = m.T[i]; pose.Set(a, m.T[i], m.Before[i]); var v = shown[i] == t.Key ? Wrong(p, pose) : still; most = Math.Max(most, v.Max(Math.Abs)); off.Add((m.T[i] - (m.Before[i] ? Just : 0), v)); }
                if (most < Mended) return; if (loop) off[off.Count - 1] = (length, off[0].v);
                // the moments between which straight lines are near enough
                var keep = new List<int> { 0 }; int at = 0; while (at < off.Count - 1) { int to2 = at + 1; while (to2 + 1 < off.Count && Straight(at, to2 + 1)) to2++; keep.Add(at = to2); }
                bool Straight(int x, int y) { for (int i = x + 1; i < y; i++) { double u = (off[i].t - off[x].t) / (off[y].t - off[x].t); for (int k = 0; k < 2 * n; k++) if (Math.Abs(off[x].v[k] + u * (off[y].v[k] - off[x].v[k]) - off[i].v[k]) > Mended) return false; } return true; }
                var names = new string[keep.Count]; for (int i = 0; i < keep.Count; i++)
                {
                    var v = off[keep[i]].v; if (v.All(x => Math.Abs(x) < Mended / 3)) continue; if (!mends.TryGetValue(p, out var had)) mends[p] = had = new List<(string name, double[] v)>(); var same = had.Find(h => h.v.Zip(v, (x, y) => Math.Abs(x - y)).Max() < Mended / 3);
                    if (same.name == null) { had.Add(same = (c.Name($"{p.Looks[0].Layer} mend {had.Count + 1}"), v)); var w = new Map(); foreach (var k in p.Looks) w.Put(k.Layer, Floats(v.Select(x => Math.Round(x, 2)))); c.Shapes.Put(same.name, new Map().Put("vertices", w)); } names[i] = same.name;
                }
                foreach (string s in names.Where(s => s != null).Distinct()) { var w = Track.Write(keep.Select((k, i) => new Key(off[k].t, names[i] == s ? 1 : 0)).ToList(), length, loop, 0.01); if (w != null) to.Add((s, w)); }
            }
            const double Mended = 0.25;                                      // pixels that are left as they are
            readonly Dictionary<Part, List<(string name, double[] v)>> mends = new Dictionary<Part, List<(string, double[])>>();
            /// <summary>How far each vertex is from where its bones put it, seen from the picture at rest.</summary>
            double[] Wrong(Part p, Pose pose)
            {
                var want = Canvas(pose.Points(p.A, false)); for (int i = 0; i < p.A.Count; i++)
                {
                    var sum = new Place(); for (int k = 4 * i; k < 4 * i + 4; k++) if (p.W[k] > 0) { var w = Canvas(pose.World[p.Ix[k]]) * back[p.Ix[k]]; sum.A += p.W[k] * w.A; sum.B += p.W[k] * w.B; sum.C += p.W[k] * w.C; sum.D += p.W[k] * w.D; sum.X += p.W[k] * w.X; sum.Y += p.W[k] * w.Y; }
                    if (Math.Abs(sum.Det) < 1e-3) { want[2 * i] = want[2 * i + 1] = 0; continue; } sum.Inverse().At(want[2 * i], want[2 * i + 1], out double x, out double y); want[2 * i] = x - p.Rest[2 * i]; want[2 * i + 1] = y - p.Rest[2 * i + 1];
                }
                return want;
            }

            // ---- drawing order and events ----

            object Order(Anim a, double length, bool loop)
            {
                if (a.OrderT.Length == 0) return null; var keys = new List<object>(); int n = d.Slots.Count; double last = -1; if (a.OrderT[0] > 0 && loop) keys.Add(new object[] { 0, new Map() }); Map was = new Map();
                for (int i = 0; i < a.OrderT.Length; i++)
                {
                    double t = a.OrderT[i]; if (i + 1 < a.OrderT.Length && a.OrderT[i + 1] - t < 1e-5 || loop && t > length - 1e-5 || t - last < 1e-5) continue; last = t; var moves = new Map();
                    if (a.Orders[i].Length > 0)
                    {
                        // the longest run that keeps its order stays, the others go in front of the one before them
                        var o = a.Orders[i]; var size = new int[n]; var from = new int[n]; int best = 0; for (int x = 0; x < n; x++) { size[x] = 1; from[x] = -1; for (int y = 0; y < x; y++) if (o[y] < o[x] && size[y] >= size[x]) { size[x] = size[y] + 1; from[x] = y; } if (size[x] > size[best]) best = x; }
                        var stays = new HashSet<int>(); for (int x = best; x >= 0; x = from[x]) stays.Add(o[x]); string prev = null; var slots = o.Select(s => parts.Where(p => p.A.Slot == s).SelectMany(p => p.Looks).Select(k => k.Layer).ToList()).ToList();
                        for (int x = 0; x < n; x++) { if (slots[x].Count == 0) continue; if (!stays.Contains(o[x])) foreach (var l in slots[x]) { if (prev != null) moves.Put(l, new Map().Put("front", prev)); else { int y = x + 1; while (y < n && (slots[y].Count == 0 || !stays.Contains(o[y]))) y++; if (y < n) moves.Put(l, new Map().Put("behind", slots[y][0])); } prev = l; } prev = slots[x][slots[x].Count - 1]; }
                    }
                    if (Text(moves) == Text(was) && keys.Count > 0) continue; was = moves; keys.Add(new object[] { Track.N(t, 6), moves });
                }
                return keys.Count == 0 || keys.All(k => ((Map)((object[])k)[1]).Count == 0) ? null : keys;
            }

            object Events(Anim a, double length, bool loop)
            {
                var r = new Map(); foreach (var g in a.Events.GroupBy(e => Plain(e.Name)))
                {
                    var list = new List<object>(); double last = -1;
                    foreach (var e in g.OrderBy(e => e.T))
                    {
                        double t = Math.Min(e.T, loop ? length - 0.001 : length); if (t <= last + 1e-5) t = last + 1e-4; last = t; bool text = !string.IsNullOrEmpty(e.Text); int said = (text ? 1 : 0) + (e.Number != 0 ? 1 : 0) + (e.Whole != 0 ? 1 : 0); if (said > 1) c.Lose("an event carries one number or one text. Of several, the text is kept, or else the number with a fraction", e.Name);
                        object v = text ? e.Text : (object)Track.N(e.Number != 0 ? e.Number : e.Whole, 4); list.Add(said == 0 ? Track.N(t, 6) : new[] { Track.N(t, 6), v });
                    }
                    if (last <= length) r.Put(g.Key, list);
                }
                return r.Count == 0 ? null : r;
            }
        }
    }
}
