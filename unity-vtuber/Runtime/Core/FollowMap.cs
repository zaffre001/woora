// The follow file: which control of a figure follows what of a face. It stands beside rig.json and not in it, so a game that plays the rig never meets it.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Woora.Vtuber
{
    /// <summary>How one control or channel follows a signal.</summary>
    public sealed class Link
    {
        public enum Way { Plain, Bend, Ramp, Switch }
        public string Name; public int Signal; public Way How;
        /// <summary>Bend: Most * tanh(strength * signal / Full). Ramp: Low..High becomes From..To. Switch: 1 from Above on, 0 again from Below down.</summary>
        public float Full, Most, Low, High, From, To, Above, Below;
        /// <summary>Another link, a switch: this one is 0 while that one is. Null if there is none.</summary>
        public Link With;
        /// <summary>The furthest values it can give.</summary>
        public (float min, float max) Reach() => How == Way.Bend ? (-Math.Abs(Most), Math.Abs(Most)) : How == Way.Ramp ? (Math.Min(From, To), Math.Max(From, To)) : How == Way.Switch ? (0, 1) : Signals.Reach(Signal);
    }

    /// <summary>What a Follower makes of a face and a voice. Left and right are the figure's own, and the mirror is in them already.</summary>
    public static class Signals
    {
        public const int Yaw = 0, Pitch = 1, Roll = 2, X = 3, Y = 4, LookX = 5, LookY = 6, Brow = 7, BrowL = 8, BrowR = 9, LidL = 10, LidR = 11, Smile = 12, Talk = 13, MouthForm = 14, Puff = 15, Count = 16;
        public static readonly string[] Names = { "yaw", "pitch", "roll", "x", "y", "lookX", "lookY", "brow", "browL", "browR", "lidL", "lidR", "smile", "talk", "mouthForm", "puff" };
        /// <summary>Those that a voice alone can move.</summary>
        public static bool OfVoice(int signal) => signal == Talk || signal == MouthForm;
        internal static (float, float) Reach(int s) => s <= Roll ? (-90, 90) : s <= Y ? (-100, 100) : s <= BrowR || s == MouthForm ? (-1, 1) : (0, 1);
    }

    /// <summary>A follow file. Problems are in Issues, as with a rig.</summary>
    public sealed class FollowMap
    {
        public enum Mouths { Both, Face, Voice }
        public readonly List<Issue> Issues = new List<Issue>(); public bool Ok => !Issues.Any(i => i.Level == "error");
        public readonly List<Link> Links = new List<Link>();
        public bool Mirror = true; public float Strength = 1; public Mouths Mouth;

        /// <summary>Reads a follow file. With a rig, names that it lacks are errors too.</summary>
        public static FollowMap Load(string json, Rig rig = null)
        {
            var m = new FollowMap(); object doc;
            try { doc = Json.Parse(json); } catch (FormatException e) { m.Issues.Add(new Issue { Level = "error", Path = "", Message = e.Message }); return m; }
            var n = new Node(doc, "", m.Issues); if (!n.IsObj) { n.Error("expected an object"); return m; }
            if (n["wooraFollow"].Num(0) != 1) n["wooraFollow"].Error("a follow file begins with \"wooraFollow\": 1");
            var _ = n["notes"]; m.Mirror = n["mirror"].Bool(true); m.Strength = n["strength"].Num(1, 0.1f, 5);
            string mouth = n["mouth"].Str("both"); if (mouth == "face") m.Mouth = Mouths.Face; else if (mouth == "voice") m.Mouth = Mouths.Voice; else if (mouth != "both") n["mouth"].Error($"unknown source \"{mouth}\"", "use face, voice or both");
            var with = new List<(Link, Node)>(); if (!n["controls"].Exists) n["controls"].Error("says nothing about what follows", "such as \"controls\": { \"turn\": { \"from\": \"yaw\", \"full\": 26, \"most\": 14 } }");
            foreach (var f in n["controls"].Fields()) { var l = m.Read(f.Key, f.Value, with); m.Links.Add(l); if (rig != null) Fits(l, f.Value, rig); }
            foreach (var (l, at) in with)
            {
                string name = at.Str(); if (name == null) continue; var o = m.Links.Find(x => x.Name == name);
                if (o == null) at.Error($"\"{name}\" does not follow anything here", Names.Hint(name, m.Links.Select(x => x.Name))); else if (o.How != Link.Way.Switch) at.Error($"\"{name}\" is no switch", "give it \"above\" and \"below\""); else l.With = o;
            }
            n.Done(); return m;
        }

        Link Read(string name, Node n, List<(Link, Node)> with)
        {
            var l = new Link { Name = name }; bool plain = n.IsStr; if (!plain && !n.IsObj) { n.Error("expected the name of a signal or an object"); return l; }
            var from = plain ? n : n["from"]; string s = from.Str(); l.Signal = Array.IndexOf(Signals.Names, s);
            if (l.Signal < 0) { l.Signal = 0; from.Error(s == null ? "which signal does it follow?" : $"no signal named \"{s}\"", (s == null ? null : Names.Hint(s, Signals.Names)) ?? "signals: " + string.Join(", ", Signals.Names)); }
            if (plain) return l;
            bool bend = n["full"].Exists | n["most"].Exists, ramp = n["range"].Exists | n["to"].Exists, flip = n["above"].Exists | n["below"].Exists;
            if ((bend ? 1 : 0) + (ramp ? 1 : 0) + (flip ? 1 : 0) > 1) n.Error("goes one way only", "use full and most, or range and to, or above and below");
            else if (bend) { l.How = Link.Way.Bend; l.Full = Must(n, "full", 1, 1e-4f); l.Most = Must(n, "most", 1, -1e6f); }
            else if (ramp)
            {
                l.How = Link.Way.Ramp; var r = n["range"].Nums(2, "two numbers [from, to]") ?? new float[] { 0, 1 }; var t = n["to"].Nums(2, "two numbers [from, to]") ?? new float[] { 0, 1 };
                if (!(r[0] < r[1])) { n["range"].Error("the first number must be the smaller one", "to turn it round, turn \"to\" round"); r[1] = r[0] + 1; }
                l.Low = r[0]; l.High = r[1]; l.From = t[0]; l.To = t[1];
            }
            else if (flip) { l.How = Link.Way.Switch; l.Above = Must(n, "above", 0.6f, -1e6f); l.Below = n["below"].Num(l.Above); if (l.Below > l.Above) n["below"].Error("must not be higher than \"above\""); }
            if (n["with"].Exists) with.Add((l, n["with"])); n.Done(); return l;
        }
        static float Must(Node n, string key, float def, float min) { if (!n[key].Exists) n[key].Error("is missing"); return n[key].Num(def, min); }

        static void Fits(Link l, Node n, Rig rig)
        {
            if (!rig.Targets.ContainsKey(l.Name)) { n.Error($"the rig has no control or channel named \"{l.Name}\"", Names.Hint(l.Name, rig.Targets.Keys)); return; }
            var c = rig.Controls.Find(x => x.Name == l.Name); if (c == null || l.How == Link.Way.Plain) return; var (min, max) = l.Reach();
            if (min < c.Min - 1e-4f && c.Min != 0 || max > c.Max + 1e-4f) n.Warn($"goes to {min}..{max}, but the range of the control is {c.Min}..{c.Max}", "what is outside is cut off hard");
        }
    }
}
