// Command line side of following: a take of a face is played on a figure, as a contact sheet or a video, and says what each control did with it.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Woora.Vtuber;

namespace Woora.Cli
{
    static partial class Program
    {
        /// <summary>The take, and the follow file (beside the rig unless --map says otherwise), are read and played. Errors come out as a list, as rig errors do.</summary>
        static int Follow(string path)
        {
            string takePath = Opt("take") ?? throw new Fail("follow needs --take <take.json>, such as examples/claude/nod.take.json");
            string mapPath = Opt("map") ?? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)), "follow.json");
            Load(path);
            var take = Take.Load(ReadFile(takePath, "take")); var map = FollowMap.Load(ReadFile(mapPath, "follow file", "give --map, or put follow.json beside the rig"), rig);
            var issues = Named(takePath, take.Issues).Concat(Named(mapPath, map.Issues)).ToList();
            if (!take.Ok || !map.Ok) { Out(new { ok = false, issues = issues.Where(i => i.Level == "error").Select(Show) }); return 1; }

            var s = Posed(false); var f = new Follower(map); s.Settle(); // the figure is settled before the first picture
            var trip = new Trip(f, s, take); float length = take.Length; var said = new List<(string, object)>();
            if (Path.GetExtension(Opt("o", "follow.png")) == ".png")
            {
                int n = (int)Num("frames", 12, 1, 200); var v = Frame(300); int w = v.PxW, h = v.PxH;
                var sheet = SheetOf(n, w, h, i => { trip.To(length * i / n); return raster.Draw(s, v, Bg()); }, i => $"{length * i / n:0.00}s", out int cols);
                trip.To(length);
                said.Add(("image", Save(sheet, "follow.png"))); said.Add(("size", new[] { sheet.W, sheet.H })); said.Add(("columns", cols)); said.Add(("frames", n));
            }
            else
            {
                string o = Opt("o", "follow.png"); float fps = Num("fps", 30, 1, 240); int n = Math.Max(1, (int)MathF.Round(length * fps));
                var v = VideoView(o, out int w, out int h); var bg = VideoBg(o);
                Encode(o, n, fps, w, h, k => { trip.To(k / fps); return raster.Draw(s, v, bg); });
                trip.To(length);
                said.Add(("output", o)); said.Add(("frames", n)); said.Add(("fps", fps)); said.Add(("size", new[] { w, h }));
            }
            // what the take did to each control: how far it went, and how often it was at an end of its range, which may be too much
            said.Insert(0, ("length", R(length))); said.Insert(1, ("pictures", take.Frames.Count)); said.Insert(2, ("ready", trip.Ready is double r ? (float?)R((float)r) : null));
            said.Add(("controls", trip.Tracks.Select(t => new { name = t.Name, range = new[] { t.Lo, t.Hi }, lowest = R(t.Least) + 0f, highest = R(t.Most) + 0f, atEnd = R(length > 0 ? (float)(t.AtEnd / length) : 0) })));
            // and which skin each link that wears one put on, and for how long. An option at 0 was never reached by this take
            if (trip.Skins.Count > 0) said.Add(("skins", trip.Skins.Select(d => new { name = d.Name, wore = d.Options.Select((o, i) => new { option = o, seconds = R((float)d.Seconds[i]) + 0f, share = R(length > 0 ? (float)(d.Seconds[i] / length) : 0) + 0f }) })));
            // and when each link that picks landed on another value, as a host is told it: the gestures of the take, also of a switch that only opens others
            if (trip.Picks.Count > 0) said.Add(("picks", trip.Picks.Select(p => new { at = R((float)p.at) + 0f, name = p.name, value = p.value })));
            said.Add(("issues", issues.Select(Show)));
            Out(new Fields { All = said }); return 0;
        }

        /// <summary>The text of a file the command needs, or an error that says which it is.</summary>
        static string ReadFile(string p, string what, string hint = null)
        {
            if (!File.Exists(p)) throw new Fail($"no {what} at {p}" + (hint == null ? "" : ". " + hint));
            return File.ReadAllText(p);
        }
        /// <summary>The issues of a file beside the rig, with its name in front of each path.</summary>
        static List<Issue> Named(string file, IEnumerable<Issue> all) => all.Select(i => new Issue { Level = i.Level, Path = Path.GetFileName(file) + (string.IsNullOrEmpty(i.Path) ? "" : ": " + i.Path), Message = i.Message, Hint = i.Hint }).ToList();

        /// <summary>Plays the take on the figure a little at a time, and notes what each followed control did on the way.</summary>
        sealed class Trip
        {
            /// <summary>A control of the follow file: its range, and what it went to.</summary>
            public sealed class Track { public string Name; public int Link; public float Lo, Hi, Least = float.MaxValue, Most = float.MinValue; public double AtEnd; }
            /// <summary>A skin group that a link wears: each option it can put on, and how long each was on. An option at 0 was never reached, which is worth knowing.</summary>
            public sealed class Dressed
            {
                public string Name; public readonly List<string> Options = new List<string>(); public readonly List<double> Seconds = new List<double>();
                public void Add(string option, double dt) { int i = Options.IndexOf(option); if (i < 0) { Options.Add(option); Seconds.Add(0); i = Options.Count - 1; } Seconds[i] += dt; }
            }

            readonly Follower f; readonly Skel s; readonly Take take; double at, now;
            public readonly List<Track> Tracks = new List<Track>(); public readonly List<Dressed> Skins = new List<Dressed>(); public double? Ready;
            public readonly List<(double at, string name, int value)> Picks = new List<(double, string, int)>();

            public Trip(Follower f, Skel s, Take take)
            {
                this.f = f; this.s = s; this.take = take; f.Picked += (n, v) => Picks.Add((now, n, v));
                for (int i = 0; i < f.Map.Links.Count; i++)
                {
                    var l = f.Map.Links[i];
                    if (l.Wear != null && rig.SkinGroups.Exists(g => g.Name == l.Name))
                    {
                        var d = new Dressed { Name = l.Name }; foreach (var o in l.Wear) d.Add(o, 0); Skins.Add(d); continue;
                    }
                    if (!rig.Targets.ContainsKey(l.Name)) continue; var (lo, hi) = Span(rig, l.Name);
                    Tracks.Add(new Track { Name = l.Name, Link = i, Lo = lo, Hi = hi });
                }
                take.Play(f, s, -1, 0); Look(0, 0); // the first picture is taken at 0
            }

            /// <summary>Moves the take and the figure on to time t, in steps of at most a sixtieth of a second, so that each picture is seen when its time comes.</summary>
            public void To(double t)
            {
                while (at < t - 1e-9)
                {
                    double next = Math.Min(t, at + 1 / 60.0); now = next; take.Play(f, s, (float)at, (float)next); s.Update((float)(next - at)); Look(next, next - at); at = next;
                }
            }

            void Look(double now, double dt)
            {
                if (Ready == null && f.Ready) Ready = now;
                foreach (var d in Skins) { string w = s.Worn(d.Name); if (w != null) d.Add(w, dt); }
                foreach (var t in Tracks)
                {
                    double v = f.Given(t.Link); t.Least = Math.Min(t.Least, (float)v); t.Most = Math.Max(t.Most, (float)v);
                    double e = 0.01 * (t.Hi - t.Lo); if (Math.Abs(v) > e && (v <= t.Lo + e || v >= t.Hi - e)) t.AtEnd += dt; // within 1% of either end. At rest is no end
                }
            }
        }
    }
}
