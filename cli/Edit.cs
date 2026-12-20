// woora get and set: one part of a rig at a time, for who edits it. Neither changes how the rest of the file is written.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Woora.Cli
{
    /// <summary>One change: a value for a path, or nothing to take it out. Comments, if any, go above it.</summary>
    sealed class Edit { public string Path, Value, Comments = ""; }

    static partial class Program
    {
        static Source Open(string path, out string text)
        {
            if (!File.Exists(path)) throw new Fail($"no file at {path}"); text = File.ReadAllText(path);
            try { return new Source(text); } catch (FormatException e) { throw new Fail($"{path} is not valid JSON: {e.Message}"); }
        }

        // ---- get ----
        static int Get(string path, List<string> wanted) { var s = Open(path, out _); Console.WriteLine(wanted.Count == 0 ? Contents(s) : string.Join("\n\n", wanted.SelectMany(w => Places(s, w)).Distinct().Select(x => Describe(s, x)))); return 0; }

        /// <summary>The names of everything in a rig, a line for each section.</summary>
        internal static string Contents(Source s)
        {
            var b = new StringBuilder();
            foreach (var k in s.Root.Kids)
            {
                var names = s.Parts().Where(p => p.At.Parent == k).Select(p => p.Name).ToList();
                b.Append(b.Length == 0 ? "" : "\n").Append(k.Key).Append(": ").Append(names.Count > 0 ? (k.Key == "layers" ? "(back to front) " : "") + string.Join(", ", names) : s.Text.Substring(k.Start, k.End - k.Start));
            }
            return b.ToString();
        }

        /// <summary>The values that a path or a bare name means. A bare name may mean several, such as a bone and a layer.</summary>
        internal static List<Span> Places(Source s, string wanted)
        {
            var at = s.Find(wanted, out var near, out string rest); if (at != null) return new List<Span> { at };
            var found = new List<Span>(); if (near == s.Root) foreach (var k in s.Root.Kids.Where(k => k.Kind == '{' || k.Key == "layers")) { var x = s.Find(k.Key + "." + wanted, out _, out _); if (x != null) found.Add(x); }
            if (found.Count == 0 && near == s.Root && s.Named(wanted) is Part chain) found.Add(chain.At);
            if (found.Count == 0) throw new Fail(Lost(s, wanted, near, rest)); return found;
        }
        static string Lost(Source s, string wanted, Span near, string rest)
        {
            var names = (near == s.Root ? s.Root.Kids.Select(k => k.Key).Concat(s.Parts().Select(p => p.Name)) : near.Kids.Select(k => k.Name)).Where(n => n != null).ToList(); string hint = Names.Hint(rest, names) ?? (rest.IndexOf('.') > 0 ? Names.Hint(rest.Substring(0, rest.IndexOf('.')), names) : null);
            string where = near == s.Root ? "this file" : PathOf(near);
            return $"there is no \"{rest}\" in {where}" + (hint != null ? $": {hint}" : near == s.Root ? ". Without a name, woora get lists all names" : near.Kind == '[' ? $", which is a list of {near.Kids.Count}, counted from [0]" : names.Count > 0 ? $", which has {string.Join(", ", names)}" : "");
        }
        internal static string PathOf(Span s)
        {
            if (s.Parent == null) return ""; string up = PathOf(s.Parent); if (s.Parent.Kind == '[' && !(up == "layers" && s.Name != null)) return $"{up}[{s.Parent.Kids.IndexOf(s)}]";
            return up.Length == 0 ? s.Name : up + "." + s.Name;
        }
        /// <summary>A value as it is written, and for a part the names of what it uses and what uses it.</summary>
        internal static string Describe(Source s, Span at)
        {
            if (at.Parent == null) return s.Text.TrimEnd(); var part = s.Parts().Find(p => p.At == at); string path = PathOf(at);
            var b = new StringBuilder($"{path}  (line {s.Line(at.From)}{(path.StartsWith("layers.") && part != null ? $", {at.Parent.Kids.IndexOf(at) + 1} of {at.Parent.Kids.Count} from the back" : "")})\n").Append(s.Show(at)); if (part == null) return b.ToString();
            if (part.Uses.Count > 0) b.Append("\nuses: ").Append(Grouped(part.Uses)); b.Append("\nused by: ").Append(part.UsedBy.Count > 0 ? Grouped(part.UsedBy) : "nothing"); return b.ToString();
        }
        static string Grouped(IEnumerable<Part> parts) => string.Join("; ", parts.GroupBy(p => p.Section).Select(g => g.Key + " " + string.Join(", ", g.Select(p => p.Name))));

        // ---- set ----
        static int SetCmd(string path, List<string> args)
        {
            string front = Opt("front"), behind = Opt("behind"), from = Opt("edits"); if (front != null && behind != null) throw new Fail("use --front or --behind, not both"); var edits = new List<Edit>(); var moves = new List<string>();
            if (from != null)
            {
                if (args.Count > 0) throw new Fail("give the changes on the command line or with --edits, not both"); string doc;
                if (from == "-") using (var r = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false))) doc = r.ReadToEnd(); else { if (!File.Exists(from)) throw new Fail($"--edits: no file at {from}"); doc = File.ReadAllText(from); }
                edits = Edits(doc);
            }
            else if (args.Count == 1 && (front ?? behind) != null) moves = args;
            else if (args.Count == 0 || args.Count % 2 != 0) throw new Fail("set needs pairs of a path and a value: woora set rig.json bones.head.at \"[320, 90]\" clips.old remove. Longer ones come with --edits file.json, or --edits - from the standard input");
            else for (int i = 0; i < args.Count; i += 2) edits.Add(new Edit { Path = args[i], Value = args[i + 1] == "remove" ? null : Valid(args[i], args[i + 1]) });

            Open(path, out string old); if (IsOutfit(old)) throw new Fail($"{path} is an outfit file, which can be checked only with its rig. Edit it as text and run woora check rig.json --with {path}");
            bool crlf = old.Contains("\r\n") && !Regex.IsMatch(old, "(?<!\r)\n"); string text = crlf ? old.Replace("\r\n", "\n") : old; var first = new Source(text); var report = new EditLog();
            text = Apply(text, edits, moves, front, behind, report); var now = new Source(text);

            var was = Problems(path, old); var left = was.GroupBy(Key).ToDictionary(g => g.Key, g => g.Count()); var fresh = new List<Issue>();
            foreach (var i in Problems(path, text)) if (left.TryGetValue(Key(i), out int n) && n > 0) left[Key(i)] = n - 1; else fresh.Add(i);
            bool ok = fresh.All(i => i.Level != "error"), same = text == (crlf ? old.Replace("\r\n", "\n") : old); var said = new List<(string, object)> { ("ok", ok), ("saved", ok && !same) }; if (ok && same) said.Add(("note", "the rig is like this already"));
            if (ok)
            {
                if (!same) { bool mark; using (var f = File.OpenRead(path)) mark = f.ReadByte() == 0xEF; File.WriteAllText(path, crlf ? text.Replace("\n", "\r\n") : text, new UTF8Encoding(mark)); }
                foreach (var (name, list) in new[] { ("changed", report.Changed), ("added", report.Added), ("removed", report.Removed), ("moved", report.Moved) }) if (list.Count > 0 && !same) said.Add((name, list));
                var gone = first.Comments.ToList(); foreach (var c in now.Comments) gone.Remove(c); if (gone.Count > 0) said.Add(("commentsGone", gone));
            }
            else
            {
                said.Add(("note", "nothing was written, as the rig would have new errors. Changes that need each other go in one call"));
                var users = first.Parts().Where(p => report.Removed.Contains(p.Path)).SelectMany(p => p.UsedBy.Where(u => !report.Removed.Contains(u.Path) && !report.Changed.Any(c => c == u.Path || c.StartsWith(u.Path + "."))).Select(u => $"{p.Path} is used by {u.Path}")).ToList(); if (users.Count > 0) said.Add(("stillUsed", users));
            }
            int before = was.Count(i => i.Level == "error"); if (before > 0) said.Add(("errorsBefore", before)); if (fresh.Count > 0) said.Add(("issues", fresh.Take(Most).Select(Show).ToList())); if (fresh.Count > Most) said.Add(("moreIssues", fresh.Count - Most));
            Out(new Fields { All = said }); return ok ? 0 : 1;
        }
        const int Most = 20; // without its root, every bone of a rig has an error
        static string Key(Issue i) => i.Level + Regex.Replace(i.Path + "\n" + i.Message, @"\[\d+\]", "[]"); // a layer put in before others changes their numbers
        static List<Issue> Problems(string path, string text) { file = path; imagesDir = Field(Document(text), "images") ?? ""; return Rig.Load(text, i => Pic(i).Alpha()).Issues; }

        internal sealed class EditLog { public List<string> Changed = new List<string>(), Added = new List<string>(), Removed = new List<string>(), Moved = new List<string>(); }

        static string Valid(string path, string value)
        {
            try { Json.Parse(value); } catch (FormatException e) { throw new Fail($"the value for {path} is not valid JSON: {e.Message}. Give the value alone, without its key; a text needs its quotes, which a shell may take away: --edits - reads changes from the standard input"); }
            return Source.Left(value);
        }
        /// <summary>Changes as an object of path: value, and under "remove" a list of paths. Comment lines above a path go above its part.</summary>
        internal static List<Edit> Edits(string doc)
        {
            Source s; try { s = new Source(doc.Replace("\r\n", "\n")); } catch (FormatException e) { throw new Fail($"--edits is not valid JSON: {e.Message}. It is an object such as {{ \"bones.head.at\": [320, 90], \"remove\": [\"clips.old\"] }}"); }
            var all = new List<Edit>();
            foreach (var k in s.Root.Kids)
                if (k.Key != "remove") all.Add(new Edit { Path = k.Key, Value = s.Value(k), Comments = s.Said(k) });
                else if (k.Kind != '[' || k.Kids.Any(x => x.Kind != '"')) throw new Fail("--edits: \"remove\" is a list of paths"); else all.AddRange(k.Kids.Select(x => new Edit { Path = x.Text }));
            if (all.Count == 0) throw new Fail("--edits names no change"); return all;
        }

        /// <summary>The text after the edits, in the order written. Layers among them go in front of or behind another one.</summary>
        internal static string Apply(string text, List<Edit> edits, List<string> moves, string front, string behind, EditLog report)
        {
            var layers = new List<string>();
            foreach (var e in edits)
            {
                var s = new Source(text); var at = s.Find(e.Path, out var near, out string rest);
                if (at == null && near == s.Root) // a name without its section
                {
                    var bare = s.Root.Kids.Where(k => k.Kind == '{' || k.Key == "layers").Select(k => s.Find(k.Key + "." + e.Path, out _, out _)).Where(x => x != null).ToList();
                    if (bare.Count > 1) throw new Fail($"\"{e.Path}\" may be {string.Join(" or ", bare.Select(PathOf))}: write which"); if (bare.Count == 1) at = bare[0];
                }
                if (at != null && at.Parent == null) throw new Fail("name the part to change");
                if (e.Value == null)
                {
                    if (at == null) throw new Fail(Lost(s, e.Path, near, rest)); report.Removed.Add(PathOf(at)); text = s.Remove(at); continue;
                }
                bool layer = at != null ? at.Parent.Key == "layers" && at.Parent.Parent == s.Root : near.Key == "layers" && near.Parent == s.Root; string value = e.Value;
                if (layer && !rest.StartsWith("[", StringComparison.Ordinal)) value = Called(value, at?.Name ?? rest, at == null);
                if (at != null)
                {
                    string path = PathOf(at); report.Changed.Add(path); if (layer) layers.Add(Field(Document(value), "name") ?? at.Name); text = s.Replace(at, value);
                    if (e.Comments.Length > 0) { var t = new Source(text); var there = t.Find(path, out _, out _); if (there != null) text = t.Remark(there, e.Comments); } continue;
                }
                if (near == s.Root)
                {
                    int dot = rest.IndexOf('.'); string section = dot < 0 ? rest : rest.Substring(0, dot);
                    if (!Sections.Contains(section)) throw new Fail(Lost(s, e.Path, near, rest) + ". A new part is named with its section: bones.hat");
                    if (dot > 0) { text = s.Insert(s.Root, Quote(section) + ": " + (section == "layers" ? "[]" : "{}")); s = new Source(text); near = s.Root[section]; rest = rest.Substring(dot + 1); if (section == "layers") { layer = true; value = Called(value, rest, true); } }
                }
                if (!near.Holds) throw new Fail($"{PathOf(near)} is a single value and has no \"{rest}\" in it");
                if (near.Kind == '[' && !layer) { if (rest != $"[{near.Kids.Count}]") throw new Fail(Lost(s, e.Path, near, rest) + $". [{near.Kids.Count}] adds to its end"); text = s.Insert(near, value, e.Comments); }
                else
                {
                    if (rest.IndexOf('[') >= 0 && rest.EndsWith("]") || rest.IndexOf('.') >= 0 && !Dotted.Contains(near.Key)) throw new Fail(Lost(s, e.Path, near, rest)); if (layer) layers.Add(rest);
                    text = s.Insert(near, layer ? value : Quote(rest) + ": " + value, e.Comments);
                }
                string name = PathOf(near); report.Added.Add(near.Kind == '[' && !layer ? name + rest : name.Length == 0 ? rest : name + "." + rest);
            }
            foreach (var m in moves) { var s = new Source(text); var at = s.Find(m, out _, out _) ?? s.Find("layers." + m, out var near, out string rest) ?? throw new Fail(Lost(s, "layers." + m, near, rest)); if (at.Parent?.Key != "layers") throw new Fail($"{PathOf(at)} is not a layer, so it has no place in the drawing order"); layers.Add(at.Name); }
            string by = front ?? behind; if (by == null) return text; if (layers.Count == 0) throw new Fail("--front and --behind place layers, and no layer is set");
            foreach (var n in layers.Distinct())
            {
                if (n == (front ?? behind)) throw new Fail($"layer \"{n}\" cannot be placed next to itself"); var s = new Source(text); Span Of(string name) => s.Root["layers"].Kids.Find(k => k.Name == name);
                if (Of(by) == null) throw new Fail($"no layer named \"{by}\". {Names.Hint(by, s.Root["layers"].Kids.Select(k => k.Name).Where(x => x != null))}");
                var (item, comments) = s.Take(Of(n)); s = new Source(s.Remove(Of(n))); text = front != null ? s.Insert(s.Root["layers"], item, comments, after: Of(by)) : s.Insert(s.Root["layers"], item, comments, before: Of(by));
                if (front != null) by = n; if (!report.Added.Contains("layers." + n)) report.Moved.Add("layers." + n);
            }
            return text;
        }
        static readonly string[] Sections = Source.Shared.Concat(new[] { "layers", "hair", "skins", "faces", "areas", "points", "clips", "images", "notes" }).ToArray();
        static readonly string[] Dotted = { "tracks", "drive", "set" }; // their keys are channels, such as head.rot
        /// <summary>The value of a layer with its name in it.</summary>
        static string Called(string value, string name, bool isNew)
        {
            if (!(Json.Parse(value) is JObj o)) throw new Fail($"layer \"{name}\" must be an object"); string has = Field(o, "name"); if (has == null && !o.Map.ContainsKey("name")) { int b = new Source(value).Root.Start + 1; return value.Substring(0, b) + " \"name\": " + Quote(name) + (o.Keys.Count > 0 ? "," : " ") + value.Substring(b); }
            if (isNew && has != name) throw new Fail($"the path says layer \"{name}\" and the value \"{has}\""); return value;
        }
    }
}
