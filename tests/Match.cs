using System;
using System.Linq;
using Woora.Cli;

namespace Woora.Tests
{
    static partial class Tests
    {
        static void MatchTests()
        {
            // a round figure with fine stripes on an empty ground
            Picture Striped(Func<int, int, (int r, int g, int b, int a)> change = null)
            {
                var p = new Picture(256, 256);
                for (int y = 0; y < 256; y++) for (int x = 0; x < 256; x++)
                    {
                        bool on = (x - 128) * (x - 128) + (y - 128) * (y - 128) < 110 * 110; int v = x / 2 % 2 == 0 ? 170 : 110; var c = (r: v, g: v, b: v, a: on ? 255 : 0); if (change != null && on) { var d = change(x, y); c = (v + d.r, v + d.g, v + d.b, 255 + d.a); if (d.a == 1) c = (140, 140, 140, 255); }
                        int o = 4 * (y * 256 + x); p.Px[o] = (byte)c.r; p.Px[o + 1] = (byte)c.g; p.Px[o + 2] = (byte)c.b; p.Px[o + 3] = (byte)c.a;
                    }
                return p;
            }
            bool Here(int x, int y) => x >= 96 && x < 160 && y >= 96 && y < 160; var whole = Striped(); string Say(Program.Likeness m) => string.Join(" ", m.Spots.Select(s => $"{s.Kind}[{string.Join(",", s.Box)}]{s.By:0.#}"));
            void One(string name, string kind, Picture figure, Func<Program.Likeness, bool> more = null)
            {
                var m = Program.Match(whole, figure); Ok("match: " + name, m.Spots.Count == 1 && m.Spots[0].Kind == kind && m.Spots[0].Box.SequenceEqual(new[] { 96, 96, 160, 160 }) && (more == null || more(m)), Say(m));
            }
            var same = Program.Match(whole, whole); Ok("match: a picture is like itself", same.Spots.Count == 0 && same.Like == 100 && same.CutOut && same.Missing == 0 && same.Extra == 0, Say(same));
            One("stripes that went", "blurred", Striped((x, y) => Here(x, y) ? (0, 0, 0, 1) : (0, 0, 0, 0)), m => m.Spots[0].By < 0.1f);
            One("a darker part", "darker", Striped((x, y) => Here(x, y) ? (-30, -30, -30, 0) : (0, 0, 0, 0)), m => Math.Abs(m.Spots[0].By - 30) < 0.01f && m.Like > 80 && m.Like < 95);
            One("a lighter part", "lighter", Striped((x, y) => Here(x, y) ? (30, 30, 30, 0) : (0, 0, 0, 0)));
            One("another colour as bright", "other colour", Striped((x, y) => Here(x, y) ? (28, -14, 0, 0) : (0, 0, 0, 0)));
            One("lines of its own", "busy", Striped((x, y) => Here(x, y) ? (x / 2 % 2 == 0 ? 45 : -45, x / 2 % 2 == 0 ? 45 : -45, x / 2 % 2 == 0 ? 45 : -45, 0) : (0, 0, 0, 0)), m => m.Spots[0].By > 2);
            One("a hole", "missing", Striped((x, y) => Here(x, y) ? (0, 0, 0, -255) : (0, 0, 0, 0)), m => m.Missing > 8 && m.Missing < 11);
            One("stripes elsewhere", "different", Striped((x, y) => Here(x, y) ? ((x / 2 % 2 == 0 ? -60 : 60), (x / 2 % 2 == 0 ? -60 : 60), (x / 2 % 2 == 0 ? -60 : 60), 0) : (0, 0, 0, 0)));
            var faint = Program.Match(whole, Striped((x, y) => (5, 5, 5, 0))); Ok("match: a shade nobody sees does not count", faint.Spots.Count == 0 && faint.Like == 100, Say(faint));
            var past = Program.Match(Striped((x, y) => Here(x, y) ? (0, 0, 0, -255) : (0, 0, 0, 0)), whole); Ok("match: what the original lacks", past.Spots.Count == 1 && past.Spots[0].Kind == "extra" && past.Extra > 8, Say(past));

            // an original with its background says nothing about the rim of the figure
            var ground = Striped(); for (int i = 0; i < ground.Px.Length; i += 4) if (ground.Px[i + 3] == 0) { ground.Px[i] = 40; ground.Px[i + 1] = 90; ground.Px[i + 2] = 200; ground.Px[i + 3] = 255; }
            var behind = Program.Match(ground, whole); Ok("match: a background is left out", behind.Spots.Count == 0 && !behind.CutOut && behind.Like == 100, Say(behind));
            Ok("match: the background is the colour of the edges", behind.Ground != null && behind.Ground.SequenceEqual(new byte[] { 40, 90, 200 }) && behind.Known && behind.Missing == 0 && behind.Extra == 0 && behind.Ok, string.Join("; ", behind.Why));
            Ok("match: a picture is like itself, and says so", same.Ok && same.Why.Count == 0);

            // a suitcase and its tag; the figure lost the tag. like stays at 100, since it only counts where both are drawn
            Picture Case(bool tag, (int r, int g, int b, int a) bg)
            {
                var p = new Picture(128, 96);
                for (int y = 0; y < 96; y++) for (int x = 0; x < 128; x++)
                    {
                        var c = x >= 16 && x < 80 && y >= 24 && y < 72 ? (120, 70, 30, 255) : tag && x >= 90 && x < 110 && y >= 30 && y < 50 ? (230, 200, 40, 255) : bg;
                        int o = 4 * (y * 128 + x); p.Px[o] = (byte)c.Item1; p.Px[o + 1] = (byte)c.Item2; p.Px[o + 2] = (byte)c.Item3; p.Px[o + 3] = (byte)c.Item4;
                    }
                return p;
            }
            var bare = Case(false, (0, 0, 0, 0));
            var clear = Program.Match(Case(true, (0, 0, 0, 0)), bare); string Why(Program.Likeness m) => $"like {m.Like} missing {m.Missing} {Say(m)} / {string.Join("; ", m.Why)}";
            Ok("match: a part gone, against a transparent original", clear.Like == 100 && clear.CutOut && Math.Abs(clear.Missing - 100f * 16 * 16 / (64 * 48 + 20 * 20)) < 0.01f && !clear.Ok && clear.Spots.Any(s => s.Kind == "missing") && clear.Why.Any(w => w.StartsWith("missing: 7.37%")), Why(clear));
            var white = Program.Match(Case(true, (255, 255, 255, 255)), bare);
            Ok("match: a part gone, against an original on white", white.Like == 100 && !white.CutOut && white.Ground != null && white.Ground.All(c => c == 255) && Math.Abs(white.Missing - clear.Missing) < 0.01f && !white.Ok && white.Spots.Any(s => s.Kind == "missing"), Why(white));
            var kept = Program.Match(Case(true, (255, 255, 255, 255)), Case(true, (0, 0, 0, 0))); Ok("match: nothing gone, against an original on white", kept.Ok && kept.Missing == 0 && kept.Extra == 0, Why(kept));
            var more = Program.Match(Case(false, (255, 255, 255, 255)), Case(true, (0, 0, 0, 0))); Ok("match: a part too many, against an original on white", !more.Ok && more.Extra > 7 && more.Spots.Any(s => s.Kind == "extra"), Why(more));
            var scene = Case(true, (0, 0, 0, 0)); for (int i = 0; i < scene.Px.Length; i += 4) if (scene.Px[i + 3] == 0) { int x = i / 4 % 128; scene.Px[i] = (byte)(2 * x); scene.Px[i + 1] = 100; scene.Px[i + 2] = (byte)(255 - 2 * x); scene.Px[i + 3] = 255; }
            var unseen = Program.Match(scene, bare);
            Ok("match: against a scene, missing is unknown and not ok", unseen.Like == 100 && unseen.Spots.Count == 0 && !unseen.Known && unseen.Ground == null && !unseen.Ok && unseen.Why.Count == 1 && unseen.Why[0].StartsWith("missing and extra unknown"), Why(unseen));

            var big = Program.Resized(whole, 512, 512); Ok("resized: size", big.W == 512 && big.H == 512); var flat = Solid(40, 30, 200); var small = Program.Resized(flat, 13, 10); Ok("resized: a plain picture stays plain", Enumerable.Range(0, 130).All(i => Enumerable.Range(0, 4).All(c => small.Px[4 * i + c] == flat.Px[c])));
            var edge = Program.Resized(whole, 64, 64); Ok("resized: the empty part gives no dark rim", Enumerable.Range(0, 64 * 64).All(i => edge.Px[4 * i + 3] == 0 || edge.Px[4 * i] > 100)); Ok("resized: the same size is the same picture", Program.Resized(whole, 256, 256) == whole);
        }
    }
}
