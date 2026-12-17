// woora convert: turns figures exported from Spine into rigs of their own, one or a whole folder at a time. Nothing of the other formats is left in what it writes.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Woora.Cli
{
    /// <summary>A JSON object to be written, in the order it was filled.</summary>
    sealed class Map : List<(string key, object value)>
    {
        public Map Put(string key, object value) { if (value != null) Add((key, value)); return this; }
        public object this[string key] => this.FirstOrDefault(p => p.key == key).value;
    }

    /// <summary>What a converter fills: the parts of a rig, its pictures, and what could not be taken over.</summary>
    sealed class Converted
    {
        public int W, H;
        public readonly Map Bones = new Map(), Chains = new Map(), Skins = new Map(), Faces = new Map(), Areas = new Map(), Points = new Map(), Shapes = new Map(), Controls = new Map(), Forms = new Map(), Clips = new Map();
        public readonly List<Map> Layers = new List<Map>();
        public readonly Dictionary<string, Picture> Pictures = new Dictionary<string, Picture>();
        /// <summary>Compares the finished rig with the figure it came from: the farthest that any vertex is off, in pixels, and where.</summary>
        public Func<Rig, Map> Compare;
        readonly List<string> lost = new List<string>(); readonly Dictionary<string, List<string>> whose = new Dictionary<string, List<string>>();
        readonly HashSet<string> names = new HashSet<string> { "wind", "gravity" }, layers = new HashSet<string>(), files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Something that the rig does not have or only comes near to. The same thing for several is told once, with the first of their names.</summary>
        public void Lose(string what, string who = null) { if (!whose.TryGetValue(what, out var w)) { whose[what] = w = new List<string>(); lost.Add(what); } if (who != null && !w.Contains(who)) w.Add(who); }
        public List<string> Lost => lost.Select(l => whose[l].Count == 0 ? l : $"{l}: {string.Join(", ", whose[l].Take(6))}{(whose[l].Count > 6 ? $" and {whose[l].Count - 6} more" : "")}").ToList();

        /// <summary>A name that a rig can use: no dots, which lead to channels, and no commas, which part the targets of a track.</summary>
        static string Clean(string s) { s = string.Concat((s ?? "").Select(c => c == '.' || c == ',' ? '_' : c < 32 ? ' ' : c)).Trim(); return s.Length == 0 ? "x" : s; }
        static string Free(HashSet<string> used, string s) { string u = s; for (int k = 2; !used.Add(u); k++) u = $"{s} {k}"; return u; }
        /// <summary>For bones, chains, shapes, controls and forms, which share one set of names.</summary>
        public string Name(string s) => Free(names, Clean(s));
        public string LayerName(string s) => Free(layers, Clean(s));
        /// <summary>Keeps a picture and gives the name of its file. The same key is stored once.</summary>
        public string Picture(string s, Picture p) { string f = Free(files, string.Concat(Clean(s).Select(c => " <>:\"/\\|?*".IndexOf(c) >= 0 ? '_' : c))) + ".png"; Pictures[f] = p; return f; }

        public string Json(string notes)
        {
            var all = new Map().Put("woora", 1).Put("notes", notes).Put("canvas", new[] { W, H }).Put("images", "layers");
            foreach (var (k, m) in new[] { ("bones", Bones), ("chains", Chains) }) if (m.Count > 0) all.Put(k, m);
            all.Put("layers", Layers); foreach (var (k, m) in new[] { ("skins", Skins), ("faces", Faces), ("areas", Areas), ("points", Points), ("shapes", Shapes), ("controls", Controls), ("forms", Forms), ("clips", Clips) }) if (m.Count > 0) all.Put(k, m);
            var b = new StringBuilder(); Text(b, all, 0); return b.Append('\n').ToString();
        }
        /// <summary>Broken into lines down to the single bone, layer, look and track, and no further.</summary>
        static void Text(StringBuilder b, object o, int deep)
        {
            string pad = new string(' ', 2 * deep + 2), end = new string(' ', 2 * deep);
            switch (o)
            {
                case null: b.Append("null"); return;
                case string s: b.Append(Program.Quote(s)); return;
                case bool v: b.Append(v ? "true" : "false"); return;
                case float f: b.Append(Number(f)); return;
                case double d: b.Append(Number((float)d)); return;
                case IFormattable n: b.Append(n.ToString(null, CultureInfo.InvariantCulture)); return;
                case Map m:
                    bool open = deep < 2 || deep < 4 && m.Any(p => p.value is Map || p.value is IEnumerable<Map>) && Long(m); b.Append('{');
                    for (int i = 0; i < m.Count; i++) { if (i > 0) b.Append(open ? "," : ", "); if (open) b.Append('\n').Append(pad); else if (i == 0) b.Append(' '); b.Append(Program.Quote(m[i].key)).Append(": "); Text(b, m[i].value, deep + 1); }
                    if (open) b.Append('\n').Append(end); else if (m.Count > 0) b.Append(' '); b.Append('}'); return;
                case System.Collections.IEnumerable e:
                    var items = e.Cast<object>().ToList(); bool lines = items.Count > 0 && items[0] is Map; b.Append('[');
                    for (int i = 0; i < items.Count; i++) { if (i > 0) b.Append(lines ? "," : items[i] is float || items[i] is int ? "," : ", "); if (lines) b.Append('\n').Append(pad); Text(b, items[i], deep + 1); }
                    if (lines) b.Append('\n').Append(end); b.Append(']'); return;
                default: throw new ArgumentException($"cannot write {o.GetType()}");
            }
        }
        static bool Long(Map m) { int n = 0; void Count(object o) { if (o is Map q) foreach (var (_, v) in q) Count(v); else if (o is System.Collections.IEnumerable e && !(o is string)) foreach (var v in e) Count(v); else n++; } Count(m); return n > 12; }
        static string Number(float f) { if (float.IsNaN(f) || float.IsInfinity(f)) throw new InvalidDataException("a number in the file is too large or not a number"); string s = f.ToString("0.####", CultureInfo.InvariantCulture); return s == "-0" ? "0" : s; }
    }

    static partial class Program
    {
        /// <summary>One figure that was found: what it is, its main file and the folder to write it to.</summary>
        sealed class Found { public string Kind, File, Name; }

        static int Convert(List<string> sources)
        {
            string dir = Opt("o") ?? throw new Fail("convert needs -o <folder>: each figure gets a folder of its own in it"); bool replace = Opt("replace", "0") != "0";
            var found = new List<Found>(); var skipped = new List<object>();
            foreach (var s in sources)
            {
                if (File.Exists(s)) { var f = Recognise(s, out string why); if (f == null) throw new Fail($"{s}: {why ?? "not a figure of Spine"}"); f.Name = NameOf(s); found.Add(f); }
                else if (Directory.Exists(s))
                    foreach (var p in Directory.GetFiles(s, "*", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.Ordinal)) { var f = Recognise(p, out string why); if (f != null) { f.Name = NameOf(p); found.Add(f); } else if (why != null) skipped.Add(new { file = p, why }); }
                else throw new Fail($"no file or folder at {s}");
            }
            // the same skeleton as text and as bytes is one figure
            foreach (var f in found.Where(f => f.File.EndsWith(".skel", StringComparison.OrdinalIgnoreCase)).ToList()) if (found.Any(o => o != f && o.Kind == "spine" && Path.ChangeExtension(o.File, null) == Path.ChangeExtension(f.File, null))) { found.Remove(f); skipped.Add(new { file = f.File, why = "the same figure is there as .json" }); }
            if (found.Count == 0) { Out(new { error = "no figure found. It takes exports of Spine (.json or .skel, with .atlas)", skipped }); return 1; }
            foreach (var g in found.GroupBy(f => f.Name, StringComparer.OrdinalIgnoreCase)) { int k = 1; foreach (var f in g.Skip(1)) f.Name += " " + ++k; }
            var rows = new List<object>(); bool bad = false;
            foreach (var f in found)
            {
                string to = Path.Combine(dir, f.Name);
                try
                {
                    if (File.Exists(Path.Combine(to, "rig.json")) && !replace) throw new Fail("there is a rig.json already. Give another folder, or --replace 1 to write over it");
                    var c = Spine.Convert(f.File); rows.Add(Finish(f, c, to));
                }
                catch (Exception e) when (!(e is OutOfMemoryException)) { bad = true; rows.Add(new { from = f.File, kind = f.Kind, failed = e is Fail || e is InvalidDataException || e is FormatException || e is IOException || e is UnauthorizedAccessException ? e.Message : $"the file is damaged or of a kind that is not known yet ({e.GetType().Name}: {e.Message})" }); }
            }
            Out(new { converted = rows.Count(r => r is Fields), failed = rows.Count(r => !(r is Fields)), figures = rows, skipped }); return bad ? 1 : 0;
        }
        static string NameOf(string file) { string n = Path.GetFileName(file); foreach (var e in new[] { ".json", ".skel.bytes", ".skel" }) if (n.EndsWith(e, StringComparison.OrdinalIgnoreCase)) return n.Substring(0, n.Length - e.Length); return n; }

        /// <summary>What a file is. Null for what is no figure; why says so when it looks like one.</summary>
        static Found Recognise(string path, out string why)
        {
            why = null; string n = Path.GetFileName(path).ToLowerInvariant();
            if (n.EndsWith(".skel") || n.EndsWith(".skel.bytes")) return new Found { Kind = "spine", File = path };
            if (n.EndsWith(".spine")) why = "a project of the Spine editor. Export it as JSON, with an atlas";
            else if (n.EndsWith(".json") && !n.EndsWith("3.json"))
            {
                string head; using (var r = new StreamReader(path)) { var b = new char[4096]; head = new string(b, 0, r.ReadBlock(b, 0, b.Length)); }
                if (!head.Contains("\"skeleton\"") && !head.Contains("\"bones\"") || head.Contains("\"woora\"")) return null;
                try { if (Json.Parse(File.ReadAllText(path)) is JObj o && o.Map.ContainsKey("bones") && o.Map.ContainsKey("slots")) return new Found { Kind = "spine", File = path }; } catch (FormatException) { }
            }
            return null;
        }

        /// <summary>Reads the rig back as a player would, compares it, and only then writes it.</summary>
        static Fields Finish(Found f, Converted c, string to)
        {
            string from = Path.GetFileName(f.File), text = c.Json($"Converted from {from} by woora convert. Bones and clips can be edited as in any rig."); var read = Rig.Load(text, n => c.Pictures[n].Alpha());
            if (!read.Ok) throw new Fail("this figure comes out as a rig with errors, which is a mistake in the converter: " + string.Join("; ", read.Issues.Where(i => i.Level == "error").Take(4)));
            var close = c.Compare?.Invoke(read);
            Directory.CreateDirectory(Path.Combine(to, "layers")); foreach (var p in c.Pictures) Png.Write(Path.Combine(to, "layers", p.Key), p.Value); File.WriteAllText(Path.Combine(to, "rig.json"), text);
            var said = new List<(string, object)> { ("from", f.File), ("kind", f.Kind), ("rig", Path.Combine(to, "rig.json")), ("canvas", new[] { c.W, c.H }), ("bones", read.Bones.Count), ("layers", read.Layers.Count), ("clips", read.Clips.Keys.ToArray()) };
            if (c.Controls.Count > 0) said.Add(("controls", c.Controls.Count)); if (close != null) said.Add(("compared", new Fields { All = close.Select(p => (p.key, p.value)).ToList() })); if (c.Lost.Count > 0) said.Add(("lost", c.Lost)); return new Fields { All = said };
        }
    }
}
