using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Woora.Tests
{
    static partial class Tests
    {
        // In 0.5.0 a line break was lost after a comment in SkelPlayer.Reserve, and the allocations that followed it became part of the comment (#27).
        // It compiled, and nothing ran the Unity player before the release. So no comment in the C# may hold a statement: an assignment or a call that ends with ';'.
        static readonly Regex Statement = new Regex(@"\b[A-Za-z_]\w*(\[[^\]]*\])?\s*([-+*/]?=)\s*[^;=]+;|\b[A-Za-z_][\w.]*(<[^>]*>)?\([^()]*(\([^()]*\))*[^()]*\)\s*;");

        /// <summary>What follows // on a line, outside strings and characters, or null.</summary>
        static string LineComment(string line)
        {
            char quote = '\0';
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (quote != '\0') { if (c == '\\') i++; else if (c == quote) quote = '\0'; }
                else if (c == '"' || c == '\'') quote = c;
                else if (c == '/' && i + 1 < line.Length && line[i + 1] == '/') return line.Substring(i + 2);
            }
            return null;
        }
        static bool HoldsStatement(string line) { var c = LineComment(line); return c != null && !c.StartsWith("/") && Statement.IsMatch(c); } // /// is documentation

        static void CommentTests()
        {
            Ok("comment: the line of 0.5.0 is found", HoldsStatement("            int moving = r.Bones.Count; bones = Keep<Mat>(moving); // with the pieces that have come off parts = Keep<Part>(most); places = Keep<Vector3>(vertices);"));
            Ok("comment: a call is found", HoldsStatement("x = 1; // then Draw();"));
            Ok("comment: words are not", !HoldsStatement("x = 1; // Draw: it may have been told things since it was built"));
            Ok("comment: an example in words is not", !HoldsStatement("public Skel Skel => skel; // Skel.Set(\"blink\", 1), Skel.Play(\"idle\", 0.3f) ..."));
            Ok("comment: // in a string is not one", !HoldsStatement("var u = \"https://example.com/a\"; f(u);"));

            string repo = FollowRepo(); int seen = 0;
            foreach (var dir in new[] { "unity", "unity-vtuber", "godot/src", "cli", "tests" })
            {
                var root = Path.Combine(repo, dir); if (!Directory.Exists(root)) continue;
                foreach (var f in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
                {
                    var lines = File.ReadAllLines(f); seen++;
                    for (int i = 0; i < lines.Length; i++) if (HoldsStatement(lines[i])) Ok($"no statement in a comment: {Path.GetRelativePath(repo, f)}:{i + 1}", false, lines[i].Trim());
                }
            }
            Ok("comment: the C# was found", seen > 50, $"{seen} files");
        }
    }
}
