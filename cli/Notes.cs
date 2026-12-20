// Notes: a person looks at the figure on a page of this computer, marks a place and says what should change. Whoever edits the rig reads that and answers.
// The page only shows and asks. Nothing on it writes to the rig.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace Woora.Cli
{
    /// <summary>The notes on one rig: notes/notes.jsonl beside it, one line for each note and each answer, only ever added to, and a picture with the marks for each.</summary>
    sealed class NoteBook
    {
        public sealed class Entry { public int Number; public JObj Line, Answer; public string Text => Line.Map.TryGetValue("text", out var t) ? t as string ?? "" : ""; public string Image => Line.Map.TryGetValue("image", out var t) ? t as string : null; }
        public readonly string Folder; string Log => Path.Combine(Folder, "notes.jsonl");
        public NoteBook(string rig) { Folder = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(rig)), "notes"); }

        public List<Entry> Read()
        {
            var all = new List<Entry>(); if (!File.Exists(Log)) return all; int n = 0;
            foreach (var line in File.ReadAllLines(Log))
            {
                n++; if (line.Trim().Length == 0) continue; JObj o; try { o = Json.Parse(line) as JObj; } catch (FormatException) { o = null; }
                if (o == null) throw new Fail($"{Log}: line {n} is not a note. Mend or delete it");
                if (Number(o, "note") is int i) all.Add(new Entry { Number = i, Line = o });
                else if (Number(o, "done") is int d && all.Find(e => e.Number == d) is Entry e) e.Answer = o;
            }
            return all;
        }
        static int? Number(JObj o, string key) => o.Map.TryGetValue(key, out var v) && v is IConvertible c && !(v is string) && !(v is bool) ? (int?)c.ToDouble(CultureInfo.InvariantCulture) : null;
        /// <summary>Writes a note down and returns its number. png may be null.</summary>
        public int Add(string text, byte[] png, List<(string, object)> where)
        {
            var old = Read(); int n = old.Count == 0 ? 1 : old.Max(e => e.Number) + 1; Directory.CreateDirectory(Folder); string image = null;
            if (png != null) File.WriteAllBytes(Path.Combine(Folder, image = $"{n:0000}.png"), png);
            var all = new List<(string, object)> { ("note", n), ("at", Now()), ("text", text), ("image", image) }; all.AddRange(where); Append(all); return n;
        }
        public void Done(int number, string said)
        {
            var e = Read().Find(x => x.Number == number) ?? throw new Fail($"there is no note {number}"); if (e.Answer != null) throw new Fail($"note {number} is done already");
            Append(new List<(string, object)> { ("done", number), ("at", Now()), ("said", said) });
        }
        static string Now() => DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
        void Append(List<(string, object)> fields) => File.AppendAllText(Log, Program.Line(fields) + "\n", new UTF8Encoding(false));
    }

    static partial class Program
    {
        /// <summary>As Out, on a single line.</summary>
        internal static string Line(List<(string, object)> fields) { var b = new StringBuilder(); Write(b, new Fields { All = fields }, 0); return Regex.Replace(b.ToString(), "\n *", ""); } // a line break inside a text is written as \n

        // ---- woora notes: for who edits the rig ----

        static int NotesCmd(string path)
        {
            if (!File.Exists(path)) throw new Fail($"no file at {path}"); var book = new NoteBook(path);
            if (List("done") is string[] done)
            {
                var numbers = done.Select(d => int.TryParse(d, out int n) ? n : throw new Fail($"--done takes the numbers of notes, got \"{d}\"")).Distinct().ToList(); var all = book.Read();
                foreach (int n in numbers) if (!all.Any(e => e.Number == n && e.Answer == null)) throw new Fail($"there is no open note {n}");
                foreach (int n in numbers) book.Done(n, Opt("say", ""));
            }
            else if (Opt("say") != null) throw new Fail("--say goes with --done <number>");
            var notes = book.Read();
            Out(new { open = notes.Where(e => e.Answer == null).Select(e => new Fields { All = e.Line.Keys.Select(k => (k, k == "image" && e.Image != null ? Path.Combine(book.Folder, e.Image) : Plainly(e.Line.Map[k]))).ToList() }), done = notes.Count(e => e.Answer != null) }); return 0;
        }
        /// <summary>What was read from JSON, as Write takes it.</summary>
        static object Plainly(object v) => v is JObj o ? new Fields { All = o.Keys.Select(k => (k, Plainly(o.Map[k]))).ToList() } : v is List<object> l ? l.Select(Plainly).Select(x => x is double d ? (float)d : x).ToList() : v;

        // ---- woora ask: for who looks at it ----

        const float AskFps = 15; const int MostFrames = 900, MostBytes = 32 << 20;
        sealed class Shot { public string Key; public Skel S; public View V; public readonly List<byte[]> Pngs = new List<byte[]>(); }
        static Shot shot; static int edition; static string broken; static DateTime seen;

        static int Ask(string path)
        {
            Load(path); foreach (var k in new[] { "cut", "grab", "weld", "over" }) if (opt.ContainsKey(k)) throw new Fail($"ask does not take --{k}");
            seen = Touched(); int port = (int)Num("port", 8765, 1024, 65535); var book = new NoteBook(path); book.Read(); string home = $"http://localhost:{port}/"; var web = new HttpListener(); web.Prefixes.Add(home);
            try { web.Start(); } catch (HttpListenerException e) { throw new Fail($"cannot open {home}: {e.Message}. Another page may be open there; try --port {port + 1}"); }
            Out(new { page = home, notes = book.Folder, stop = "Ctrl-C" }); if (Opt("open", "1") != "0") Browse(home);
            while (true)
            {
                var c = web.GetContext();
                try { Answer(c, home, path, book); }
                catch (Exception e) when (e is Fail || e is ArgumentException || e is FormatException || e is InvalidDataException || e is UnauthorizedAccessException) { Reply(c, 400, new { error = e.Message }); }
                catch (Exception e) when (e is IOException || e is HttpListenerException || e is ObjectDisposedException) { try { c.Response.Abort(); } catch (ObjectDisposedException) { } } // the browser has hung up
            }
        }
        static void Browse(string url)
        {
            try { if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); else Process.Start(new ProcessStartInfo(RuntimeInformation.IsOSPlatform(OSPlatform.OSX) ? "open" : "xdg-open", url) { UseShellExecute = false }); }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception || e is InvalidOperationException) { } // the address has been printed
        }

        static void Answer(HttpListenerContext c, string home, string path, NoteBook book)
        {
            string what = c.Request.HttpMethod + " " + c.Request.Url.AbsolutePath;
            switch (what)
            {
                case "GET /": Send(c, 200, "text/html; charset=utf-8", Encoding.UTF8.GetBytes(AskPage)); return;
                case "GET /state": Renew(path); Reply(c, 200, State(book)); return;
                case "GET /frame": Send(c, 200, "image/png", FrameOf(Asked(k => c.Request.QueryString[k]), Whole(c.Request.QueryString["i"]))); return;
                case "GET /picture":
                    var e = book.Read().Find(x => x.Number == Whole(c.Request.QueryString["n"])); string png = e?.Image == null ? null : Path.Combine(book.Folder, Path.GetFileName(e.Image));
                    if (png == null || !File.Exists(png)) { Reply(c, 404, new { error = "no such picture" }); return; }
                    Send(c, 200, "image/png", File.ReadAllBytes(png)); return;
                case "POST /note":
                    // other pages in the same browser can send here too, and must not
                    if (c.Request.Headers["Origin"] != home.TrimEnd('/')) { Reply(c, 403, new { error = "not from this page" }); return; }
                    if (c.Request.ContentLength64 < 0 || c.Request.ContentLength64 > MostBytes) { Reply(c, 413, new { error = "too large" }); return; }
                    string body; using (var r = new StreamReader(c.Request.InputStream, Encoding.UTF8)) body = r.ReadToEnd();
                    Reply(c, 200, new { note = WriteDown(body, path, book) }); return;
            }
            Reply(c, 404, new { error = "nothing here" });
        }
        static void Reply(HttpListenerContext c, int status, object o) { var b = new StringBuilder(); Write(b, o, 0); Send(c, status, "application/json; charset=utf-8", Encoding.UTF8.GetBytes(b.ToString())); }
        static void Send(HttpListenerContext c, int status, string type, byte[] body)
        {
            var r = c.Response; r.StatusCode = status; r.ContentType = type; r.Headers["Cache-Control"] = "no-store"; r.Headers["X-Content-Type-Options"] = "nosniff"; r.ContentLength64 = body.Length; r.OutputStream.Write(body, 0, body.Length); r.Close();
        }
        static int Whole(string s) => int.TryParse(s, out int n) && n >= 0 ? n : throw new Fail("a number is missing");

        /// <summary>When the rig, its pictures or its outfits were last written.</summary>
        static DateTime Touched()
        {
            string dir = Path.GetDirectoryName(Path.GetFullPath(file)); var files = rig.Layers.Select(l => l.File ?? l.Image).Where(i => i != null).Distinct().Select(i => OutfitFile(i) ?? Path.Combine(dir, imagesDir, i)).Append(file).Concat(List("with") ?? new string[0]);
            return files.Max(f => File.GetLastWriteTimeUtc(f));
        }
        /// <summary>Reads the rig again once somebody has changed it. While it has errors the last good one stays on the page.</summary>
        static void Renew(string path)
        {
            var now = Touched(); if (now == seen) return; seen = now; var (r, d, p, i) = (rig, raster, pics, imagesDir); pics = new Dictionary<string, Picture>(); string wrong = null;
            try { Load(path, false); if (!rig.Ok) wrong = rig.Issues.First(x => x.Level == "error").ToString(); }
            catch (Exception e) when (e is Fail || e is ArgumentException || e is FormatException || e is IOException || e is InvalidDataException || e is UnauthorizedAccessException) { wrong = e.Message; }
            if ((broken = wrong) != null) { (rig, raster, pics, imagesDir) = (r, d, p, i); return; }
            seen = Touched(); shot = null; edition++;
        }
        static object State(NoteBook book) => new
        {
            name = Path.GetFileName(Path.GetDirectoryName(Path.GetFullPath(file))), edition, broken, fps = AskFps,
            clips = rig.Clips.Values.Select(c => new { name = c.Name, frames = Frames(c), loop = c.Loop }),
            wear = rig.SkinGroups.Where(g => !(g is FaceGroup)).Select(Pickable), face = rig.FaceGroups.Select(Pickable),
            controls = rig.Controls.Where(c => !c.Name.Contains('.')).Select(c => new { name = c.Name, min = c.Min, max = c.Max }),
            notes = book.Read().Select(e => new { n = e.Number, text = e.Text, image = e.Image != null, clip = e.Line.Map.TryGetValue("clip", out var k) ? k as string : null, frame = e.Line.Map.TryGetValue("frame", out var f) ? Plainly(f) : 0, done = e.Answer != null, said = e.Answer != null && e.Answer.Map.TryGetValue("said", out var s) ? s as string : null }).ToList()
        };
        static object Pickable(SkinGroup g) => new { name = g.Name, usual = Usual(g).Name, options = Choices(g).Select(o => o.Name).ToList() };
        static int Frames(Clip c) => Math.Max(1, Math.Min(MostFrames, (int)MathF.Round(c.Length * AskFps)));

        /// <summary>What to show, as the options of the command line: clip, wear, face and set.</summary>
        static Dictionary<string, string> Asked(Func<string, string> value) => new[] { "clip", "wear", "face", "set" }.Where(k => !string.IsNullOrEmpty(value(k))).ToDictionary(k => k, k => value(k));
        static Skel Start(Dictionary<string, string> look)
        {
            foreach (var k in new[] { "clip", "wear", "face", "set" }) if (look.TryGetValue(k, out var v)) opt[k] = v; else opt.Remove(k);
            var s = Posed(false); s.Settle(); return s;
        }
        static View AskView() => Frame(Math.Min(720, 900f * rig.Width / rig.Height));
        static int Last(Dictionary<string, string> look) => look.ContainsKey("clip") ? Frames(rig.Clips[ClipOf(look)]) - 1 : 0;
        static string ClipOf(Dictionary<string, string> look) => rig.Clips.ContainsKey(look["clip"]) ? look["clip"] : throw new Fail($"no clip named \"{look["clip"]}\"");

        /// <summary>Picture i of a clip. They are drawn in order, as springs remember, and kept until something else is asked for.</summary>
        static byte[] FrameOf(Dictionary<string, string> look, int i)
        {
            if (i > Last(look)) throw new Fail("the clip is not that long"); string key = string.Join("\n", look.Select(p => p.Key + "=" + p.Value));
            if (shot == null || shot.Key != key) shot = new Shot { Key = key, S = Start(look), V = AskView() };
            while (shot.Pngs.Count <= i) { if (shot.Pngs.Count > 0) shot.S.Update(1 / AskFps); shot.Pngs.Add(Png.Bytes(raster.Draw(shot.S, shot.V, Bg()))); }
            return shot.Pngs[i];
        }

        /// <summary>Writes down what the page sent: the text, the picture with the marks on it, and what the marks lie on.</summary>
        static int WriteDown(string body, string path, NoteBook book)
        {
            var o = Json.Parse(body) as JObj ?? throw new Fail("not a note"); string text = (Field(o, "text") ?? "").Trim(); if (text.Length == 0) throw new Fail("the note says nothing"); if (text.Length > 4000) throw new Fail("the note is too long");
            var look = Asked(k => Field(o, k)); int i = Whole(Field(o, "i")); if (i > Last(look)) throw new Fail("the clip is not that long");
            byte[] png = null; const string head = "data:image/png;base64,"; if (Field(o, "picture") is string p) { if (!p.StartsWith(head, StringComparison.Ordinal)) throw new Fail("the picture is not a PNG"); png = System.Convert.FromBase64String(p.Substring(head.Length)); if (png.Length < 8 || png[0] != 137 || png[1] != 80) throw new Fail("the picture is not a PNG"); }
            var s = Start(look); for (int f = 0; f < i; f++) s.Update(1 / AskFps); var v = AskView(); var marks = new List<object>();
            foreach (var m in o.Map.TryGetValue("marks", out var ms) && ms is List<object> list ? list : new List<object>())
            {
                var at = (m as List<object> ?? throw new Fail("a mark is a list of places")).Select(x => x is double or float or int or long ? System.Convert.ToSingle(x) : throw new Fail("a mark is a list of places")).ToArray(); if (at.Length < 2 || at.Length % 2 > 0) throw new Fail("a mark is a list of places");
                for (int k = 0; k < at.Length; k += 2) { at[k] = v.X + at[k] * v.W; at[k + 1] = v.Y + at[k + 1] * v.H; }
                marks.Add(Marked(s, at));
            }
            float t = i / AskFps; var where = new List<(string, object)>(); foreach (var k in look) where.Add((k.Key, k.Value)); if (look.ContainsKey("clip")) { where.Add(("t", t)); where.Add(("frame", i)); }
            where.Add(("marks", marks)); string Quoted(string x) => "\"" + x.Replace("\"", "\\\"") + "\"";
            where.Add(("see", $"woora view {Quoted(path)}{string.Concat(look.Select(k => $" --{k.Key} {Quoted(k.Value)}"))}{string.Concat(new[] { "with", "tuck", "crop" }.Where(opt.ContainsKey).Select(k => $" --{k} {Quoted(opt[k])}"))}{(look.ContainsKey("clip") ? $" --t {t:0.###}" : "")} --show bones,names"));
            return book.Add(text, png, where);
        }

        /// <summary>What a mark lies on, in canvas pixels as the figure stands: its box, the layers seen there, those that fill most of it first, and what moves them. A line that comes back to its start means what it goes round, any other what it crosses.</summary>
        internal static object Marked(Skel s, float[] at)
        {
            var (box, layers, bones) = Under(s, at); return new { box, layers, bones };
        }
        internal static (float[] box, List<string> layers, List<string> bones) Under(Skel s, float[] at)
        {
            int n = at.Length / 2; float x0 = float.MaxValue, y0 = x0, x1 = float.MinValue, y1 = x1; for (int i = 0; i < n; i++) { x0 = Math.Min(x0, at[2 * i]); x1 = Math.Max(x1, at[2 * i]); y0 = Math.Min(y0, at[2 * i + 1]); y1 = Math.Max(y1, at[2 * i + 1]); }
            var places = new List<(float x, float y)>(); float Far(float dx, float dy) => MathF.Sqrt(dx * dx + dy * dy);
            if (n > 4 && Far(at[0] - at[2 * n - 2], at[1] - at[2 * n - 1]) < 0.3f * Far(x1 - x0, y1 - y0))
                for (int j = 0; j < 14; j++) for (int i = 0; i < 14; i++)
                    {
                        float x = x0 + (i + 0.5f) * (x1 - x0) / 14, y = y0 + (j + 0.5f) * (y1 - y0) / 14; bool inside = false;
                        for (int a = 0, b = n - 1; a < n; b = a++) if (at[2 * a + 1] > y != at[2 * b + 1] > y && x < (at[2 * b] - at[2 * a]) * (y - at[2 * a + 1]) / (at[2 * b + 1] - at[2 * a + 1]) + at[2 * a]) inside = !inside;
                        if (inside) places.Add((x, y));
                    }
            if (places.Count == 0) { int step = Math.Max(1, n / 100); for (int i = 0; i < n; i += step) places.Add((at[2 * i], at[2 * i + 1])); }
            var hits = new Dictionary<Layer, int>(); var front = s.DrawOrder.Reverse().Select(i => s.Rig.Layers[i]).Where(l => s.Alpha(l) > 0.02f).ToList(); var pull = new Dictionary<string, float>();
            foreach (var (x, y) in places)
            {
                if (!(front.Find(q => s.Covers(q.Name, x, y)) is Layer l)) continue; hits[l] = hits.TryGetValue(l, out int k) ? k + 1 : 1;
                var v = s.Vertices(l); int near = 0; for (int i = 1; i < l.Count; i++) if (Far(v[2 * i] - x, v[2 * i + 1] - y) < Far(v[2 * near] - x, v[2 * near + 1] - y)) near = i; // one drawing may hang on many bones, and only those here matter
                for (int i = 4 * near; i < 4 * near + 4; i++) if (l.Weight[i] > 0.001f) { var b = s.Rig.Bones[l.BoneIx[i]]; string name = b.Chain?.Name ?? b.Name; pull[name] = l.Weight[i] + (pull.TryGetValue(name, out float w) ? w : 0); }
            }
            float all = pull.Values.Sum(); var moved = pull.Where(p => p.Value > 0.05f * all).OrderByDescending(p => p.Value).Select(p => p.Key).ToList();
            var most = hits.OrderByDescending(h => h.Value).ThenBy(h => front.IndexOf(h.Key)).Select(h => h.Key).Take(6).ToList();
            return (new[] { R(x0), R(y0), R(x1 - x0), R(y1 - y0) }, most.Select(l => l.Name).ToList(), moved);
        }
    }
}
