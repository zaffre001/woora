// woora: make, check and draw woora rigs from the command line. Results are JSON on stdout.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Woora.Vtuber;

namespace Woora.Cli
{
    sealed class Fail : Exception { public Fail(string m) : base(m) { } }

    static partial class Program
    {
        const string Help = @"woora <command> <rig.json> [options]

  import <file.psd | folder of PNGs> -o <folder>   write layer PNGs and a starter rig
  convert <file | folder> ... -o <folder>          turn exports of Spine (.json, .skel) into rigs,
                                                   all that are in the folder at once; --replace 1 writes over earlier ones
  review <rig>  [--clip a,b]                       check, range, sheet, trace and shake in one go: one report, one
                                                   picture -> review.png
  diff   <before> <after>  [--clip a,b]            what looks or moves differently, and what does not -> diff.png
  match  <rig> <original.png>                      the figure at rest beside the picture it was made from: where it lost
                                                   detail, has another colour or a hole -> match.png
  check  <rig>                                     format errors and rigging problems
  info   <rig>                                     names, channels, ranges
  get    <rig>  [head ""hair front"" clips.idle]     parts as they are written, what they use and what uses them.
                                                   Without a name: the names of everything in the rig
  set    <rig>  clips.idle.length 8 bones.x remove change, add or take out parts, and write the file only if that
                [--edits e.json | --edits -]       makes no new errors. Values are JSON
                [--front layer | --behind layer]   where the layers among them go
  view   <rig>  [--set a=1,b=2] [--clip c --t s]   one pose            -> view.png
  range  <rig>  [--only a,b]                       each control, and each shape without one, at min, half and max -> range.png
  forms  <rig>  [--only a,b]                       every look of each form on its grid -> forms.png
  sheet  <rig>  --clip c [--frames 12]             a clip laid out     -> sheet.png
  trace  <rig>  --clip c [--points a,b] [--gain 4] paths, speeds, loop seam -> trace.png
  shake  <rig>  [--frames 6] [--clip c --t s]      step, hop and tilt the whole figure: how far hair lags, stretches,
                                                   how often it swings back, how soon it rests -> shake.png
  video  <rig>  --clip c [--fps 30] [--loops 1]    .mp4, .gif, .webm (transparent) or folder/ of PNGs
  follow <rig>  --take t.json [--map follow.json]  a face (take) on the figure: a contact sheet, or a video of the
                [--frames 12] [--fps 30] [-o f.png]  take's length (.mp4, .gif, .webm or folder/), and what each control did -> follow.png
  looks  <rig>                                     every outfit and every face side by side -> looks.png
  ask    <rig>  [--port 8765] [--open 0]           a page on this computer where a person plays the figure, marks a place and
                                                   says what should change -> notes/ beside the rig
  notes  <rig>  [--done 2 --say ""what changed""]    the notes still open, with the layers and bones under each mark; or answer one
  atlas  <rig>  [-o folder] [--max 4096] [--pad 4] all layers on as few pages as possible; --pot 0 packs tighter,
                                                   but Unity then leaves the page uncompressed.
                                                   An outfit file in place of the rig is packed by itself
  pack   <rig>  [-o hero.woora] [--map follow.json]  the whole figure in one file, with the follow.json beside it: a model
                [--crop x,y,w,h]                   for the streaming page. --crop is the part it shows at first

Shared options
  -o <path>            output file
  --crop x,y,w,h       part of the canvas, in picture pixels
  --size <px>          output width (per cell for review, diff, range, forms, sheet, shake and looks)
  --bg <rrggbb|none>   background, default ffffff
  --layers a,b         draw only these layers      --hide a,b   leave these out
  --with gown.json,hat.json                        outfit files to add to the rig, for every command that reads one
  --wear outfit=casual,hat=none                    what to wear, put on in this order
  --tuck top=in                                    a top inside the trousers or the skirt, or top=over them
  --cut ""hair:100,300,250,310""                     view, sheet, video: cut a layer along x,y,x,y. --after 0.3: what came off has fallen for so long
  --weld ""cuff:hand""                                view, sheet, video: one layer stays on another where they meet now. ""cuff:hand:40"": only 40 pixels around
  --grab ""hair:300,500,400,450""                    view, sheet, video: pull a layer from x,y to x,y. --drop back lets go, --drop keep leaves it bent
  --face smile         the expression, or one for each group: eyes=wink,mouth=smile
  --over wave,nod:add  clips on the lanes above --clip, lowest first; :add adds to what is below instead of covering it
  --show bones,names,grid,mesh,volume,ik,paths,helpers,areas,vertices,forms   overlays (view, video)
  --hit x,y            name the area at this place of the canvas (view)";

        static Dictionary<string, string> opt = new Dictionary<string, string>();
        static readonly string[] Known = { "o", "set", "clip", "t", "only", "frames", "points", "gain", "fps", "loops", "crop", "size", "bg", "layers", "hide", "show", "wear", "tuck", "cut", "weld", "grab", "drop", "after", "face", "max", "pad", "pot", "over", "hit", "with", "replace", "take", "map", "port", "open", "done", "say", "edits", "front", "behind" };

        internal static int Main(string[] argv)
        {
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            Console.OutputEncoding = new UTF8Encoding(false);
            try
            {
                var pos = new List<string>();
                for (int i = 0; i < argv.Length; i++)
                {
                    if (argv[i].Length > 1 && argv[i][0] == '-' && !char.IsDigit(argv[i][1]))
                    {
                        string k = argv[i].TrimStart('-'); if (k == "help" || k == "h") { Console.WriteLine(Help); return 0; }
                        if (!Known.Contains(k)) throw new Fail($"unknown option {argv[i]}. {Names.Hint(k, Known)}");
                        if (i + 1 >= argv.Length) throw new Fail($"{argv[i]} needs a value"); opt[k] = argv[++i];
                    }
                    else pos.Add(argv[i]);
                }
                if (pos.Count < 2) { Console.WriteLine(Help); return pos.Count == 0 ? 0 : 2; }
                switch (pos[0])
                {
                    case "import": return Import(pos[1]);
                    case "convert": return Convert(pos.Skip(1).ToList());
                    case "check": return Check(pos[1]);
                    case "info": return Info(pos[1]);
                    case "get": return Get(pos[1], pos.Skip(2).ToList());
                    case "set": return SetCmd(pos[1], pos.Skip(2).ToList());
                    case "view": return ViewCmd(pos[1]);
                    case "range": return Range(pos[1]);
                    case "forms": return FormsCmd(pos[1]);
                    case "sheet": return Sheet(pos[1]);
                    case "trace": return Trace(pos[1]);
                    case "shake": return ShakeCmd(pos[1]);
                    case "video": return Video(pos[1]);
                    case "follow": return Follow(pos[1]);
                    case "looks": return Looks(pos[1]);
                    case "ask": return Ask(pos[1]);
                    case "notes": return NotesCmd(pos[1]);
                    case "atlas": return AtlasCmd(pos[1]);
                    case "pack": return PackCmd(pos[1]);
                    case "review": return Review(pos[1]);
                    case "diff": if (pos.Count < 3) throw new Fail("diff needs two rigs: the one before and the one after"); return Diff(pos[1], pos[2]);
                    case "match": if (pos.Count < 3) throw new Fail("match needs a rig and the picture it was made from"); return MatchCmd(pos[1], pos[2]);
                    default: throw new Fail($"unknown command \"{pos[0]}\". {Names.Hint(pos[0], new[] { "import", "convert", "check", "info", "get", "set", "view", "range", "forms", "sheet", "trace", "shake", "video", "looks", "ask", "notes", "atlas", "pack", "review", "follow", "diff", "match" })}");
                }
            }
            catch (Exception e) when (e is Fail || e is ArgumentException || e is IOException || e is InvalidDataException || e is UnauthorizedAccessException) { Out(new { error = e.Message }); return 1; }
        }

