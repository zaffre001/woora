// A rig as text: where each value stands, so that a part can be shown or changed while comments and layout around it stay.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Woora.Cli
{
    /// <summary>A value and its place in the text. Key is null in a list.</summary>
    sealed class Span
    {
        public string Key, Text; public int From, Start, End; // From: where its key begins, or the value in a list. Text: only for a text
        public char Kind; public Span Parent; public readonly List<Span> Kids = new List<Span>(); // Kind: { [ " or 0
        public Span this[string key] => Kids.Find(k => k.Key == key);
        /// <summary>The name of a part: its key, or the "name" of a layer.</summary>
        public string Name => Key ?? this["name"]?.Text;
        public bool Holds => Kind == '{' || Kind == '[';
    }

    /// <summary>What one part of a rig is called, where it stands and what it names.</summary>
    sealed class Part { public string Section, Name; public Span At; public List<Part> Uses = new List<Part>(), UsedBy = new List<Part>(); public string Path => Section + "." + Name; }

    sealed class Source
    {
        public readonly string Text; public readonly Span Root; public readonly List<string> Comments = new List<string>(); int i;

        /// <summary>Throws FormatException with line and column when the text is not a rig's JSON.</summary>
        public Source(string text) { if (!(Json.Parse(text) is JObj)) throw new FormatException("the document must be an object"); Text = text; Root = Read(null, null, -1); Skip(); }

        // ---- reading. Json.Parse has checked the text, so every bracket has its partner ----
        void Skip()
        {
            while (i < Text.Length)
            {
                if (Text[i] == '/') { int e = CommentEnd(Text, i); Comments.Add(Text.Substring(i, e - i).TrimEnd()); i = e; }
                else if (char.IsWhiteSpace(Text[i]) || Text[i] == '\uFEFF') i++; else return;
            }
        }
        static int CommentEnd(string t, int i) { int e = t[i + 1] == '*' ? t.IndexOf("*/", i + 2, StringComparison.Ordinal) + 2 : t.IndexOf('\n', i); return e < 0 ? t.Length : e; }
        static int StringEnd(string t, int i) { for (i++; t[i] != '"'; i++) if (t[i] == '\\') i++; return i + 1; }
        string Quoted() { int b = i; i = StringEnd(Text, i); return (string)Json.Parse(Text.Substring(b, i - b)); }
        Span Read(Span parent, string key, int from)
        {
            Skip(); var s = new Span { Parent = parent, Key = key, From = from < 0 ? i : from, Start = i }; char c = Text[i];
            if (c == '"') { s.Kind = c; s.Text = Quoted(); }
            else if (c == '{' || c == '[')
            {
                s.Kind = c; i++;
                while (true)
                {
                    Skip(); if (Text[i] == ',') { i++; continue; } if (Text[i] == '}' || Text[i] == ']') { i++; break; }
                    if (c == '[') { s.Kids.Add(Read(s, null, -1)); continue; }
                    int at = i; string k = Quoted(); Skip(); i++; s.Kids.Add(Read(s, k, at)); // i++: the colon
                }
            }
            else while (i < Text.Length && ",]}/".IndexOf(Text[i]) < 0 && !char.IsWhiteSpace(Text[i])) i++;
            s.End = i; return s;
        }

        // ---- lines ----
        int LineStart(int at) => at == 0 ? 0 : Text.LastIndexOf('\n', at - 1) + 1;
        int LineEnd(int at) { int e = Text.IndexOf('\n', at); return e < 0 ? Text.Length : e; }
        public int Line(int at) { int n = 1; for (int k = 0; k < at; k++) if (Text[k] == '\n') n++; return n; }
        static bool Blank(string s) => string.IsNullOrWhiteSpace(s);
        bool First(Span s) => Blank(Text.Substring(LineStart(s.From), s.From - LineStart(s.From)));
        string Indent(int at) { int b = LineStart(at), e = b; while (e < Text.Length && (Text[e] == ' ' || Text[e] == '\t')) e++; return Text.Substring(b, e - b); }
        /// <summary>The start of the comment lines right above, with no empty line between, or of the part itself.</summary>
        int Above(Span s)
        {
            if (!First(s)) return s.From; int a = LineStart(s.From);
            while (a > 0) { int p = LineStart(a - 1); if (!Text.Substring(p, a - p).TrimStart().StartsWith("//", StringComparison.Ordinal)) break; a = p; }
            return a;
        }
        /// <summary>Past the comma after a value, and whether there is one.</summary>
        int Comma(Span s, out bool there)
        {
            int k = s.End; while (k < Text.Length && (char.IsWhiteSpace(Text[k]) || Text[k] == '/')) k = Text[k] == '/' ? CommentEnd(Text, k) : k + 1;
            there = k < Text.Length && Text[k] == ','; return there ? k + 1 : s.End;
        }
        /// <summary>The comment behind a part on its last line, or "". rest is true when nothing else is on that line.</summary>
        string Behind(Span s, out bool rest)
        {
            int c = Comma(s, out bool there), eol = LineEnd(s.End); string t = there && c <= eol ? Text.Substring(s.End, c - 1 - s.End) + Text.Substring(c, eol - c) : Text.Substring(s.End, eol - s.End);
            t = t.Trim(); rest = t.Length == 0 || t.StartsWith("//", StringComparison.Ordinal); return rest ? t : "";
        }
        /// <summary>The lines after the first, less so much of their indent and with this one before it.</summary>
        static string Shift(string t, int less, string indent)
        {
            return string.Join("\n", t.Split('\n').Select((x, n) => { if (n == 0) return x; x = x.TrimEnd('\r'); int k = 0; while (k < less && k < x.Length && (x[k] == ' ' || x[k] == '\t')) k++; return Blank(x) ? "" : indent + x.Substring(k); }));
        }
        /// <summary>The text from a to b as it would stand at the left edge.</summary>
        string Loose(int a, int b) => Shift(Text.Substring(a, b - a), Indent(a).Length, "");
        /// <summary>A value as it would stand at the left edge.</summary>
        public string Value(Span s) => Loose(s.Start, s.End);
        /// <summary>A value that came by itself. Where its lines begin is told by its last one, if that closes it.</summary>
        internal static string Left(string value)
        {
            value = value.Replace("\r", "").Trim().TrimStart('\uFEFF'); string last = value.Substring(value.LastIndexOf('\n') + 1), bare = last.TrimStart(' ', '\t');
            return Shift(value, bare.StartsWith("}", StringComparison.Ordinal) || bare.StartsWith("]", StringComparison.Ordinal) ? last.Length - bare.Length : 0, "");
        }
        /// <summary>A part as it is written, with its comments, moved to the left edge.</summary>
        public string Show(Span s)
        {
            string body = Loose(s.From, s.End), behind = Behind(s, out _), above = Remarks(s);
            return (above.Length == 0 ? "" : above + "\n") + body + (behind.Length == 0 ? "" : "  " + behind);
        }
        string Remarks(Span s) { int a = Above(s); return a >= LineStart(s.From) ? "" : string.Join("\n", Text.Substring(a, LineStart(s.From) - a).TrimEnd().Split('\n').Select(x => x.Trim())); }

        // ---- finding ----
        /// <summary>The value at a path such as clips.idle.tracks.head.rot, layers.hair front.bind or layers[3]. Where names have dots, the longest that fits counts. Null if there is none; then near is the last value on the way and rest what it lacks.</summary>
        public Span Find(string path, out Span near, out string rest) { Span best = Root; string left = path; var s = Go(Root, path, ref best, ref left); near = best; rest = left; return s; }
        Span Go(Span at, string path, ref Span best, ref string left)
        {
            if (path.Length == 0) return at; if (path.Length < left.Length) { best = at; left = path; }
            if (path[0] == '[')
            {
                int e = path.IndexOf(']'); if (e < 0 || at.Kind != '[') return null; string n = path.Substring(1, e - 1), then = path.Substring(e + 1);
                var k = int.TryParse(n, NumberStyles.None, CultureInfo.InvariantCulture, out int x) ? at.Kids.ElementAtOrDefault(x) : at.Kids.Find(y => y.Name == n); return k == null ? null : Go(k, Step(then), ref best, ref left);
            }
            foreach (var k in at.Kids.Where(k => k.Name != null && path.StartsWith(k.Name, StringComparison.Ordinal) && (path.Length == k.Name.Length || path[k.Name.Length] == '.' || path[k.Name.Length] == '[')).OrderByDescending(k => k.Name.Length))
            { var s = Go(k, Step(path.Substring(k.Name.Length)), ref best, ref left); if (s != null) return s; }
            return null;
        }
        static string Step(string s) => s.StartsWith(".", StringComparison.Ordinal) ? s.Substring(1) : s;

        // ---- who names whom ----
        public static readonly string[] Shared = { "bones", "helpers", "chains", "ik", "paths", "warps", "shapes", "controls", "forms", "openings", "lattices" }; // they share one set of names
        static readonly Dictionary<string, char> values = new Dictionary<string, char>(), keys = new Dictionary<string, char>();
        static Source()
        {
            // what stands under a key: B a bone or another of the shared names, C the same with or without a channel, L a layer, F a face
            foreach (var k in "parent bind base chains limb bones bone target aim bend with in swing blink".Split(' ')) values[k] = 'B';
            foreach (var k in "by from".Split(' ')) values[k] = 'C'; foreach (var k in "layers follow squash clip outside show hide behind front".Split(' ')) values[k] = 'L';
            foreach (var k in "zones rotate place".Split(' ')) keys[k] = 'B'; foreach (var k in "drive tracks set".Split(' ')) keys[k] = 'C'; foreach (var k in "vertices upper lower fill inside order".Split(' ')) keys[k] = 'L';
        }
        List<Part> parts;
        public List<Part> Parts()
        {
            if (parts != null) return parts; parts = new List<Part>();
            foreach (var s in Root.Kids) if (s.Kind == '{' || s.Key == "layers" && s.Kind == '[') foreach (var k in s.Kids) if (k.Name != null) parts.Add(new Part { Section = s.Key, Name = k.Name, At = k });
            foreach (var p in parts) { var seen = new HashSet<Part> { p }; Walk(p.At, '\0', true, p.Section, n => { if (n != null && seen.Add(n)) { p.Uses.Add(n); n.UsedBy.Add(p); } }); }
            return parts;
        }
        /// <summary>given: the key of s is a name that somebody gave, not a word of the format.</summary>
        void Walk(Span s, char role, bool given, string section, Action<Part> found)
        {
            if (s.Kind == '"') { if (role != '\0') Say(s.Text, role, found); return; }
            if (s.Kind == '[') { foreach (var k in s.Kids) Walk(k, role, given, section, found); return; }
            if (s.Kind != '{') return; bool options = !given && s.Key == "options" && (section == "skins" || section == "faces"); char names = '\0';
            if (s.Parent.Kind == '[' && Within(s, "order")) names = 'L'; else if (role == 'F') names = 'G'; else if (!given && s.Key != null) keys.TryGetValue(s.Key, out names);
            foreach (var k in s.Kids)
            {
                if (names != '\0') Say(k.Key, names, found); char r = '\0';
                if (options) r = k.Kind == '[' ? 'L' : '\0'; else if (section == "clips" && k.Key == "faces" && s.Parent.Key == "clips") r = 'F'; else if (names == '\0') values.TryGetValue(k.Key, out r);
                Walk(k, r, options || names != '\0', section, found);
            }
        }
        static bool Within(Span s, string key) { for (s = s.Parent; s != null && s.Kind == '['; s = s.Parent) if (s.Key == key) return true; return false; }
        void Say(string text, char role, Action<Part> found)
        {
            if (role == 'F' || role == 'G') { foreach (var p in parts) if (p.Section == "faces" && (role == 'G' ? p.Name == text : p.At["options"]?[text] != null)) found(p); return; }
            foreach (var one in role == 'C' ? text.Split(',') : new[] { text })
            {
                string n = one.Trim(); if (role == 'L') { found(Layer(n)); continue; }
                int dot = role == 'C' ? n.LastIndexOf('.') : -1; if (dot < 0) { found(Named(n)); continue; }
                string channel = n.Substring(dot + 1), of = n.Substring(0, dot); // a bone and a layer may have the same name, but their channels never do
                found(Rig.BoneChannels.Contains(channel) || Rig.ChainChannels.Contains(channel) || channel == "slide" || channel == "spacing" ? Named(of) : Layer(of));
            }
        }
        Part Layer(string n) => parts.Find(p => p.Section == "layers" && p.Name == n);
        /// <summary>One of the shared names, or the chain of a link such as lockR_2.</summary>
        public Part Named(string n)
        {
            var p = Parts().Find(x => x.Name == n && Shared.Contains(x.Section)); if (p != null) return p;
            int u = n.LastIndexOf('_'); return u > 0 && u < n.Length - 1 && n.Skip(u + 1).All(char.IsDigit) ? parts.Find(x => x.Section == "chains" && x.Name == n.Substring(0, u)) : null;
        }

        // ---- changing. Each gives the new text ----
        public string Replace(Span s, string value) => Text.Substring(0, s.Start) + Shift(value, 0, Indent(s.From)) + Text.Substring(s.End);

        /// <summary>The comment lines right above a part, in place of those that are there. Nothing happens to a part that shares its line.</summary>
        public string Remark(Span s, string comments)
        {
            if (!First(s)) return Text; string d = Indent(s.From); return Text.Substring(0, Above(s)) + string.Concat(comments.Split('\n').Select(x => d + x.Trim() + "\n")) + Text.Substring(LineStart(s.From));
        }

        /// <summary>Puts an item at the left edge, "key": value or a value, into an object or a list: right before or right after one that is there, or at the end.</summary>
        public string Insert(Span into, string item, string comments = "", Span before = null, Span after = null)
        {
            string Item(string d) => string.Concat(comments.Split('\n').Where(x => !Blank(x)).Select(x => x.Trim() + "\n" + d)) + Shift(item, 0, d);
            if (into.Kids.Count == 0)
            {
                bool wide = into.Parent == Root || into == Root || comments.Length > 0 || Comments.Count > 0 && Text.IndexOf('/', into.Start, into.End - into.Start) >= 0; string d = Indent(into.From);
                if (!wide) return Text.Substring(0, into.Start + 1) + " " + Shift(item, 0, d) + " " + Text.Substring(into.End - 1);
                return Text.Substring(0, into.End - 1).TrimEnd() + "\n" + d + "  " + Item(d + "  ") + "\n" + d + Text.Substring(into.End - 1);
            }
            if (before != null)
            {
                if (!First(before)) return Text.Substring(0, before.From) + Shift(item, 0, Indent(before.From)) + ", " + Text.Substring(before.From);
                int a = Above(before); string d = Indent(before.From); return Text.Substring(0, a) + d + Item(d) + ",\n" + Text.Substring(a);
            }
            after ??= into.Kids[into.Kids.Count - 1]; bool last = after == into.Kids[into.Kids.Count - 1]; int c = Comma(after, out bool there); string deep = Indent(after.From); Behind(after, out bool rest);
            if (!First(after) || !rest) return Text.Substring(0, after.End) + ", " + Shift(item, 0, deep) + Text.Substring(after.End); // a list on one line
            int eol = Math.Max(LineEnd(after.End), there ? LineEnd(c) : 0); string head = there ? Text.Substring(0, eol) : Text.Substring(0, after.End) + "," + Text.Substring(after.End, eol - after.End);
            return head.TrimEnd('\r') + "\n" + deep + Item(deep) + (last ? "" : ",") + Text.Substring(eol);
        }

        /// <summary>Takes a part out, with its comma and the comments that belong to it.</summary>
        public string Remove(Span s)
        {
            var all = s.Parent.Kids; int n = all.IndexOf(s); Span prev = n > 0 ? all[n - 1] : null, next = n + 1 < all.Count ? all[n + 1] : null; string Cut(int a, int b) => Text.Substring(0, a) + Text.Substring(b);
            if (next != null && LineStart(next.From) <= s.End) return Cut(s.From, next.From);
            Behind(s, out bool rest);
            if (First(s) && rest)
            {
                int a = Above(s), b = Math.Min(Text.Length, LineEnd(Math.Max(s.End, Comma(s, out _))) + 1); string after = Text.Substring(b), before = Text.Substring(0, a);
                if (next == null && prev != null) { int c = Comma(prev, out bool there); if (there) before = before.Remove(c - 1, 1); } return before + after;
            }
            return prev != null ? Cut(prev.End, s.End) : next != null ? Cut(s.From, next.From) : Cut(s.From, s.End);
        }

        /// <summary>A part and its comments, to be put in somewhere else.</summary>
        public (string item, string comments) Take(Span s) { string b = Behind(s, out _), a = Remarks(s); return (Loose(s.From, s.End), a + (a.Length > 0 && b.Length > 0 ? "\n" : "") + b); }
        /// <summary>The comment lines above a part, or "".</summary>
        public string Said(Span s) => Remarks(s);
    }
}
