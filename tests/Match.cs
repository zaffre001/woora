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

            var big = Program.Resized(whole, 512, 512); Ok("resized: size", big.W == 512 && big.H == 512); var flat = Solid(40, 30, 200); var small = Program.Resized(flat, 13, 10); Ok("resized: a plain picture stays plain", Enumerable.Range(0, 130).All(i => Enumerable.Range(0, 4).All(c => small.Px[4 * i + c] == flat.Px[c])));
            var edge = Program.Resized(whole, 64, 64); Ok("resized: the empty part gives no dark rim", Enumerable.Range(0, 64 * 64).All(i => edge.Px[4 * i + 3] == 0 || edge.Px[4 * i] > 100)); Ok("resized: the same size is the same picture", Program.Resized(whole, 256, 256) == whole);
        }
    }
}
