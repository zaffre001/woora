// woora diff: what an edit changed, and what it left alone. The same rig always moves the same way, so every difference comes from the edit.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Woora.Cli
{
    static partial class Program
    {
        /// <summary>Steps a pixel may differ in colour, of 255, and px a layer may move, before it counts.</summary>
        const int Shade = 2; const float Still = 0.05f;

        /// <summary>One pose or one clip, in both rigs. The numbers are from the moment when the pictures differ most.</summary>
        internal sealed class Scene
        {
            public string Name, Moment; public float Pixels; public int[] Box; public Picture A, B;
            public List<(string name, float px)> Layers = new List<(string, float)>(); // farthest any vertex is from where it was, at any moment
            public List<(string name, float px, float turn)> Marks = new List<(string, float, float)>(); // the same for areas and points, which no picture shows
            public bool Same => Pixels == 0 && Layers.Count == 0;
        }

        /// <summary>Layers with the same mesh in both, whose vertices can be told apart one by one.</summary>
        static List<(Layer a, Layer b)> Pairs(Rig a, Rig b) => a.Layers.Select(x => (x, y: b.Layers.Find(y => y.Name == x.Name))).Where(p => p.y != null && p.x.Tris.SequenceEqual(p.y.Tris) && p.x.Rest.SequenceEqual(p.y.Rest)).ToList();

        /// <summary>Areas with as many corners in both, then the points.</summary>
        static List<(string name, Func<Skel, (float[] at, float angle)> a, Func<Skel, (float[] at, float angle)> b)> Marks(Rig a, Rig b)
        {
            var o = new List<(string, Func<Skel, (float[], float)>, Func<Skel, (float[], float)>)>(); (float[], float) Spot(Skel s, AttachPoint p) { s.Point(p, out var x, out var y, out var t); return (new[] { x, y }, t); }
            foreach (var x in a.Areas) if (b.Areas.Find(y => y.Name == x.Name) is Area y && y.Count == x.Count) o.Add(("areas." + x.Name, s => (s.Area(x), 0), s => (s.Area(y), 0)));
            foreach (var x in a.Points) if (b.Points.Find(y => y.Name == x.Name) is AttachPoint y) o.Add(("points." + x.Name, s => Spot(s, x), s => Spot(s, y))); return o;
        }
        static float Apart(float[] p, float[] q) { float far = 0; for (int k = 0; k < p.Length; k += 2) { float dx = p[k] - q[k], dy = p[k + 1] - q[k + 1]; far = Math.Max(far, MathF.Sqrt(dx * dx + dy * dy)); } return far; }

        /// <summary>Share of the pixels that differ, in percent, and the box around them in pixels.</summary>
        internal static (float share, int[] box) Differ(Picture a, Picture b)
        {
            int n = 0, x0 = a.W, y0 = a.H, x1 = -1, y1 = -1;
            for (int y = 0; y < a.H; y++) for (int x = 0; x < a.W; x++)
                {
                    int o = 4 * (y * a.W + x); bool d = false; for (int c = 0; c < 4; c++) d |= Math.Abs(a.Px[o + c] - b.Px[o + c]) > Shade; if (!d) continue;
                    n++; x0 = Math.Min(x0, x); y0 = Math.Min(y0, y); x1 = Math.Max(x1, x); y1 = Math.Max(y1, y);
                }
            return (100f * n / (a.W * a.H), n == 0 ? null : new[] { x0, y0, x1 + 1, y1 + 1 });
        }

        /// <summary>moments gives a figure at its first moment, and then moves it on to the next until there is none.</summary>
        internal static Scene Compare(string name, Skel a, Skel b, Func<Skel, Picture> drawA, Func<Skel, Picture> drawB, IEnumerable<(string label, Action<Skel, bool> go)> moments)
        {
            var o = new Scene { Name = name }; var pairs = Pairs(a.Rig, b.Rig); var far = new float[pairs.Count]; var marks = Marks(a.Rig, b.Rig); var off = new (float px, float turn)[marks.Count];
            foreach (var (label, go) in moments)
            {
                go(a, true); go(b, false);
                for (int i = 0; i < far.Length; i++) far[i] = Math.Max(far[i], Apart(a.Vertices(pairs[i].a), b.Vertices(pairs[i].b)));
                for (int i = 0; i < off.Length; i++) { var p = marks[i].a(a); var q = marks[i].b(b); off[i] = (Math.Max(off[i].px, Apart(p.at, q.at)), Math.Max(off[i].turn, Math.Abs(MathF.IEEERemainder(p.angle - q.angle, 360)))); }
                var A = drawA(a); var B = drawB(b); var (share, box) = Differ(A, B); if (o.A != null && share <= o.Pixels) continue;
                o.Pixels = share; o.Box = box; o.Moment = label; o.A = A; o.B = B;
            }
            o.Layers = pairs.Select((p, i) => (p.a.Name, far[i])).Where(p => p.Item2 > Still).OrderByDescending(p => p.Item2).ToList();
            o.Marks = marks.Select((m, i) => (m.name, off[i].px, off[i].turn)).Where(m => m.px > Still || m.turn > Still).ToList(); return o;
        }

        static (Rig rig, Raster raster, Dictionary<string, Picture> pics) LoadOne(string path, string other)
        {
            pics = new Dictionary<string, Picture>(); imagesDir = ""; Lend = Path.GetDirectoryName(Path.GetFullPath(other)); Load(path, false);
            if (!rig.Ok) throw new Fail($"{path} has errors, so it cannot be compared: {rig.Issues.First(i => i.Level == "error")}"); return (rig, raster, pics);
        }

        static int Diff(string before, string after)
        {
            var (b, rb, pb) = LoadOne(after, before); var (a, ra, pa) = LoadOne(before, after); rig = b; // options speak of the rig after the edit
            if (a.Width != b.Width || a.Height != b.Height) throw new Fail($"the canvas changed from {a.Width}x{a.Height} to {b.Width}x{b.Height}, so nothing can be compared");
            var v = Frame(300); var bg = Bg(); const int Moments = 24; Func<Skel, Picture> da = s => ra.Draw(s, v, bg), db = s => rb.Draw(s, v, bg);
            var lists = new (string kind, IEnumerable<string> a, IEnumerable<string> b)[]
            {
                ("bones", a.Bones.Where(x => x.Chain == null && x.Helper == null).Select(x => x.Name), b.Bones.Where(x => x.Chain == null && x.Helper == null).Select(x => x.Name)), ("helpers", a.Helpers.Select(x => a.Bones[x.Bone].Name), b.Helpers.Select(x => b.Bones[x.Bone].Name)),
                ("chains", a.Chains.Select(x => x.Name), b.Chains.Select(x => x.Name)), ("hair", a.Hair.Select(x => x.Name), b.Hair.Select(x => x.Name)), ("layers", a.Layers.Select(x => x.Name), b.Layers.Select(x => x.Name)), ("ik", a.Iks.Select(x => x.Name), b.Iks.Select(x => x.Name)), ("paths", a.Paths.Select(x => x.Name), b.Paths.Select(x => x.Name)), ("warps", a.Warps, b.Warps), ("shapes", a.Shapes, b.Shapes), ("forms", a.Forms.Where(x => Kind(x) == "forms").Select(x => x.Name), b.Forms.Where(x => Kind(x) == "forms").Select(x => x.Name)), ("openings", a.Forms.Where(x => Kind(x) == "openings").Select(x => x.Name), b.Forms.Where(x => Kind(x) == "openings").Select(x => x.Name)), ("lattices", a.Forms.Where(x => Kind(x) == "lattices").Select(x => x.Name), b.Forms.Where(x => Kind(x) == "lattices").Select(x => x.Name)), ("areas", a.Areas.Select(x => x.Name), b.Areas.Select(x => x.Name)), ("points", a.Points.Select(x => x.Name), b.Points.Select(x => x.Name)),
                ("controls", a.Controls.Where(x => !x.Name.Contains('.')).Select(x => x.Name), b.Controls.Where(x => !x.Name.Contains('.')).Select(x => x.Name)), ("clips", a.Clips.Keys, b.Clips.Keys),
                ("skins", a.SkinGroups.SelectMany(g => g.Options.Select(o => g.Name + "=" + o.Name)), b.SkinGroups.SelectMany(g => g.Options.Select(o => g.Name + "=" + o.Name))),
                ("faces", a.FaceGroups.SelectMany(g => g.Options.Select(o => g.Name + "=" + o.Name)), b.FaceGroups.SelectMany(g => g.Options.Select(o => g.Name + "=" + o.Name)))
            };
            var (_, oldLayers, newLayers) = lists.First(l => l.kind == "layers"); var layersInBoth = oldLayers.Intersect(newLayers).ToList(); var clipsInBoth = a.Clips.Keys.Intersect(b.Clips.Keys).ToList(); var oldSkins = lists.First(l => l.kind == "skins").a.ToList();
            string[] Only(int i, bool added) => (added ? lists[i].b.Except(lists[i].a) : lists[i].a.Except(lists[i].b)).Select(n => lists[i].kind + "." + n).ToArray();
            var added = Enumerable.Range(0, lists.Length).SelectMany(i => Only(i, true)).ToArray(); var removed = Enumerable.Range(0, lists.Length).SelectMany(i => Only(i, false)).ToArray();

            // the clothes to try: the usual ones, and what it takes to wear everything that brings bones or chains of its own
            bool Has(Rig r, string group, Skin o) => r.SkinGroups.Find(g => g.Name == group) is SkinGroup g && (o == Bare || g.Options.Any(x => x.Name == o.Name));
            var fits = new List<(string label, Action<Skel> wear)> { ("", s => Clothe(s)) };
            if (List("wear") == null) foreach (var fit in Fittings(b).Skip(1))
                {
                    var on = b.SkinGroups.Select((g, i) => (g, o: fit[i])).Where(p => p.o != Usual(p.g)).ToList(); if (on.Any(p => !Has(a, p.g.Name, p.o))) continue;
                    fits.Add((" with " + Wearing(b.SkinGroups, fit), s => { foreach (var (g, o) in on) s.Wear(g.Name, o.Name); }));
                }

            // every pose and clip that both rigs have
            var work = new List<Func<Scene>>(); var once = new Action<Skel, bool>((s, first) => s.Settle());
            void Pose(string name, Action<Skel> set, Action<Skel> wear) => work.Add(() => { var p = new Skel(a); var q = new Skel(b); wear(p); wear(q); set(p); set(q); return Compare(name, p, q, da, db, new[] { ("", once) }); });
            if (List("clip") == null)
            {
                foreach (var (label, wear) in fits)
                {
                    if (label == "") Pose("at rest", s => { }, wear);
                    foreach (var (name, x) in Ends(b).Union(Ends(a))) if (a.Controls.Any(c => c.Name == name) && b.Controls.Any(c => c.Name == name)) Pose($"controls.{name} {x:0.##}{label}", s => s.Set(name, x), wear);
                }
                foreach (var at in Corners(b).Concat(Corners(a)).GroupBy(Label).Select(g => g.First())) if (at.All(p => Knows(a, p.name) && Knows(b, p.name))) Pose(Label(at), s => SetAll(s, at), fits[0].wear);
                foreach (var n in b.Shapes.Where(a.Shapes.Contains)) Pose($"shapes.{n} 1", s => s.Set(n, 1), fits[0].wear);
                foreach (var g in b.SkinGroups) foreach (var o in g.Options) if (o != Usual(g) && oldSkins.Contains(g.Name + "=" + o.Name)) Pose($"skins.{g.Name}={o.Name}", s => s.Wear(g.Name, o.Name), fits[0].wear);
                foreach (var (g, o) in OtherFaces(b)) if (a.FaceGroups.Any(x => x.Name == g.Name && (o == Plain || x.Options.Any(y => y.Name == o.Name)))) Pose($"faces.{g.Name}={o.Name}", s => s.Face(o.Name, g.Name, 0), fits[0].wear);
            }
            foreach (var (label, wear) in fits) foreach (var c in Clips(b)) if (a.Clips.TryGetValue(c.Name, out var old))
                {
                    // at the same share of either clip, should their lengths differ
                    IEnumerable<(string, Action<Skel, bool>)> Steps() { for (int f = 0; f < Moments; f++) { int n = f; yield return ($"{c.Length * f / Moments:0.00}s", (s, first) => { if (n == 0) s.Settle(); else Run(s, (first ? old : c).Length / Moments); }); } }
                    work.Add(() => { var p = new Skel(a); var q = new Skel(b); wear(p); wear(q); p.Play(c.Name); q.Play(c.Name); return Compare("clips." + c.Name + label, p, q, da, db, Steps()); });
                }

            List<Scene> scenes = null; var swings = new List<object>(); int steady = 0; var seen = new HashSet<string>();
            Together(new Action[]
            {
                () => scenes = Together(work, f => f()).ToList(),
                () =>
                {
                    if (List("clip") != null) return; float? Time(Shaken s) => s.Settle == null ? (float?)null : R(s.Settle.Value);
                    foreach (var (_, wear) in fits)
                    {
                      Func<Skel> Rest(Rig r) => () => { var s = new Skel(r); wear(s); s.Settle(); return s; };
                      var both = Swinging(Rest(a)()).Select(x => x.name).Intersect(Swinging(Rest(b)()).Select(x => x.name)).Where(seen.Add).ToList(); if (both.Count == 0) continue;
                      var all = Together(Impulses.SelectMany(p => new[] { (p, r: a), (p, r: b) }), q => Shake(Rest(q.r), q.p));
                      foreach (var name in both)
                      {
                        // the shake whose answer changed most
                        var rows = Impulses.Select((p, i) => (p.Name, x: all[2 * i].Find(s => s.Name == name), y: all[2 * i + 1].Find(s => s.Name == name))).ToList();
                        bool Other((string, Shaken x, Shaken y) r) => Math.Abs(r.x.Lag - r.y.Lag) > Still || r.x.Swings != r.y.Swings || Time(r.x) != Time(r.y); if (!rows.Any(Other)) { steady++; continue; }
                        var m = rows.Where(Other).OrderByDescending(r => Math.Abs(r.x.Lag - r.y.Lag)).First();
                        swings.Add(new { name, by = m.Name, lag = new[] { R(m.x.Lag), R(m.y.Lag) }, swings = new[] { m.x.Swings, m.y.Swings }, settle = new object[] { Time(m.x), Time(m.y) } });
                      }
                    }
                }
            }, f => { f(); return 0; });

            var changed = scenes.Where(s => !s.Same).OrderByDescending(s => s.Pixels).ToList(); var pairs = Pairs(a, b).Select(p => p.a.Name).ToList();
            var pictures = layersInBoth.Where(n => { var x = pa[a.Layers.Find(l => l.Name == n).Image]; var y = pb[b.Layers.Find(l => l.Name == n).Image]; return x.W != y.W || x.H != y.H || !x.Px.AsSpan().SequenceEqual(y.Px); }).ToArray();
            var lengths = clipsInBoth.Where(n => a.Clips[n].Length != b.Clips[n].Length || a.Clips[n].Loop != b.Clips[n].Loop).Select(n => new { name = n, length = new[] { a.Clips[n].Length, b.Clips[n].Length }, loop = new[] { a.Clips[n].Loop, b.Clips[n].Loop } }).ToArray();
            // what the game hears and asks for shows in no picture
            string Heard(Clip c) => string.Join("\n", c.Events.Select(e => $"{e.Name} {e.Time:R} {(e.Plain ? "" : e.Text == null ? e.Number.ToString("R") : "\"" + e.Text)}")); var events = clipsInBoth.Where(n => Heard(a.Clips[n]) != Heard(b.Clips[n])).Select(n => new { name = n, events = new[] { InfoEvents(a.Clips[n]), InfoEvents(b.Clips[n]) } }).ToArray();
            var marks = scenes.SelectMany(s => s.Marks.Select(m => (m, s.Name))).GroupBy(x => x.m.name).Select(g => { var w = g.OrderByDescending(x => x.m.px).ThenByDescending(x => x.m.turn).First(); return new { name = g.Key, at = w.Name, px = (float?)R(w.m.px), degrees = R(g.Max(x => x.m.turn)) }; })
                .Concat(b.Areas.Where(y => a.Areas.Any(x => x.Name == y.Name && x.Count != y.Count)).Select(y => new { name = "areas." + y.Name, at = "at rest", px = (float?)null, degrees = 0f })).ToArray();
            // a look that follows something else, or with another spring, is the same in every still picture
            string Follows(Form f) => string.Join(", ", f.By) + (f.Spring == null ? "" : $", spring {f.Spring.Freq:0.###} Hz, damping {f.Spring.Damping:0.###}"); var forms = b.Forms.Select(y => (y, x: a.Forms.Find(x => x.Name == y.Name))).Where(p => p.x != null && Follows(p.x) != Follows(p.y)).Select(p => new { name = p.y.Name, follows = new[] { Follows(p.x), Follows(p.y) } }).ToArray();
            const int Most = 8; string image = null; int[] size = null; var show = changed.Where(s => s.Pixels > 0).Take(Most).ToList();
            if (show.Count > 0)
            {
                var sheet = Contact(show.Select(s => new List<(string, Picture)> { ($"{s.Name} {s.Moment}".Trim(), s.A), ("after", s.B), ("difference", Marked(s.A, s.B)) }).ToList(), v.PxW, v.PxH); image = Save(sheet, "diff.png"); size = new[] { sheet.W, sheet.H };
            }
            int[] Canvas(int[] q) => q?.Select((p, i) => (int)MathF.Round(p / v.Scale + (i % 2 == 0 ? v.X : v.Y))).ToArray();
            var settings = FaceSettings(a, b);
            Out(new Both { B = settings, A = new
            {
                same = settings == null && changed.Count == 0 && swings.Count == 0 && added.Length + removed.Length + pictures.Length + lengths.Length + events.Length + marks.Length + forms.Length == 0, image, size, units = "canvas px, seconds, percent of the picture",
                note = $"before -> after. changed: pixels that differ at the worst moment, the box around them [left, top, right, bottom], and the layers that moved, farthest first. Pictures are compared at {v.PxW} px wide; clips at {Moments} moments. The picture shows the first {Most} changes: before, after, difference",
                added, removed, newPictures = pictures, notComparable = layersInBoth.Except(pairs).ToArray(), clipLengths = lengths, events, areasAndPoints = marks, forms,
                changed = changed.Select(s => new { name = s.Name, at = s.Moment == "" ? null : s.Moment, pixels = MathF.Max(s.Pixels == 0 ? 0 : 0.001f, s.Pixels), box = Canvas(s.Box), moved = s.Layers.Take(5).Select(l => new { layer = l.name, px = R(l.px) }), movedLayers = s.Layers.Count }),
                unchanged = scenes.Where(s => s.Same).Select(s => s.Name).ToArray(), swings, steadyChains = List("clip") == null ? steady : (int?)null
            } });
            return 0;
        }

        /// <summary>The picture after, faded, with what differs in red.</summary>
        static Picture Marked(Picture a, Picture b)
        {
            var o = new Picture(a.W, a.H);
            for (int i = 0; i < a.Px.Length; i += 4)
            {
                int d = 0; for (int c = 0; c < 4; c++) d = Math.Max(d, Math.Abs(a.Px[i + c] - b.Px[i + c])); int grey = 255 - (255 - (b.Px[i] * 3 + b.Px[i + 1] * 6 + b.Px[i + 2]) / 10) * b.Px[i + 3] / 255 / 3;
                bool hit = d > Shade; o.Px[i] = (byte)(hit ? 230 : grey); o.Px[i + 1] = o.Px[i + 2] = (byte)(hit ? Math.Max(0, 120 - d) : grey); o.Px[i + 3] = 255;
            }
            return o;
        }
    }
}
