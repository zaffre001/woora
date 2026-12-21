// The follow file: which control of a figure follows what of a face. It stands beside rig.json and not in it, so a game that plays the rig never meets it.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Woora.Vtuber
{
    /// <summary>How one control or channel follows a signal.</summary>
    public sealed class Link
    {
        public enum Way { Plain, Bend, Ramp, Switch, Steps }
        public string Name; public int Signal; public Way How;
        /// <summary>Bend: Most * tanh(strength * signal / Full). Ramp: Low..High becomes From..To. Switch: 1 from Above on, 0 again from Below down.</summary>
        public float Full, Most, Low, High, From, To, Above, Below;
        /// <summary>Steps: where the signal is cut into bands, rising. The value counts the bands from the one that holds 0, so it is 0 at rest and negative below it.</summary>
        public float[] Steps; public float Slack; internal int Rest;
        /// <summary>Whether the signal is read as its size, with no side to it: how far the head is turned, either way. For a figure whose other side is the same drawing mirrored.</summary>
        public bool Either;
        /// <summary>The skin option (2.8) to wear at each value the link can give, lowest first. Null when it moves a control or a channel instead, which is the usual thing. Then Name is a skin group, not a control.</summary>
        public string[] Wear;
        /// <summary>Whether it was written to wear a skin, even where the list itself is wrong. So that a name is then looked for among the skin groups and not among the controls.</summary>
        internal bool Wears;
        /// <summary>Whether the signal is read turned round, as "-handLY" says: a switch then goes on as the signal falls, so that a hand raised, where handLY is negative, can switch.</summary>
        public bool Negate;
        /// <summary>Seconds the signal must stay past a threshold or a step before a link that picks changes, so that a hand passing through does not set it off. 0: at once.</summary>
        public float Hold;
        /// <summary>A switch that changes over each time it goes on, and keeps what it was put to until it goes on again, also while what it reads is away.</summary>
        public bool Toggle;
        /// <summary>Switches that must all be on for this link to listen: while one is off a link gives 0, and a toggle keeps where it is. Null if there are none.</summary>
        public Link[] With;
        /// <summary>Whether it gives whole numbers, which are never eased into: they pick, they do not move.</summary>
        public bool Picks => How == Way.Switch || How == Way.Steps;
        /// <summary>The furthest values it can give.</summary>
        public (float min, float max) Reach()
        {
            switch (How)
            {
                case Way.Bend: return Either ? (Math.Min(0, Most), Math.Max(0, Most)) : (-Math.Abs(Most), Math.Abs(Most));
                case Way.Ramp: return (Math.Min(From, To), Math.Max(From, To));
                case Way.Switch: return (0, 1);
                case Way.Steps: return (-Rest, (Steps?.Length ?? 0) - Rest);   // with either there is no step below 0, so Rest is 0
                default: var (lo, hi) = Signals.Reach(Signal); if (Negate) (lo, hi) = (-hi, -lo); return Either ? (0, Math.Max(Math.Abs(lo), Math.Abs(hi))) : (lo, hi);
            }
        }
    }

    /// <summary>What a Follower makes of a face, a voice and a body. Left and right are the figure's own, and the mirror is in them already.</summary>
    public static class Signals
    {
        public const int Yaw = 0, Pitch = 1, Roll = 2, X = 3, Y = 4, LookX = 5, LookY = 6, Brow = 7, BrowL = 8, BrowR = 9, LidL = 10, LidR = 11, Smile = 12, Talk = 13, MouthForm = 14, Puff = 15,
            BodyYaw = 16, BodyRoll = 17, BodyX = 18, BodyY = 19, HandLX = 20, HandLY = 21, HandRX = 22, HandRY = 23, HandLRot = 24, HandRRot = 25, GripL = 26, GripR = 27,
            ThumbL = 28, IndexL = 29, MiddleL = 30, RingL = 31, PinkyL = 32, ThumbR = 33, IndexR = 34, MiddleR = 35, RingR = 36, PinkyR = 37, Count = 38;
        public static readonly string[] Names = { "yaw", "pitch", "roll", "x", "y", "lookX", "lookY", "brow", "browL", "browR", "lidL", "lidR", "smile", "talk", "mouthForm", "puff",
            "bodyYaw", "bodyRoll", "bodyX", "bodyY", "handLX", "handLY", "handRX", "handRY", "handLRot", "handRRot", "gripL", "gripR",
            "thumbL", "indexL", "middleL", "ringL", "pinkyL", "thumbR", "indexR", "middleR", "ringR", "pinkyR" };

        /// <summary>Which of the five a signal waits on. An arm whose hand has left the picture is let go of on its own, while the rest goes on following.</summary>
        public enum From { Face, Voice, Body, HandL, HandR }
        public static From Source(int signal)
        {
            if (signal == Talk || signal == MouthForm) return From.Voice;
            if (signal == HandLX || signal == HandLY || signal == HandLRot || signal == GripL || signal >= ThumbL && signal <= PinkyL) return From.HandL;
            if (signal == HandRX || signal == HandRY || signal == HandRRot || signal == GripR || signal >= ThumbR && signal <= PinkyR) return From.HandR;
            return signal >= BodyYaw ? From.Body : From.Face;
        }
        /// <summary>Those that a voice alone can move.</summary>
        public static bool OfVoice(int signal) => Source(signal) == From.Voice;
        /// <summary>Those that come from a body rather than a face, the hands among them.</summary>
        public static bool OfBody(int signal) => Source(signal) >= From.Body;

        internal static (float, float) Reach(int s)
        {
            switch (s)
            {
                case BodyYaw: case BodyRoll: return (-90, 90);
                case BodyX: case BodyY: return (-100, 100);
                case HandLX: case HandLY: case HandRX: case HandRY: return (-2, 2);   // arm lengths from the shoulder: a stretched arm is 1
                case HandLRot: case HandRRot: return (-180, 180);
                case GripL: case GripR: return (0, 1);
                case int f when f >= ThumbL && f <= PinkyR: return (0, 1);   // each finger: straight to curled
                default: return s <= Roll ? (-90, 90) : s <= Y ? (-100, 100) : s <= BrowR || s == MouthForm ? (-1, 1) : (0, 1);
            }
        }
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
            var nodes = new List<Node>(); foreach (var f in n["controls"].Fields()) { m.Links.Add(m.Read(f.Key, f.Value, with)); nodes.Add(f.Value); }
            foreach (var (l, at) in with)
            {
                var names = at.IsArr ? at.Items() : new List<Node> { at }; var gates = new List<Link>();
                if (at.IsArr && names.Count == 0) at.Error("names no switch", "such as \"with\": [\"armL\", \"armR\"], which must all be on");
                foreach (var it in names)
                {
                    string name = it.Str(); if (name == null) continue; var o = m.Links.Find(x => x.Name == name);
                    if (o == null) it.Error($"\"{name}\" does not follow anything here", Names.Hint(name, m.Links.Select(x => x.Name)));
                    else if (o.How != Link.Way.Switch) it.Error($"\"{name}\" is no switch", "give it \"above\" and \"below\"");
                    else if (!gates.Contains(o)) gates.Add(o);
                }
                if (gates.Count > 0) l.With = gates.ToArray();
            }
            // a link may wait on a switch that waits on another, but not round in a ring, where none of them could ever go on
            foreach (var (l, at) in with) if (l.With != null && Ring(l, l, new HashSet<Link>())) at.Error($"\"{l.Name}\" waits on itself, round its switches", "none of them could ever go on");
            if (rig != null) for (int i = 0; i < m.Links.Count; i++) { var l = m.Links[i]; Fits(l, nodes[i], rig, m.Links.Any(x => x.With != null && Array.IndexOf(x.With, l) >= 0)); }
            n.Done(); return m;
        }

        Link Read(string name, Node n, List<(Link, Node)> with)
        {
            var l = new Link { Name = name }; bool plain = n.IsStr; if (!plain && !n.IsObj) { n.Error("expected the name of a signal or an object"); return l; }
            var from = plain ? n : n["from"]; string s = from.Str(); if (s != null && s.StartsWith("-")) { l.Negate = true; s = s.Substring(1); } l.Signal = Array.IndexOf(Signals.Names, s);
            if (l.Signal < 0) { l.Signal = 0; from.Error(s == null ? "which signal does it follow?" : $"no signal named \"{s}\"", (s == null ? null : Names.Hint(s, Signals.Names)) ?? "signals: " + string.Join(", ", Signals.Names)); }
            if (plain) return l;
            l.Either = n["either"].Bool(false);
            bool bend = n["full"].Exists | n["most"].Exists, ramp = n["range"].Exists | n["to"].Exists, flip = n["above"].Exists | n["below"].Exists, band = n["steps"].Exists | n["slack"].Exists;
            if ((bend ? 1 : 0) + (ramp ? 1 : 0) + (flip ? 1 : 0) + (band ? 1 : 0) > 1) n.Error("goes one way only", "use full and most, or range and to, or above and below, or steps");
            else if (bend) { l.How = Link.Way.Bend; l.Full = Must(n, "full", 1, 1e-4f); l.Most = Must(n, "most", 1, -1e6f); }
            else if (ramp)
            {
                l.How = Link.Way.Ramp; var r = n["range"].Nums(2, "two numbers [from, to]") ?? new float[] { 0, 1 }; var t = n["to"].Nums(2, "two numbers [from, to]") ?? new float[] { 0, 1 };
                if (!(r[0] < r[1])) { n["range"].Error("the first number must be the smaller one", "to turn it round, turn \"to\" round"); r[1] = r[0] + 1; }
                if (Sided(l, n["range"], r[0])) r[0] = 0;
                l.Low = r[0]; l.High = r[1]; l.From = t[0]; l.To = t[1];
            }
            else if (flip)
            {
                l.How = Link.Way.Switch; l.Above = Must(n, "above", 0.6f, -1e6f);
                if (Sided(l, n["above"], l.Above)) l.Above = 0;                  // lifted first, so that a "below" left out does not say the same thing again
                l.Below = n["below"].Num(l.Above); if (l.Below > l.Above) n["below"].Error("must not be higher than \"above\"");
                if (Sided(l, n["below"], l.Below)) l.Below = 0;
            }
            else if (band) l.Steps = Bands(l, n);
            if (n["hold"].Exists) { l.Hold = n["hold"].Num(0, 0, 60); if (!l.Picks) n["hold"].Error("only a link that picks can hold", "give it \"above\" and \"below\", or \"steps\": a link that moves has nothing to wait for"); }
            if (n["toggle"].Exists) { l.Toggle = n["toggle"].Bool(false); if (l.Toggle && l.How != Link.Way.Switch) n["toggle"].Error("only a switch can toggle", "give it \"above\" and \"below\""); }
            if (n["wear"].Exists) { l.Wears = true; l.Wear = Worn(l, n); }
            if (n["with"].Exists) with.Add((l, n["with"])); n.Done(); return l;
        }
        static bool Ring(Link start, Link at, HashSet<Link> seen)
        {
            if (at.With == null) return false;
            foreach (var g in at.With) if (g == start || seen.Add(g) && Ring(start, g, seen)) return true;
            return false;
        }
        static float Must(Node n, string key, float def, float min) { if (!n[key].Exists) n[key].Error("is missing"); return n[key].Num(def, min); }

        /// <summary>Catches a number below 0 where the link says "either". The signal is then read as how far, never which way, so nothing beneath 0 is ever reached: a range, a step or a threshold that goes there is dead, silently. Gives whether it was wrong, so the caller can lift it to 0.</summary>
        static bool Sided(Link l, Node at, float v)
        {
            if (!l.Either || !(v < 0)) return false;
            at.Error($"{v} is below 0, but with \"either\" the signal has no side", "it is read as how far the head is turned, not which way, so nothing below 0 is ever reached");
            return true;
        }

        /// <summary>Where a signal is cut into bands, and how far past a step it must go to change. The hint is one list for both sides, as a head turns both ways.</summary>
        static float[] Bands(Link l, Node n)
        {
            const string shape = "such as \"steps\": [-60, -25, 25, 60]";
            l.How = Link.Way.Steps; var at = n["steps"]; var steps = new List<float>();
            foreach (var it in at.Items()) steps.Add(it.Num(0, -1e6f, 1e6f));
            if (!at.Exists) at.Error("is missing", shape); else if (steps.Count == 0) at.Error("needs at least one number", shape);
            for (int i = 1; i < steps.Count; i++) if (!(steps[i - 1] < steps[i])) { at.Error("the numbers must rise", "each step stands higher than the one before it"); steps[i] = steps[i - 1] + 1; }
            l.Slack = n["slack"].Num(0, 0);
            if (l.Either) { foreach (float s in steps) if (s < 0) { at.Error($"{s} is below 0, but with \"either\" the signal has no side", "list one side only, such as \"steps\": [25, 60]"); break; } }
            else foreach (float s in steps) if (s < 0) l.Rest++;        // the band that holds 0, which the value counts from
            for (int i = 1; i < steps.Count; i++)
                if (2 * l.Slack >= steps[i] - steps[i - 1]) { n["slack"].Warn($"{l.Slack} is as wide as the gap between {steps[i - 1]} and {steps[i]}", "a band that narrow can be stepped over"); break; }
            return steps.ToArray();
        }

        /// <summary>The skin options a link wears, one for each value it can give. Only a link that picks may wear one: a figure is in one skin or the other, never half way between two.</summary>
        static string[] Worn(Link l, Node n)
        {
            var at = n["wear"]; var names = new List<string>();
            foreach (var it in at.Items()) { string s = it.Str(); if (s == null) it.Error("expected the name of a skin option"); names.Add(s ?? ""); }
            if (!l.Picks) { at.Error("only a link that picks can wear a skin", "give it \"steps\", or \"above\" and \"below\""); return null; }
            if (names.Count == 0) { at.Error("names no option", "such as \"wear\": [\"front\", \"quarter\", \"side\"]"); return null; }
            var (min, max) = l.Reach(); int want = (int)(max - min) + 1;
            if (names.Count != want)
            {
                at.Error($"names {names.Count} options, but the link gives {want} values, {min} to {max}",
                    l.How == Link.Way.Switch ? "a switch wears one option while it is off and one while it is on" : "one option for each band, which is one more than there are steps");
                return null;
            }
            return names.ToArray();
        }

        /// <summary>Whether the rig has what a link moves or wears. A switch that only opens others needs nothing of the rig, so it may name nothing in it. Nor need a link that picks,
        /// as it is still told to the host, to change a scene in OBS or play a sound; but a misspelled name looks the same, so that is a warning.</summary>
        static void Fits(Link l, Node n, Rig rig, bool gate)
        {
            if (l.Wears)
            {
                var g = rig.SkinGroups.Find(x => x.Name == l.Name);
                if (g == null) { n.Error($"the rig has no skin group named \"{l.Name}\"", rig.SkinGroups.Count == 0 ? "this rig has no skins" : Names.Hint(l.Name, rig.SkinGroups.Select(x => x.Name)) ?? "groups: " + string.Join(", ", rig.SkinGroups.Select(x => x.Name))); return; }
                if (l.Wear != null) foreach (var w in l.Wear) if (w != "none" && !g.Options.Any(o => o.Name == w)) n["wear"].Error($"\"{l.Name}\" has no option named \"{w}\"", Names.Hint(w, g.Options.Select(o => o.Name)) ?? "options: " + string.Join(", ", g.Options.Select(o => o.Name)));
                return;
            }
            if (!rig.Targets.ContainsKey(l.Name))
            {
                if (gate) return; string near = Names.Hint(l.Name, rig.Targets.Keys);
                if (l.Picks) n.Warn($"the rig has no control or channel named \"{l.Name}\", so it moves nothing and is only told to the host", near ?? "as a gesture for OBS; to move the figure, name one of its controls");
                else n.Error($"the rig has no control or channel named \"{l.Name}\"", near);
                return;
            }
            var c = rig.Controls.Find(x => x.Name == l.Name); if (c == null || l.How == Link.Way.Plain) return; var (min, max) = l.Reach();
            if (min < c.Min - 1e-4f && c.Min != 0 || max > c.Max + 1e-4f) n.Warn($"goes to {min}..{max}, but the range of the control is {c.Min}..{c.Max}", "what is outside is cut off hard");
        }
    }
}