        // ---- options ----
        static string Opt(string k, string def = null) => opt.TryGetValue(k, out var v) ? v : def;
        static float Num(string k, float def, float min, float max)
        {
            if (!opt.TryGetValue(k, out var s)) return def;
            if (!float.TryParse(s, out var v) || v < min || v > max) throw new Fail($"--{k} must be a number in {min}..{max}, got \"{s}\""); return v;
        }
        static string[] List(string k) => opt.TryGetValue(k, out var s) ? s.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToArray() : null;
        static float[] Bg() { var s = Opt("bg", "ffffff").TrimStart('#'); if (s == "none") return null; if (s.Length != 6 || !int.TryParse(s, NumberStyles.HexNumber, null, out var v)) throw new Fail("--bg must be rrggbb or none"); return new[] { (v >> 16) / 255f, (v >> 8 & 255) / 255f, (v & 255) / 255f }; }

        // ---- loading ----
        static string file; static Dictionary<string, Picture> pics = new Dictionary<string, Picture>();
        static Rig rig; static Raster raster;
        static string Lend; // a folder whose pictures stand in for those missing next to the rig
        static Picture Pic(string image)
        {
            if (pics.TryGetValue(image, out var p)) return p; string at = OutfitFile(image) ?? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(file)), imagesDir, image);
            if (Lend != null && !File.Exists(at)) at = Path.Combine(Lend, imagesDir, image); return pics[image] = Png.Read(at);
        }
        static string imagesDir = "";
        static void Load(string path, bool strict = true)
        {
            if (!File.Exists(path)) throw new Fail($"no file at {path}");
            file = path; string text = File.ReadAllText(path); if (IsOutfit(text)) throw new Fail($"{path} is an outfit file. Give the rig it is for, and then --with {path}");
            try { if (Json.Parse(text) is JObj o && o.Map.TryGetValue("images", out var d) && d is string s) imagesDir = s; } catch (FormatException) { }
            rig = Rig.Load(text, i => Pic(i).Alpha()); AddOutfits();
            if (strict && !rig.Ok) { Out(new { ok = false, issues = rig.Issues.Select(Show) }); Environment.Exit(1); }
            if (!rig.Ok) return;
            foreach (var l in rig.Layers) if (l.Cell != null && !pics.ContainsKey(l.Image)) pics[l.Image] = Pic(l.File).Cut(l.Cell.X, l.Cell.Y, l.Cell.W, l.Cell.H);
            raster = new Raster(rig, Pic);
            foreach (var k in new[] { "layers", "hide" })
            {
                var l = List(k); if (l == null) continue;
                foreach (var n in l) if (!rig.Layers.Any(x => x.Name == n)) throw new Fail($"--{k}: no layer named \"{n}\". {Names.Hint(n, rig.Layers.Select(x => x.Name))}");
                if (k == "layers") raster.Only = new HashSet<string>(l); else raster.Hide = new HashSet<string>(l);
            }
        }
        static object Show(Issue i) => i.Hint == null ? new { level = i.Level, at = i.Path, message = i.Message } : (object)new { level = i.Level, at = i.Path, message = i.Message, hint = i.Hint };
        static View Frame(float width)
        {
            var v = new View { W = rig.Width, H = rig.Height }; var c = List("crop");
            if (c != null) { if (c.Length != 4 || c.Any(x => !float.TryParse(x, out _))) throw new Fail("--crop must be x,y,w,h"); var f = c.Select(float.Parse).ToArray(); if (f[2] < 1 || f[3] < 1) throw new Fail("--crop width and height must be at least 1"); v.X = f[0]; v.Y = f[1]; v.W = f[2]; v.H = f[3]; }
            v.Scale = Num("size", width > 0 ? width : v.W, 8, 8192) / v.W; return v;
        }
        static string ClipName()
        {
            var c = Opt("clip"); if (c == null) { if (rig.Clips.Count == 1) return rig.Clips.Keys.First(); throw new Fail("--clip is required. clips: " + (rig.Clips.Count == 0 ? "none in this rig" : string.Join(", ", rig.Clips.Keys))); }
            if (!rig.Clips.ContainsKey(c)) throw new Fail($"no clip named \"{c}\". clips: {string.Join(", ", rig.Clips.Keys)}"); return c;
        }
        static Skel Posed(bool needClip)
        {
            var s = new Skel(rig); var set = List("set");
            if (set != null) foreach (var p in set) { var kv = p.Split('='); if (kv.Length == 2 && rig.ColorTarget(kv[0].Trim()) >= 0) { try { s.Set(kv[0].Trim(), kv[1].Trim()); } catch (ArgumentException e) { throw new Fail("--set: " + e.Message); } continue; } if (kv.Length != 2 || !float.TryParse(kv[1], out var v)) throw new Fail($"--set expects name=value, got \"{p}\""); s.Set(kv[0].Trim(), v); }
            WearOption(s);
            if (needClip || Opt("clip") != null) s.Play(ClipName());
            PlayOver(s, needClip ? 0 : Num("t", 0, 0, 3600)); return s;
        }
        static string Save(Picture p, string def) { string o = Opt("o", def); Png.Write(o, p); return o; }

        // ---- commands ----
        static int Import(string src)
        {
            string dir = Opt("o") ?? throw new Fail("import needs -o <folder>"); var layers = new List<PsdLayer>(); var folders = new List<PsdLayer>(); int W, H;
            if (Directory.Exists(src))
            {
                W = H = 0;
                foreach (var f in Directory.GetFiles(src, "*.png").OrderBy(x => x, StringComparer.Ordinal)) { var p = Png.Read(f); int x = p.Origin?[0] ?? 0, y = p.Origin?[1] ?? 0; W = Math.Max(W, x + p.W); H = Math.Max(H, y + p.H); layers.Add(new PsdLayer { Name = Path.GetFileNameWithoutExtension(f), Image = p, X = x, Y = y }); }
                if (layers.Count == 0) throw new Fail("the folder has no PNG files");
            }
            else if (File.Exists(src)) layers = Psd.Read(src, out W, out H, folders); else throw new Fail($"no file or folder at {src}");
            int fullW = W, fullH = H; string rigPath = Path.Combine(dir, "rig.json"), rigText = null; bool keep = File.Exists(rigPath); if (keep) CanvasOf(Open(rigPath, out rigText), ref fullW, ref fullH); var called = keep ? Called(rigText, dir) : null; var taken = new List<Taken>(); // a rig that cannot be read stops this before a picture is written
            Directory.CreateDirectory(Path.Combine(dir, "layers")); var used = new HashSet<string>(); var rows = new List<string>(); var list = new List<object>(); var empty = new List<string>(); var modes = new List<string>(); var lost = new List<string>(); var names = new Dictionary<PsdLayer, string>(); bool see = false;
            foreach (var l in layers)
            {
                string name = l.Name.Replace('.', '_').Trim(); if (name.Length == 0) name = "layer"; string u = name; for (int k = 2; !used.Add(u); k++) u = $"{name} {k}";
                foreach (var x in l.Lost) lost.Add($"layer \"{u}\": {x}");
                var b = l.Image?.Bounds(); if (b == null) { empty.Add(u); continue; }
                string png = FileOf(u); if (called != null && called.TryGetValue(png, out string own)) png = own;
                int px = l.X + b[0], py = l.Y + b[1]; names[l] = u; string to = Path.Combine(dir, "layers", png); var cut = l.Image.Cut(b[0], b[1], b[2], b[3]); Picture old = null; if (keep) try { if (File.Exists(to)) old = Png.Read(to); } catch (InvalidDataException) { }
                // a PNG that was cropped elsewhere does not know its place
                int[] of = !Directory.Exists(src) ? new[] { W, H } : l.Image.Origin != null ? l.Image.Canvas : null; if (of == null && l.Image.Origin == null && (l.Image.W == fullW && l.Image.H == fullH || old?.Canvas != null && l.Image.W == old.Canvas[0] && l.Image.H == old.Canvas[1])) of = new[] { l.Image.W, l.Image.H };
                if (of != null || l.Image.Origin != null) { cut.Origin = new[] { px, py }; cut.Canvas = of; }
                if (keep) taken.Add(new Taken { Name = u, Png = png, X = px, Y = py, CutX = b[0], CutY = b[1], W = l.Image.W, H = l.Image.H, Now = cut, Old = old }); else Png.Write(to, cut); // Refit writes them where a rig is
                string blend = Psd.Blend(l.Mode, out string mode); if (blend == null) { blend = "normal"; modes.Add($"layer \"{u}\": {mode}"); }
                // what an empty layer cuts is not seen at all
                string clip = null; bool hidden = l.Hidden; if (l.Clip != null && !names.TryGetValue(l.Clip, out clip)) { hidden = true; lost.Add($"layer \"{u}\": clipping to \"{l.Clip.Name}\", which is empty, so it is hidden"); }
                rows.Add($"    {{ \"name\": {Quote(u)}, \"image\": {Quote(png)}, \"at\": [{px}, {py}], \"bind\": \"root\"{(blend == "normal" ? "" : $", \"blend\": \"{blend}\"")}{(clip == null ? "" : $", \"clip\": {Quote(clip)}")}{(hidden ? ", \"hidden\": true" : "")} }}");
                var o = new List<(string, object)> { ("name", u), ("image", png), ("at", new[] { px, py }), ("size", new[] { b[2], b[3] }), ("hidden", hidden) }; see |= hidden;
                if (blend != "normal") o.Add(("blend", blend)); if (clip != null) o.Add(("clip", clip)); if (l.Opacity < 1) o.Add(("opacityInPicture", l.Opacity)); if (l.Masked) o.Add(("maskInPicture", true)); list.Add(new Fields { All = o });
            }
            if (!keep) File.WriteAllText(rigPath, $"{{\n  \"woora\": 1,\n  \"canvas\": [{W}, {H}],\n  \"images\": \"layers\",\n  \"bones\": {{\n    \"root\": {{ \"at\": [{W / 2}, {H}] }}\n  }},\n  \"layers\": [\n{string.Join(",\n", rows)}\n  ]\n}}\n");
            foreach (var f in folders) { if (f.Mode != "pass" && Psd.Blend(f.Mode, out string mode) != "normal") modes.Add($"folder \"{f.Name}\": {mode}"); foreach (var x in f.Lost) lost.Add($"folder \"{f.Name}\": {x}"); }
            var said = new List<(string, object)> { ("rig", rigPath), ("rigWritten", !keep), ("canvas", new[] { W, H }), ("emptyLayersSkipped", empty) };
            if (keep) Refit(rigPath, rigText, taken, W, H, !Directory.Exists(src), said);
            if (modes.Count > 0) { said.Add(("blendModesLost", modes)); said.Add(("note", "a rig has no such blend modes, and folders have none, so these are drawn as normal. Choose multiply, add or screen for a layer, or paint the effect into the picture")); }
            if (lost.Count > 0) { said.Add(("lost", lost)); said.Add(("lostNote", "these are in the PSD and not in the rig. Merge them into the pixels of their layer in the painting program and import again, or do without")); }
            if (see) said.Add(("hiddenNote", "layers hidden in the PSD are \"hidden\": true in the rig: not drawn until their .alpha is 1. Delete that to see one"));
            said.Add(("layersBackToFront", list)); Out(new Fields { All = said }); return 0;
        }
        internal static string Quote(string s) { var b = new StringBuilder(); Write(b, s, 0); return b.ToString(); }

        static int Info(string path)
        {
            Load(path);
            Out(new Both { B = InfoFaces(), A = new
            {
                canvas = new[] { rig.Width, rig.Height },
                bones = rig.Bones.Where(b => b.Chain == null && b.Helper == null).Select(b => new { name = b.Name, parent = b.Parent < 0 ? null : rig.Bones[b.Parent].Name, channels = string.Join(" ", Rig.BoneChannels.Take(b.Volume == null ? 5 : 7)) }),
                chains = rig.Chains.Select(c => new { name = c.Name, parent = rig.Bones[rig.Bones[c.First].Parent].Name, bones = c.Count, length = MathF.Round(c.Length), channels = string.Join(" ", Rig.ChainChannels) }),
                hair = rig.Hair.Count == 0 ? null : rig.Hair.Select(InfoMass),
                layers = rig.Layers.Select(InfoLayer), cuts = rig.Layers.Where(l => l.Cuts).Select(l => new { layer = l.Name, cut = InfoCut(l) }),
                ik = InfoIk(),
                paths = rig.Paths.Count == 0 ? null : InfoPaths(),
                helpers = InfoHelpers(),
                skins = InfoSkins(),
                everywhere = "wind gravity",
                warps = rig.Warps,
                shapes = rig.Shapes,
                forms = InfoForms(),
                areas = InfoAreas(),
                points = InfoPoints(),
                controls = rig.Controls.Where(c => !c.Name.Contains('.')).Select(c => new { name = c.Name, range = new[] { c.Min, c.Max } }),
                clips = rig.Clips.Values.Select(c => new { name = c.Name, length = c.Length, loop = c.Loop, tracks = string.Join(" ", c.Tracks.Select(t => t.Name)), events = InfoEvents(c), order = InfoOrder(c) })
            } });
            return 0;
        }
        /// <summary>The numbers that the words of a mass came to.</summary>
        static object InfoMass(Mass m)
        {
            float R2(float v) => MathF.Round(v * 100) / 100; const float Deg = 180 / MathF.PI;
            return new { name = m.Name, chains = string.Join(" ", m.Chains.Select(c => c.Name)), freq = R2(m.Freq), damping = R2(m.Damping), swing = R2(m.Swing), hang = R2(m.Hang), together = R2(m.Together), open = R2(m.Open), reach = R2(m.Reach * Deg), wind = R2(m.Wind * Deg), air = R2(m.Air), avoid = m.Avoid.Count };
        }
        static object InfoLayer(Layer l)
        {
            var at = new[] { l.X, l.Y }; var size = new[] { l.W, l.H }; string boundTo = string.Join(" ", Bound(l)), on = l.Clip < 0 ? null : rig.Layers[l.Clip].Name; object clip = l.Outside ? new { outside = on } : (object)on;
            return l.Blend == Blend.Normal ? new { name = l.Name, at, size, vertices = l.Count, boundTo, clip } : (object)new { name = l.Name, at, size, vertices = l.Count, boundTo, clip, blend = l.Blend.ToString().ToLowerInvariant() };
        }
        static IEnumerable<string> Bound(Layer l) { var s = new List<string>(); for (int i = 0; i < 4 * l.Count; i++) if (l.Weight[i] > 0.001f) { var b = rig.Bones[l.BoneIx[i]]; string n = b.Chain?.Name ?? b.Name; if (!s.Contains(n)) s.Add(n); } return s; }

        static int Check(string path)
        {
            Load(path, false); var issues = Problems(); bool follows = true;
            if (Opt("map") is string map) { var m = FollowMap.Load(ReadFile(map, "follow file", "give --map, or put follow.json beside the rig"), rig.Ok ? rig : null); issues.AddRange(Named(map, m.Issues)); follows = m.Ok; } // the follow file is checked against the rig, when the rig has no errors
            Out(new { ok = rig.Ok && follows, errors = issues.Count(i => i.Level == "error"), warnings = issues.Count(i => i.Level != "error"), issues = issues.Select(Show) });
            return rig.Ok && follows ? 0 : 1;
        }
        /// <summary>The issues of the loaded rig, and if it has no errors, whatever looks wrong when it moves.</summary>
        static List<Issue> Problems()
        {
            var issues = rig.Issues.ToList(); void Add(string at, string m, string hint = null) => issues.Add(new Issue { Level = "warning", Path = at, Message = m, Hint = hint });
            // looks at all of them at once, and then tells what was found one after another, as if they had been looked at in turn
            void Each<T>(IEnumerable<T> all, Action<T, Action<string, string, string>> look, Func<T, Action<string, string, string>> tell)
            {
                var items = all.ToList(); var found = Together(items, x => { var l = new List<(string at, string m, string hint)>(); look(x, (at, m, hint) => l.Add((at, m, hint))); return l; });
                for (int i = 0; i < items.Count; i++) { var t = tell(items[i]); foreach (var (at, m, hint) in found[i]) t(at, m, hint); }
            }
            if (rig.Ok)
            {
                var bound = new HashSet<string>(rig.Layers.SelectMany(Bound));
                foreach (int b in Carriers(rig)) bound.Add(rig.Bones[b].Chain?.Name ?? rig.Bones[b].Name); // the game uses these
                foreach (var c in Read(rig)) bound.Add(c.Name); // a form does
                CheckPaths(rig, bound, (a, m, h) => Add(a, m, h));
                foreach (int b in rig.Paths.SelectMany(p => p.Needs)) bound.Add(rig.Bones[b].Chain?.Name ?? rig.Bones[b].Name); // a path does
                foreach (var c in rig.Chains) if (!bound.Contains(c.Name)) Add("chains." + c.Name, "no layer, area or point is bound to this chain");
                CheckHelpers(bound, (a, m, h) => Add(a, m, h));
                // clips and controls are tried in all clothes that bring something, which is only the default outfit when none do
                var said = new HashSet<string>(); Action<string, string, string> By(Skin[] fit) => In(fit, said, (a, m, h) => Add(a, m, h));
                foreach (var fit in Fittings()) { CheckIk(By(fit), fit); CheckPaths(By(fit), fit); }
                CheckSkins((a, m, h) => Add(a, m, h)); CheckTucks((a, m, h) => Add(a, m, h)); CheckCuts((a, m, h) => Add(a, m, h));
                CheckPlay((a, m, h) => Add(a, m, h)); CheckOrder((a, m, h) => Add(a, m, h)); CheckAreas((a, m, h) => Add(a, m, h)); CheckShapes((a, m, h) => Add(a, m, h)); CheckForms((a, m, h) => Add(a, m, h)); CheckFaces((a, m, h) => Add(a, m, h));
                foreach (var l in rig.Layers)
                {
                    if (l.Written) continue; var p = Pic(l.Image); int L = 0, R = 0, T = 0, B = 0;
                    for (int y = 0; y < p.H; y++) { if (l.X <= 0 && p.Px[4 * y * p.W + 3] > 128) L++; if (l.X + p.W >= rig.Width && p.Px[4 * (y * p.W + p.W - 1) + 3] > 128) R++; }
                    for (int x = 0; x < p.W; x++) { if (l.Y <= 0 && p.Px[4 * x + 3] > 128) T++; if (l.Y + p.H >= rig.Height && p.Px[4 * ((p.H - 1) * p.W + x) + 3] > 128) B++; }
                    // a long straight run of opaque pixels along the layer's own box means the picture was cut there
                    for (int y = 0, n = 0, m = 0; y < p.H; y++) { if (p.Px[4 * y * p.W + 3] > 200) n++; if (p.Px[4 * (y * p.W + p.W - 1) + 3] > 200) m++; if (y == p.H - 1) { if (n > Math.Max(24, p.H / 8)) L = Math.Max(L, n); if (m > Math.Max(24, p.H / 8)) R = Math.Max(R, m); } }
                    var e = new List<string>(); if (L > 8) e.Add($"left (x={l.X})"); if (R > 8) e.Add($"right (x={l.X + p.W})"); if (T > 8) e.Add($"top (y={l.Y})"); if (B > 8) e.Add($"bottom (y={l.Y + p.H})");
                    if (e.Count > 0) Add("layers." + l.Name, "the picture is cut off straight at its " + string.Join(", ", e), "keep these edges outside the frame, or they show when the layer moves");
                }
                var fits = Fittings(); var ends = Ends(rig).ToList();
                Each(fits.SelectMany(fit => ends.Select(c => (fit, c))), (q, add) => { var s = Dressed(q.fit); s.Set(q.c.name, q.c.v); s.Settle(); Folds(s, $"controls.{q.c.name}", $"at {q.c.v}", add); }, q => By(q.fit));
                Each(fits.SelectMany(fit => rig.Clips.Values.Select(c => (fit, c))), (q, add) =>
                {
                    var c = q.c; var s = Dressed(q.fit); s.Play(c.Name); s.Settle(); var first = Points(s, Tracked(s, null)).Concat(Springy(s)).ToArray(); int n = 24; bool told = false;
                    for (int f = 1; f <= n; f++) { for (float left = c.Length / n; left > 0; left -= 0.1f) s.Update(Math.Min(0.1f, left)); if (!told) told = Folds(s, $"clips.{c.Name}", $"at {c.Length * f / n:0.##}s", add); }
                    if (!c.Loop) return; var last = Points(s, Tracked(s, null)).Concat(Springy(s)).ToArray(); float worst = 0; for (int i = 0; i < first.Length; i++) worst = Math.Max(worst, Dist(first[i], last[i]));
                    if (worst > 0.5f) add($"clips.{c.Name}", $"the loop does not close: {worst:0.0}px apart", "springs may need more damping");
                }, q => By(q.fit));
            }
            return rig.Outfits.Count == 0 ? issues : issues.Select(Placed).ToList();
        }
        /// <summary>Works on everything at once; the results come in the order of the questions. A rig is only read, so every Skel may have its own thread.</summary>
        internal static R[] Together<T, R>(IEnumerable<T> all, Func<T, R> work)
        {
            var a = all.ToArray(); var o = new R[a.Length];
            try { Parallel.For(0, a.Length, i => { CultureInfo.CurrentCulture = CultureInfo.InvariantCulture; o[i] = work(a[i]); }); } catch (AggregateException e) { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e.InnerExceptions[0]).Throw(); }
            return o;
        }
        /// <summary>Every control at both ends, leaving out 0, which is the picture as drawn.</summary>
        internal static IEnumerable<(string name, float v)> Ends(Rig r) => r.Controls.Where(c => !c.Name.Contains('.')).SelectMany(c => new[] { (c.Name, c.Min), (c.Name, c.Max) }).Where(p => p.Item2 != 0);
        static bool Folds(Skel s, string at, string when, Action<string, string, string> add)
        {
            bool any = false; foreach (var (l, bad, x, y) in Folded(s)) { any = true; add(at, $"layer \"{l.Name}\" folds or tears {when}: {bad} triangles, near ({x:0}, {y:0})", "use a wider fade, smaller angles or fewer chain bones"); }
            return any;
        }
        /// <summary>Layers with triangles that are turned over or badly squashed or drawn out, and where.</summary>
        internal static IEnumerable<(Layer l, int bad, float x, float y)> Folded(Skel s, bool warped = false)
        {
            foreach (var l in s.Rig.Layers)
            {
                if ((l.Warps.Count > 0 || l.Written) && !warped) continue; // a written mesh may well fold on purpose, and only who wrote it knows
                var v = s.Vertices(l); float size = 1; if (s.Motion(l, out var own)) { size = own.A * own.D - own.B * own.C; if (Math.Abs(size) < 0.01f) continue; } int bad = 0; // made larger or turned over as a whole is no fold
                if (Turned(l, v) != size < 0) size = -size; // the bones can turn the whole picture over as well, which is a mirror and no fold either
                float wx = 0, wy = 0, least = l.Forms.Any(u => u.Fill) ? -0.5f : 0.15f; // shut, the inside of an opening is flat, and that its lines cross is an error already
                for (int t = 0; t < l.Tris.Length; t += 3)
                {
                    int a = l.Tris[t], b = l.Tris[t + 1], c = l.Tris[t + 2];
                    float A(float[] p) => (p[2 * b] - p[2 * a]) * (p[2 * c + 1] - p[2 * a + 1]) - (p[2 * b + 1] - p[2 * a + 1]) * (p[2 * c] - p[2 * a]);
                    float r = A(v) / A(l.Rest) / size; if (r < least || r > 4) { bad++; wx = l.Rest[2 * a]; wy = l.Rest[2 * a + 1]; }
                }
                if (bad > 0) yield return (l, bad, wx, wy);
            }
        }
        /// <summary>Whether a layer's whole picture is wound the other way now than as drawn: it has been turned over, by a bone or by its own scale. A fold turns a few triangles, never the sum of them all.</summary>
        static bool Turned(Layer l, float[] v)
        {
            float now = 0, rest = 0;
            for (int t = 0; t < l.Tris.Length; t += 3)
            {
                int a = l.Tris[t], b = l.Tris[t + 1], c = l.Tris[t + 2];
                float A(float[] p) => (p[2 * b] - p[2 * a]) * (p[2 * c + 1] - p[2 * a + 1]) - (p[2 * b + 1] - p[2 * a + 1]) * (p[2 * c] - p[2 * a]);
                now += A(v); rest += A(l.Rest);
            }
            return now * rest < 0;
        }

        static int ViewCmd(string path)
        {
            Load(path); var s = Posed(false); s.Settle(Num("t", 0, 0, 3600)); CutOption(s); var v = Frame(0); var p = raster.Draw(s, v, Bg());
            var show = List("show"); if (show != null) Overlay(p, s, v, show);
            if (Opt("hit") != null) { string hit = HitOption(s); Out(new { image = Save(p, "view.png"), size = new[] { p.W, p.H }, hit }); return 0; }
            Out(new { image = Save(p, "view.png"), size = new[] { p.W, p.H } }); return 0;
        }
        static readonly uint[] Hue = { 0xE6194B, 0x3CB44B, 0x0082C8, 0xF58231, 0x911EB4, 0x008080, 0xF032E6, 0x808000, 0x9A6324, 0x000080 };
        static void Overlay(Picture p, Skel s, View v, string[] show)
        {
            foreach (var x in show) if (!new[] { "bones", "names", "grid", "mesh", "volume", "ik", "paths", "helpers", "areas", "vertices", "forms" }.Contains(x)) throw new Fail($"--show: unknown overlay \"{x}\". use bones, names, grid, mesh, volume, ik, paths, helpers, areas, vertices, forms");
            var pen = new Pen(p); float X(float x) => (x - v.X) * v.Scale; float Y(float y) => (y - v.Y) * v.Scale;
            if (show.Contains("grid"))
            {
                float step = new float[] { 10, 20, 50, 100, 200, 500 }.First(q => q * v.Scale >= 55 || q == 500);
                for (float x = MathF.Ceiling(v.X / step) * step; x < v.X + v.W; x += step) { pen.Line(X(x), 0, X(x), p.H, 0x0060FF, 1, 0.45f); pen.Text(X(x) + 3, 2, x.ToString(), 0xFFFFFF, 1); }
                for (float y = MathF.Ceiling(v.Y / step) * step; y < v.Y + v.H; y += step) { pen.Line(0, Y(y), p.W, Y(y), 0x0060FF, 1, 0.45f); pen.Text(2, Y(y) + 3, y.ToString(), 0xFFFFFF, 1); }
            }
            if (show.Contains("mesh"))
                foreach (var l in rig.Layers.Where(l => l.Count > 0 && (raster.Only == null || raster.Only.Contains(l.Name)) && (raster.Hide == null || !raster.Hide.Contains(l.Name))))
                { var q = s.Vertices(l); for (int t = 0; t < l.Tris.Length; t += 3) for (int e = 0; e < 3; e++) { int a = l.Tris[t + e], b = l.Tris[t + (e + 1) % 3]; if (a < b) pen.Line(X(q[2 * a]), Y(q[2 * a + 1]), X(q[2 * b]), Y(q[2 * b + 1]), Hue[l.Index % Hue.Length], 0.6f, 0.6f); } }
            if (show.Contains("volume"))
                foreach (var b in rig.Bones.Where(b => b.Volume != null))
                    for (int i = 0; i < 48; i++) { float a0 = i * MathF.PI / 24, a1 = (i + 1) * MathF.PI / 24; var m = s.World[b.Index]; float x0 = b.Volume.Cx + b.Volume.Rx * MathF.Cos(a0), y0 = b.Volume.Cy + b.Volume.Ry * MathF.Sin(a0), x1 = b.Volume.Cx + b.Volume.Rx * MathF.Cos(a1), y1 = b.Volume.Cy + b.Volume.Ry * MathF.Sin(a1); pen.Line(X(m.X(x0, y0)), Y(m.Y(x0, y0)), X(m.X(x1, y1)), Y(m.Y(x1, y1)), 0x00A0A0, 2); }
            if (show.Contains("ik")) OverlayIk(pen, s, X, Y);
            if (show.Contains("paths")) OverlayPaths(pen, s, X, Y);
            if (show.Contains("helpers")) OverlayHelpers(pen, s, X, Y);
            if (show.Contains("areas")) OverlayAreas(pen, s, X, Y);
            if (show.Contains("forms")) OverlayForms(pen, s, X, Y);
            if (show.Contains("vertices")) OverlayVertices(pen, s, X, Y);
            if (show.Contains("bones") || show.Contains("names"))
            {
                int hue = 0; string last = null;
                foreach (var b in rig.Bones)
                {
                    if (!s.Active(b)) continue; // belongs to other clothes
                    string g = b.Chain?.Name ?? b.Name; if (g != last) { hue++; last = g; } uint c = Hue[hue % Hue.Length];
                    s.BonePoint(b.Index, b.X, b.Y, out var x0, out var y0); s.BonePoint(b.Index, b.TipX, b.TipY, out var x1, out var y1);
                    pen.Line(X(x0), Y(y0), X(x1), Y(y1), 0xFFFFFF, 5, 0.8f); pen.Line(X(x0), Y(y0), X(x1), Y(y1), c, 2.5f); pen.Circle(X(x0), Y(y0), 4.5f, c);
                    if (show.Contains("names") && b.Link == 0) pen.Text(X(x0) + 7, Y(y0) - 6, g, c, 2, 0xFFFFFF);
                }
            }
        }

        static int Range(string path)
        {
            Load(path); var only = List("only"); var names = only ?? rig.Controls.Where(c => !c.Name.Contains('.')).Select(c => c.Name).Concat(LooseShapes()).ToArray(); if (names.Length == 0) throw new Fail("the rig has no controls; use --only channel,channel");
            var rows = new List<(string n, float[] v)>();
            foreach (var n in names)
            {
                if (!rig.Targets.ContainsKey(n)) throw new Fail($"nothing named \"{n}\". {Names.Hint(n, rig.Targets.Keys)}"); MustMove(Posed(false), n, "--only");
                var (lo, hi) = Span(rig, n);
                rows.Add((n, lo < 0 && hi > 0 ? new[] { lo, lo / 2, 0, hi / 2, hi } : new[] { lo, lo + (hi - lo) * .25f, (lo + hi) / 2, lo + (hi - lo) * .75f, hi }));
            }
            var v = Frame(300); int w = v.PxW, h = v.PxH; var sheet = new Picture(w * 5 + 24, (h + 24) * rows.Count); var pen = new Pen(sheet); pen.Fill(0x303030);
            for (int r = 0; r < rows.Count; r++) for (int i = 0; i < 5; i++)
                { var s = Posed(false); s.Set(rows[r].n, rows[r].v[i]); s.Settle(); pen.Paste(raster.Draw(s, v, Bg()), i * (w + 6), r * (h + 24) + 20); pen.Text(i * (w + 6) + 4, r * (h + 24) + 4, $"{rows[r].n} = {rows[r].v[i]:0.##}", 0xFFFFFF, 2); }
            Out(new { image = Save(sheet, "range.png"), size = new[] { sheet.W, sheet.H }, rows = rows.Select(r => new { name = r.n, values = r.v }) }); return 0;
        }

        /// <summary>How far a control or channel is worth trying.</summary>
        internal static (float lo, float hi) Span(Rig rig, string n)
        {
            int t = rig.Targets[n]; if (t >= rig.ChannelCount && !n.Contains('.')) { var c = rig.Controls[t - rig.ChannelCount]; return (c.Min, c.Max); }
            if (rig.Warps.Contains(n) || rig.Shapes.Contains(n)) return (0, 1); if (n == "wind" || n == "gravity") return (-1, 1); if (n.EndsWith(".sx") || n.EndsWith(".sy")) return (-0.1f, 0.1f); if (n.EndsWith(".moveX") || n.EndsWith(".moveY") || n.EndsWith(".spin") || n.EndsWith(".skew")) return (-20, 20); if (n.EndsWith(".scaleX") || n.EndsWith(".scaleY")) return (-0.5f, 0.5f); if (n.EndsWith(".r") || n.EndsWith(".g") || n.EndsWith(".b")) return (-1, 0); if (n.EndsWith(".glowR") || n.EndsWith(".glowG") || n.EndsWith(".glowB")) return (0, 1); if (n.EndsWith(".alpha")) return rig.Layers.Any(l => l.Hidden && n == l.Name + ".alpha") ? (0, 1) : (-1, 0);
            if (rig.Iks.Find(k => n == k.Name + ".mix") is Ik ik) return (-ik.Mix, 1 - ik.Mix);
            if (rig.Paths.Find(p => n.StartsWith(p.Name + ".")) is BonePath path) return n.EndsWith(".mix") ? (-path.Mix, 1 - path.Mix) : n.EndsWith(".slide") ? (-0.25f, 0.25f) : (-0.5f, 0.5f);
            if (rig.Helpers.Any(h => n == rig.Bones[h.Bone].Name + ".mix")) return (-1, 0); if (n.EndsWith(".swing")) return (-1, 1);
            if (rig.Chains.Any(c => n.StartsWith(c.Name + ".")))
            {
                if (n.EndsWith(".mix")) return (-1, 0); if (n.EndsWith(".damping")) return (-0.3f, 0.3f); if (!n.EndsWith(".rot")) return (-1, 1); // shares of the rig's value
            }
            return (-10, 10);
        }

        static int Sheet(string path)
        {
            Load(path); var s = Posed(true); var c = rig.Clips[s.Playing]; int n = (int)Num("frames", 12, 1, 200); var v = Frame(300); int w = v.PxW, h = v.PxH;
            s.Settle(); CutOption(s); var sheet = SheetOf(n, w, h, i => { if (i > 0) Run(s, c.Length / n); return raster.Draw(s, v, Bg()); }, i => $"{c.Length * i / n:0.00}s", out int cols);
            Out(new { image = Save(sheet, "sheet.png"), size = new[] { sheet.W, sheet.H }, columns = cols }); return 0;
        }
        /// <summary>n pictures of w x h in rows of cols, each with a label above it. draw(i) is asked for them in order, label(i) gives the words of each.</summary>
        static Picture SheetOf(int n, int w, int h, Func<int, Picture> draw, Func<int, string> label, out int cols)
        {
            cols = Math.Min(n, Math.Max(1, (int)MathF.Round(MathF.Sqrt(n * 1.6f * h / w)))); int rows = (n + cols - 1) / cols;
            var sheet = new Picture(cols * (w + 6) - 6, rows * (h + 22)); var pen = new Pen(sheet); pen.Fill(0x303030);
            for (int i = 0; i < n; i++) { int x = i % cols * (w + 6), y = i / cols * (h + 22); pen.Paste(draw(i), x, y + 18); pen.Text(x + 4, y + 3, label(i), 0xFFFFFF, 2); }
            return sheet;
        }
        static void Run(Skel s, float seconds) { int k = Math.Max(1, (int)MathF.Ceiling(seconds / 0.05f)); for (int i = 0; i < k; i++) s.Update(seconds / k); }

        // ---- trace ----
        static List<(string name, int bone, float x, float y)> Tracked(Skel s, string[] only)
        {
            var r = new List<(string, int, float, float)>();
            foreach (var b in rig.Bones)
            {
                if (b.Chain != null && b.Link != b.Chain.Count - 1) continue; string n = b.Chain?.Name ?? b.Name;
                if (only != null && !only.Contains(n)) continue; if (!s.Active(b)) { if (only == null) continue; MustMove(s, n, "--points"); } r.Add((n, b.Index, b.TipX, b.TipY));
            }
            if (only != null) foreach (var o in only) if (!r.Any(q => q.Item1 == o)) throw new Fail($"--points: no bone or chain named \"{o}\". " + (rig.Points.Find(p => p.Name == o) is AttachPoint p ? $"It is an attachment point: name its bone, {rig.Bones[p.Bone].Chain?.Name ?? rig.Bones[p.Bone].Name}" : Names.Hint(o, rig.Bones.Select(b => b.Chain?.Name ?? b.Name)))); return r;
        }
        static float[][] Points(Skel s, List<(string name, int bone, float x, float y)> t) => t.Select(q => { s.BonePoint(q.bone, q.x, q.y, out var x, out var y); return new[] { x, y }; }).ToArray();
        static float Dist(float[] a, float[] b) => MathF.Sqrt((a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]));

        internal sealed class Moved { public string Name; public float X, Y, Speed, Accel, Seam; }
        /// <summary>How far and how fast each point goes. P holds the points at every moment, dt apart.</summary>
        static List<Moved> Motion(List<(string name, int bone, float x, float y)> pts, List<float[][]> P, float dt)
        {
            var o = new List<Moved>(); int n = P.Count - 1;
            for (int i = 0; i < pts.Count; i++)
            {
                var xs = P.Select(p => p[i][0]).ToArray(); var ys = P.Select(p => p[i][1]).ToArray(); float sp = 0, ac = 0;
                for (int f = 1; f <= n; f++) { sp = Math.Max(sp, Dist(P[f][i], P[f - 1][i]) / dt); if (f < n) { float ax = (xs[f + 1] - 2 * xs[f] + xs[f - 1]) / dt / dt, ay = (ys[f + 1] - 2 * ys[f] + ys[f - 1]) / dt / dt; ac = Math.Max(ac, MathF.Sqrt(ax * ax + ay * ay)); } }
                o.Add(new Moved { Name = pts[i].name, X = xs.Max() - xs.Min(), Y = ys.Max() - ys.Min(), Speed = sp, Accel = ac, Seam = Dist(P[0][i], P[n][i]) });
            }
            return o;
        }

        static int Trace(string path)
        {
            Load(path); var s = Posed(true); var c = rig.Clips[s.Playing]; var pts = Tracked(s, List("points")); int n = Math.Max(2, (int)MathF.Round(c.Length * 60)); float gain = Num("gain", 4, 0.1f, 100), dt = c.Length / n;
            s.Settle(); var events = Hear(s, c); var v = Frame(720); var still = raster.Draw(s, v, Bg()); var P = new List<float[][]> { Points(s, pts) }; for (int f = 0; f < n; f++) { s.Update(dt); P.Add(Points(s, pts)); }
            int w = still.W, gh = 46; var o = new Picture(w, still.H + pts.Count * gh); var pen = new Pen(o); pen.Fill(0xFFFFFF); pen.Paste(still, 0, 0); for (int y = 0; y < still.H; y++) for (int x = 0; x < w; x++) { int q = 4 * (y * w + x); for (int k = 0; k < 3; k++) o.Px[q + k] = (byte)(255 - (255 - o.Px[q + k]) / 3); }
            var rows = new List<object>(); var moved = Motion(pts, P, dt);
            for (int i = 0; i < pts.Count; i++)
            {
                uint col = Hue[i % Hue.Length]; var xs = P.Select(p => p[i][0]).ToArray(); var ys = P.Select(p => p[i][1]).ToArray(); float mx = xs.Average(), my = ys.Average(); var m = moved[i];
                for (int f = 1; f <= n; f++) pen.Line((mx + gain * (xs[f - 1] - mx) - v.X) * v.Scale, (my + gain * (ys[f - 1] - my) - v.Y) * v.Scale, (mx + gain * (xs[f] - mx) - v.X) * v.Scale, (my + gain * (ys[f] - my) - v.Y) * v.Scale, col, 2);
                float y0 = still.H + i * gh + gh / 2f, amp = Math.Max(1, Math.Max(xs.Max() - xs.Min(), ys.Max() - ys.Min())) / 2; pen.Line(0, still.H + i * gh, w, still.H + i * gh, 0xCCCCCC, 1);
                float cx = (xs.Max() + xs.Min()) / 2, cy = (ys.Max() + ys.Min()) / 2; for (int f = 1; f <= n; f++) { float a = 150 + (w - 155f) * (f - 1) / n, b = 150 + (w - 155f) * f / n; pen.Line(a, y0 + (ys[f - 1] - cy) / amp * 18, b, y0 + (ys[f] - cy) / amp * 18, 0xB0B0B0, 1.5f); pen.Line(a, y0 + (xs[f - 1] - cx) / amp * 18, b, y0 + (xs[f] - cx) / amp * 18, col, 2); }
                pen.Text(4, y0 - 14, pts[i].name, col, 2, 0xFFFFFF); pen.Text(4, y0 + 6, $"x {xs.Max() - xs.Min():0.0}  y {ys.Max() - ys.Min():0.0} px", 0x555555, 1, 0xFFFFFF);
                rows.Add(new { name = m.Name, moveX = R(m.X), moveY = R(m.Y), peakSpeed = R(m.Speed), peakAccel = R(m.Accel), seam = c.Loop ? R(m.Seam) : (float?)null });
            }
            Out(new { clip = c.Name, length = c.Length, units = "canvas px, seconds", note = $"paths are drawn {gain}x larger; graphs: colour = x, grey = y, each scaled to fit", image = Save(o, "trace.png"), events, points = rows }); return 0;
        }
        static float R(float f) => MathF.Round(f * 100) / 100;

        static int Video(string path)
        {
            Load(path); var s = Posed(true); var c = rig.Clips[s.Playing]; string o = Opt("o", c.Name + ".mp4"); float fps = Num("fps", 30, 1, 240); int loops = (int)Num("loops", 1, 1, 100), n = (int)MathF.Round(c.Length * fps) * loops;
            var show = List("show"); var v = VideoView(o, out int w, out int h); var bg = VideoBg(o);
            s.Settle(); CutOption(s);
            Encode(o, n, fps, w, h, f => { var p = raster.Draw(s, v, bg); if (show != null) Overlay(p, s, v, show); s.Update(1 / fps); return p; });
            Out(new { output = o, frames = n, fps, size = new[] { w, h } }); return 0;
        }
        /// <summary>The view of a video, and its size. ffmpeg wants even sizes; PNG frames keep the size as it is.</summary>
        static View VideoView(string o, out int w, out int h)
        {
            var v = Frame(0); w = v.PxW; h = v.PxH;
            if (!FolderOut(o)) { w += w & 1; h += h & 1; v.W = w / v.Scale; v.H = h / v.Scale; }
            return v;
        }
        /// <summary>The background of a video: transparent for webm and for PNG frames, unless --bg says otherwise.</summary>
        static float[] VideoBg(string o) => opt.ContainsKey("bg") || !(FolderOut(o) || o.EndsWith(".webm")) ? Bg() : null;
        /// <summary>A folder of PNG frames rather than a movie: a name that ends in a slash, or has no extension.</summary>
        static bool FolderOut(string o) => o.EndsWith("/") || Path.GetExtension(o) == "";
        /// <summary>Writes n pictures of w x h, in order, as a movie through ffmpeg (.mp4, .gif or .webm), or as PNG files into a folder. frame(f) makes picture f and is asked for them in order.</summary>
        static void Encode(string o, int n, float fps, int w, int h, Func<int, Picture> frame)
        {
            bool folder = FolderOut(o), webm = o.EndsWith(".webm"), gif = o.EndsWith(".gif"); Process ff = null; var dir = Path.GetDirectoryName(Path.GetFullPath(o)); Directory.CreateDirectory(dir);
            if (!folder)
            {
                var a = new ProcessStartInfo("ffmpeg") { RedirectStandardInput = true, RedirectStandardError = true, UseShellExecute = false };
                foreach (var x in $"-v error -y -f rawvideo -pix_fmt rgba -s {w}x{h} -r {fps} -i - -an".Split(' ')) a.ArgumentList.Add(x);
                foreach (var x in (webm ? "-c:v libvpx-vp9 -pix_fmt yuva420p -crf 20 -b:v 0" : gif ? "-filter_complex split[a][b];[a]palettegen=stats_mode=full[p];[b][p]paletteuse=dither=none:diff_mode=rectangle -loop 0" : "-c:v libx264 -pix_fmt yuv420p -crf 14 -preset slow -movflags +faststart").Split(' ')) a.ArgumentList.Add(x); a.ArgumentList.Add(o);
                try { ff = Process.Start(a); } catch (System.ComponentModel.Win32Exception) { throw new Fail("ffmpeg is not installed; use -o folder/ to write PNG frames instead"); }
            }
            var err = ff?.StandardError.ReadToEndAsync();
            try { for (int f = 0; f < n; f++) { var p = frame(f); if (folder) Png.Write(Path.Combine(o, $"{f:0000}.png"), p); else ff.StandardInput.BaseStream.Write(p.Px, 0, p.Px.Length); } ff?.StandardInput.Close(); }
            catch (IOException) when (ff != null) { }
            if (ff != null) { ff.WaitForExit(); if (ff.ExitCode != 0) throw new Fail("ffmpeg failed: " + err.Result.Trim()); }
        }

        // ---- JSON output ----
        static void Out(object o) { var b = new StringBuilder(); Write(b, o, 0); Console.WriteLine(b); }
        static void Write(StringBuilder b, object o, int ind)
        {
            switch (o)
            {
                case null: b.Append("null"); return;
                case bool v: b.Append(v ? "true" : "false"); return;
                case string s: b.Append('"'); foreach (char c in s) { if (c == '"' || c == '\\') b.Append('\\').Append(c); else if (c == '\n') b.Append("\\n"); else if (c < 32) b.Append($"\\u{(int)c:x4}"); else b.Append(c); } b.Append('"'); return;
                case float f: b.Append(f.ToString("0.###")); return;
                case IFormattable n: b.Append(n.ToString(null, CultureInfo.InvariantCulture)); return;
                case System.Collections.IEnumerable e:
                    var items = e.Cast<object>().ToList(); bool flat = items.All(x => x == null || x is string || x is float || x is int); string pad = new string(' ', ind + 2);
                    b.Append('['); for (int i = 0; i < items.Count; i++) { if (i > 0) b.Append(flat ? ", " : ","); if (!flat) b.Append('\n').Append(pad); Write(b, items[i], ind + 2); } if (!flat) b.Append('\n').Append(' ', ind); b.Append(']'); return;
            }
            var ps = FieldsOf(o).ToList(); bool top = ind == 0; string q = new string(' ', ind + 2); b.Append('{');
            for (int i = 0; i < ps.Count; i++) { if (i > 0) b.Append(top ? "," : ", "); if (top) b.Append('\n').Append(q); b.Append('"').Append(ps[i].name).Append("\": "); Write(b, ps[i].value, ind + 2); }
            if (top) b.Append('\n'); b.Append('}');
        }
    }
}
