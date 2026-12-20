using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Woora.Cli;

namespace Woora.Tests
{
    static partial class Tests
    {
        static readonly string Small = @"{
  ""woora"": 1, ""canvas"": [400, 400],
  ""bones"": {
    // what all hangs from
    ""a"": { ""at"": [100, 100] },
    ""b"": { ""parent"": ""a"", ""at"": [200, 100] }   // the hand
  },
  ""chains"": { ""c"": { ""parent"": ""b"", ""path"": [[200, 100], [200, 200]], ""bones"": 2 } },
  ""layers"": [
    { ""name"": ""b"", ""at"": [0, 0], ""bind"": ""a"" },
    // the front of it
    { ""name"": ""top hat"", ""at"": [0, 0], ""bind"": { ""base"": ""b"", ""zones"": { ""c_2"": [200, 200, 9, 9] } }, ""clip"": ""b"" }
  ],
  ""controls"": { ""up"": { ""range"": [0, 1], ""drive"": { ""a.rot"": 9, ""b.alpha"": -1 } } },
  ""clips"": {
    ""go"": {
      ""length"": 1,
      ""tracks"": {
        ""up"": { ""keys"": [[0, 0], [0.5, 1]] }, // both
        ""b.rot, top hat.spin"": { ""wave"": [[5, 1, 0]] }
      }
    }
  }
}
".Replace("\r\n", "\n"); // git may give this file the line ends of Windows
        static void EditTests()
        {
            var s = new Source(Small); string Uses(Source of, string path, bool by = false) { var p = of.Parts().Find(x => x.Path == path); return string.Join(" ", (by ? p.UsedBy : p.Uses).Select(x => x.Path)); }
            string Get(string path) => Program.Describe(s, Program.Places(s, path)[0]); string At(string path) => s.Find(path, out _, out _) is Span x ? s.Text.Substring(x.Start, x.End - x.Start) : null;

            void Refuses(string what, string says, Action a) { string got = "nothing"; try { a(); } catch (Fail e) { got = e.Message; } Ok(what, got.Contains(says), got); }

            // finding
            Ok("a layer by its name", At("layers.top hat.clip") == "\"b\"" && At("layers[1].clip") == "\"b\"" && At("layers[top hat].clip") == "\"b\""); Ok("a channel has a dot in its key", At("controls.up.drive.a.rot") == "9" && At("clips.go.tracks.b.rot, top hat.spin.wave[0][0]") == "5"); Ok("what is not there", At("bones.x") == null && At("layers[2]") == null && At("bones.a.at.x") == null);
            Ok("a bare name means all that have it", Program.Places(s, "b").Select(Program.PathOf).SequenceEqual(new[] { "bones.b", "layers.b" })); Ok("a link means its chain", Program.PathOf(Program.Places(s, "c_2")[0]) == "chains.c"); Refuses("a misspelt name", "did you mean \"top hat\"", () => Program.Places(s, "top hta")); Refuses("a misspelt key", "did you mean \"parent\"", () => Program.Places(s, "bones.b.parnet"));

            // who names whom
            Ok("a bone and a layer of one name are told apart", Uses(s, "controls.up") == "bones.a layers.b" && Uses(s, "layers.top hat") == "bones.b chains.c layers.b", Uses(s, "controls.up") + " | " + Uses(s, "layers.top hat")); Ok("several targets in a track", Uses(s, "clips.go") == "controls.up bones.b layers.top hat", Uses(s, "clips.go")); Ok("used by", Uses(s, "bones.b", true) == "chains.c layers.top hat clips.go", Uses(s, "bones.b", true));
            var odd = new Source("{'bones':{'nose':{'at':[0,0]}},'layers':[{'name':'nose','bind':'nose'},{'name':'lip','bind':'nose'}],'controls':{'t':{}},'forms':{'f':{'by':['t',{'swing':'nose'}],'layers':['lip'],'points':{'nose':[1,2]},'keys':[{'at':[1,0],'move':{'nose':[1,1]},'set':{'nose.alpha':1}}]}},'faces':{'eyes':{'options':{'wink':['lip'],'set':{'show':['nose'],'set':{'t':1}}}}},'clips':{'c':{'faces':[[0,'wink'],[1,{'eyes':null}]],'order':[[0,{'lip':{'behind':'nose'}}]]}}}".Replace('\'', '"'));
            Ok("a point of a form is no layer", Uses(odd, "forms.f") == "controls.t bones.nose layers.lip layers.nose", Uses(odd, "forms.f")); Ok("faces", Uses(odd, "faces.eyes") == "layers.lip layers.nose controls.t", Uses(odd, "faces.eyes")); Ok("a clip with faces and an order", Uses(odd, "clips.c") == "faces.eyes layers.lip layers.nose", Uses(odd, "clips.c"));

            // showing
            Ok("a part with its comments", Get("bones.a") == "bones.a  (line 5)\n// what all hangs from\n\"a\": { \"at\": [100, 100] }\nuses: nothing\nused by: bones b; layers b; controls up".Replace("uses: nothing\n", ""), Get("bones.a")); Ok("a comment behind it", Get("bones.b").Contains("[200, 100] }  // the hand\n"), Get("bones.b"));
            Ok("a layer tells its place", Get("layers.b").StartsWith("layers.b  (line 10, 1 of 2 from the back)\n")); Ok("lines move to the left edge", Get("clips.go").Contains("\n  \"length\": 1,\n") && Get("clips.go").Contains("\n}\n"), Get("clips.go")); Ok("the names of all", Program.Contents(s).Contains("\nlayers: (back to front) b, top hat\n"), Program.Contents(s));

            // changing
            string Set(string path, string value, string front = null, string behind = null, string text = null) => Program.Apply(text ?? Small, new List<Edit> { new Edit { Path = path, Value = value == null ? null : Source.Left(value) } }, new List<string>(), front, behind, new Program.EditLog()); string All(string doc, string front = null) => Program.Apply(Small, Program.Edits(doc), new List<string>(), front, null, new Program.EditLog());
            string Move(string layer, string front, string behind) => Program.Apply(Small, new List<Edit>(), new List<string> { layer }, front, behind, new Program.EditLog());
            void Same(string what, string got, string want) => Ok(what, got == want, "\n" + got);
            Same("one number and nothing else", Set("bones.a.at[0]", "90"), Small.Replace("\"a\": { \"at\": [100,", "\"a\": { \"at\": [90,")); Same("a new key on the line", Set("bones.a.tip", "[1, 2]"), Small.Replace("\"at\": [100, 100] }", "\"at\": [100, 100], \"tip\": [1, 2] }"));
            Same("a new part after a comment", Set("bones.d", "{}"), Small.Replace("}   // the hand\n", "},   // the hand\n    \"d\": {}\n")); Same("a channel", Set("clips.go.tracks.a.rot", "{}"), Small.Replace("{ \"wave\": [[5, 1, 0]] }\n", "{ \"wave\": [[5, 1, 0]] },\n        \"a.rot\": {}\n")); Same("one more key in a list", Set("clips.go.tracks.up.keys[2]", "[1, 0]"), Small.Replace("[0.5, 1]]", "[0.5, 1], [1, 0]]"));
            Same("a section that was not there", Set("areas.h", "{}"), Small.Replace("    }\n  }\n}\n", "    }\n  },\n  \"areas\": {\n    \"h\": {}\n  }\n}\n")); Same("a part of several lines", Set("bones.a", "{\n        \"at\": [1, 2]\n      }"), Small.Replace("{ \"at\": [100, 100] }", "{\n      \"at\": [1, 2]\n    }"));
            Same("taking one out with its comment", Set("bones.a", null), Small.Replace("    // what all hangs from\n    \"a\": { \"at\": [100, 100] },\n", "")); Same("the last one", Set("bones.b", null), Small.Replace("{ \"at\": [100, 100] },\n    \"b\": { \"parent\": \"a\", \"at\": [200, 100] }   // the hand\n", "{ \"at\": [100, 100] }\n")); Same("one on a line", Set("controls.up.drive.a.rot", null), Small.Replace("\"a.rot\": 9, ", "")); Same("the last on a line", Set("controls.up.drive.b.alpha", null), Small.Replace(", \"b.alpha\": -1", "")); Same("the only one", Set("chains.c.path[0]", null, text: Set("chains.c.path[0]", null)), Small.Replace("[[200, 100], [200, 200]]", "[]"));
            Same("a layer gets its name", Set("layers.pin", "{ \"bind\": \"a\" }", front: "b"), Small.Replace("\"bind\": \"a\" },\n", "\"bind\": \"a\" },\n    { \"name\": \"pin\", \"bind\": \"a\" },\n")); Same("behind another, above its comment", Set("layers.pin", "{}", behind: "top hat"), Small.Replace("\"bind\": \"a\" },\n", "\"bind\": \"a\" },\n    { \"name\": \"pin\" },\n"));
            string hat = "    // the front of it\n" + Small.Split('\n').First(l => l.Contains("\"name\": \"top hat\"")); string low = Small.Split('\n').First(l => l.Contains("\"name\": \"b\"")); Same("a layer moves with its comment", Move("top hat", null, "b"), Small.Replace(low + "\n" + hat, hat + ",\n" + low.TrimEnd(','))); Same("and back", Move("layers.b", "top hat", null), Small.Replace(low + "\n" + hat, hat + ",\n" + low.TrimEnd(',')));
            Same("many at once, with comments", All("{\n  // bent\n  \"bones.a\": {\n    \"at\": [1, 2]\n  },\n  // new\n  \"bones.d\": { \"at\": [3, 4] },\n  \"remove\": [\"clips.go\"]\n}"), Small.Replace("// what all hangs from\n    \"a\": { \"at\": [100, 100] }", "// bent\n    \"a\": {\n      \"at\": [1, 2]\n    }").Replace("}   // the hand\n", "},   // the hand\n    // new\n    \"d\": { \"at\": [3, 4] }\n").Replace(Small.Substring(Small.IndexOf("    \"go\"")), "  }\n}\n"));
            string two = All("{ \"layers.x\": {}, \"layers.y\": {} }", "b"); Ok("layers keep the order written", new Source(two).Root["layers"].Kids.Select(k => k.Name).SequenceEqual(new[] { "b", "x", "y", "top hat" }), two);
            Refuses("a misspelt place", "did you mean \"tracks\"", () => Set("clips.go.trakcs.up", "{}")); Refuses("a part without its section", "named with its section", () => Set("hat", "{}")); Refuses("two of one name", "may be bones.b or layers.b", () => Set("b", "{}")); Refuses("a gap in a list", "[2] adds to its end", () => Set("clips.go.tracks.up.keys[5]", "[1, 0]")); Refuses("two names for a layer", "\"q\"", () => Set("layers.p", "{ \"name\": \"q\" }"));

            // the file
            int Run(out string said, params string[] args) { var was = Console.Out; var w = new StringWriter(); Console.SetOut(w); try { return Program.Main(args); } finally { Console.SetOut(was); said = w.ToString(); } }
            string dir = Path.Combine(Path.GetTempPath(), "woora-edit-" + Guid.NewGuid().ToString("N")), rig = Path.Combine(dir, "rig.json"); Directory.CreateDirectory(dir);
            try
            {
                string win = "\uFEFF" + "{\n  \"woora\": 1, \"canvas\": [400, 400], // 한글\n  \"bones\": {\n    \"a\": { \"at\": [100, 100] }\n  }\n}\n".Replace("\n", "\r\n"); byte[] old = new System.Text.UTF8Encoding(false).GetBytes(win); File.WriteAllBytes(rig, old);
                Ok("an error is not written", Run(out var said, "set", rig, "bones.b", "{\"parent\":\"x\",\"at\":[1,2]}") == 1 && File.ReadAllBytes(rig).SequenceEqual(old) && said.Contains("bones.b.parent"), said);
                Ok("parts that need each other", Run(out said, "set", rig, "bones.b", "{\"parent\":\"d\",\"at\":[1,2]}", "bones.d", "{\"at\":[1,2]}") == 0, said); string now = new System.Text.UTF8Encoding(false).GetString(File.ReadAllBytes(rig));
                Ok("line ends and mark stay", now == win.Replace("[100, 100] }\r\n", "[100, 100] },\r\n    \"b\": {\"parent\":\"d\",\"at\":[1,2]},\r\n    \"d\": {\"at\":[1,2]}\r\n"), now); Ok("what is in use stays", Run(out said, "set", rig, "bones.d", "remove") == 1 && said.Contains("bones.d is used by bones.b"), said);
                File.WriteAllText(rig, Small.Replace("\"bind\": \"a\"", "\"bind\": \"gone\"")); Ok("an old error does not stop a change", Run(out said, "set", rig, "clips.go.length", "2") == 0 && said.Contains("errorsBefore") && File.ReadAllText(rig).Contains("\"length\": 2"), said); Ok("nothing to change", Run(out said, "set", rig, "layers.b", "--behind", "top hat") == 0 && said.Contains("\"saved\": false") && !said.Contains("moved"), said); Ok("get prints it", Run(out said, "get", rig, "clips.go.length") == 0 && said.Contains("\"length\": 2"), said);
            }
            finally { Directory.Delete(dir, true); }

            // every part of every example: shown, set to itself, and taken out. Whoever the format then misses it in must be among "used by"
            foreach (var path in new[] { "danmu" }.Concat(Directory.GetDirectories(Path.Combine(FollowRepo(), "examples")).Select(d => "examples/" + Path.GetFileName(d))).Select(d => Path.Combine(FollowRepo(), d, "rig.json")).Where(File.Exists))
            {
                string text = File.ReadAllText(path).Replace("\r\n", "\n"); var all = new Source(text); var none = new AlphaImage { W = 1, H = 1, A = new byte[] { 255 } }; List<Issue> Errors(string t) => Rig.Load(t, _ => none, true).Issues.Where(i => i.Level == "error").ToList(); string name = Path.GetFileName(Path.GetDirectoryName(path)) + " "; int had = Errors(text).Count; Ok(name + "loads", had == 0);
                foreach (var p in all.Parts())
                {
                    string same = Set(p.Path, all.Value(p.At), text: text); if (same != text) Ok(name + p.Path + " set to itself", false); passed++;
                    string less = Set(p.Path, null, text: text); var left = new Source(less); Ok(name + p.Path + " is out", left.Parts().Count == all.Parts().Count - 1 && left.Parts().Select(x => x.Path).SequenceEqual(all.Parts().Where(x => x != p).Select(x => x.Path)));
                    foreach (var i in Errors(less).Where(i => !i.Message.Contains("its own ancestor") && !i.ToString().Contains("has no parent"))) // said of what hangs farther down from a bone that is gone
                    { var at = left.Find(i.Path, out var near, out _) ?? near; while (at.Parent != null && at.Parent.Parent != left.Root) at = at.Parent; if (at.Parent == null) continue; string user = Program.PathOf(at); Ok($"{name}{p.Path} is used by {user}", p.UsedBy.Any(u => u.Path == user), i.ToString()); }
                }
            }
        }
    }
}
