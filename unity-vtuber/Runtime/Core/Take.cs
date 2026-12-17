// A take: what a tracker saw, written down as numbers, so that following a face can be looked at and tested without a camera. No picture of the person is in it.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Woora.Vtuber
{
    /// <summary>{ "wooraTake": 1, "names": ["yaw", "jawOpen", ...], "frames": [[0, 1.5, 0.2], [0.033], ...] }. A frame begins with its time in seconds. One with nothing else has no face in it.
    /// Names are those of Face.Set, and voice and voiceForm for Follower.Hear.</summary>
    public sealed class Take
    {
        public readonly List<Issue> Issues = new List<Issue>(); public bool Ok => !Issues.Any(i => i.Level == "error");
        public readonly List<(float time, Face face, float voice, float form)> Frames = new List<(float, Face, float, float)>(); // voice is negative when none was recorded
        public float Length => Frames.Count == 0 ? 0 : Frames[Frames.Count - 1].time;

        public static Take Load(string json)
        {
            var t = new Take(); object doc; try { doc = Json.Parse(json); } catch (FormatException e) { t.Issues.Add(new Issue { Level = "error", Path = "", Message = e.Message }); return t; }
            var n = new Node(doc, "", t.Issues); if (n["wooraTake"].Num(0) != 1) n["wooraTake"].Error("a take begins with \"wooraTake\": 1"); var _ = n["notes"];
            var names = n["names"].Items().Select(x => { string s = x.Str(""); if (s != "voice" && s != "voiceForm" && !new Face().Set(s, 0)) x.Error($"no such name: \"{s}\"", Names.Hint(s, Face.Names.Concat(new[] { "yaw", "pitch", "roll", "x", "y", "voice", "voiceForm" }))); return s; }).ToArray();
            float last = -1;
            foreach (var row in n["frames"].Items())
            {
                var v = row.Items(); if (v.Count != 1 && v.Count != names.Length + 1) { row.Error($"expected a time alone, or a time and {names.Length} numbers, got {v.Count}"); if (t.Issues.Count > 20) break; continue; }
                float time = v[0].Num(0, 0); if (!(time > last)) row.Error("times must grow"); last = time; var f = new Face { Seen = v.Count > 1 }; float voice = -1, form = 0;
                for (int i = 1; i < v.Count; i++) { float x = v[i].Num(0); if (names[i - 1] == "voice") voice = x; else if (names[i - 1] == "voiceForm") form = x; else f.Set(names[i - 1], x); }
                t.Frames.Add((time, f, voice, form));
            }
            if (t.Frames.Count == 0 && t.Ok) n["frames"].Error("has no frames"); n.Done(); return t;
        }

        /// <summary>Shows the follower everything after one time up to another, and moves it on to there. Start with from = -1, which also takes a frame at 0.</summary>
        public void Play(Follower follower, Skel skel, float from, float to)
        {
            float last = Math.Max(0, from);
            for (int i = 0; i < Frames.Count; i++)
            {
                var q = Frames[i]; if (q.time <= from || q.time > to) continue; follower.See(q.face, i == 0 ? 0 : q.time - Frames[i - 1].time); if (q.voice >= 0) follower.Hear(q.voice, q.form);
                follower.Step(skel, q.time - last); last = q.time;
            }
            follower.Step(skel, to - last);
        }

        /// <summary>Writes a take down while somebody is being tracked.</summary>
        public sealed class Writer
        {
            static readonly string[] head = { "yaw", "pitch", "roll", "x", "y" }; readonly StringBuilder rows = new StringBuilder(); double time; bool any;
            public void Add(Face face, float dt, float voice = -1, float form = 0)
            {
                if (any) time += Math.Max(1e-4, dt); rows.Append(any ? ",\n[" : "\n[").Append(F(time)); any = true;
                if (face != null && face.Seen) { foreach (var h in head) rows.Append(',').Append(F(face.Get(h))); foreach (var s in face.Shapes) rows.Append(',').Append(F(s)); rows.Append(',').Append(F(voice)).Append(',').Append(F(form)); }
                rows.Append(']');
            }
            static string F(double v) => Math.Round(v, 4).ToString(CultureInfo.InvariantCulture);
            public override string ToString() => "{ \"wooraTake\": 1,\n\"names\": [" + string.Join(", ", head.Concat(Face.Names).Concat(new[] { "voice", "voiceForm" }).Select(x => "\"" + x + "\"")) + "],\n\"frames\": [" + rows + "\n] }\n";
        }
    }
}
