using System;
using System.Linq;
using Woora.Cli;

namespace Woora.Tests
{
    static partial class Tests
    {
        static void DiffTests()
        {
            // two ropes, each with a picture of its own, swung by the bone they hang from
            string Two(string freq, string width = "100") => ("'bones':{'a':{'at':[200,100]}},'chains':{'p':{'parent':'a','path':[[100,100],[100,200]],'bones':2,'spring':{'freq':2}},'q':{'parent':'a','path':[[300,100],[300,200]],'bones':2,'spring':{'freq':" + freq + "}}},"
                + "'layers':[{'name':'P','at':[50,100],'bind':{'base':'a','chains':['p']}},{'name':'Q','at':[" + (width == "100" ? "250" : "260") + ",100],'bind':{'base':'a','chains':['q']}}],'clips':{'i':{'length':1,'tracks':{'a.x':{'wave':[[30,1,0]]}}}}").Replace('\'', '"');
            var v = new View { W = 400, H = 400, Scale = 0.5f };
            Program.Scene Of(string x, string y, bool play)
            {
                var a = Make(x); var b = Make(y); var ra = new Raster(a.Rig, i => Img); var rb = new Raster(b.Rig, i => Img); if (play) { a.Play("i"); b.Play("i"); }
                return Program.Compare("s", a, b, s => ra.Draw(s, v, null), s => rb.Draw(s, v, null), Enumerable.Range(0, play ? 10 : 1).Select(n => ($"{n}", (Action<Skel, bool>)((s, first) => { if (n == 0) s.Settle(); else s.Update(0.1f); }))));
            }
            var d = Of(Two("2"), Two("2"), true); Ok("a rig does not differ from itself", d.Same && d.Box == null, $"{d.Pixels}% {d.Layers.Count} layers");
            d = Of(Two("2"), Two("0.8"), false); Ok("a softer spring looks the same at rest", d.Same, $"{d.Pixels}% {d.Layers.Count} layers");
            d = Of(Two("2"), Two("0.8"), true); Ok("but not in motion, and only what hangs on it moves", d.Layers.Count == 1 && d.Layers[0].name == "Q" && d.Layers[0].px > 2 && d.Pixels > 0, string.Join(" ", d.Layers)); Ok("the box lies around it", d.Box != null && d.Box[0] > 100, d.Box == null ? "none" : string.Join(" ", d.Box));
            d = Of(Two("2"), Two("2", "moved"), false); Ok("a layer put elsewhere is seen in the picture", d.Pixels > 0 && d.Box[0] >= 124 && d.Box[2] <= 181, d.Box == null ? "none" : string.Join(" ", d.Box));

            // what no picture shows: an outline and an attachment point
            string Game(string more) => ("'bones':{'a':{'at':[200,100]}},'layers':[{'name':'P','at':[50,100],'bind':'a'}]," + more).Replace('\'', '"');
            d = Of(Game("'areas':{'h':{'bind':'a','ellipse':[100,100,40,30]}},'points':{'p':{'bone':'a','at':[100,100],'angle':10}}"), Game("'areas':{'h':{'bind':'a','ellipse':[106,100,40,30]}},'points':{'p':{'bone':'a','at':[100,100],'angle':350}}"), false);
            Ok("areas and points are compared too", d.Same && d.Marks.Count == 2, string.Join(" ", d.Marks)); Near("an area moved over", d.Marks[0].px, 6, 1e-3f); Near("a point turned, the short way round", d.Marks[1].turn, 20, 1e-3f);

            var x1 = Solid(10, 10, 255); var y1 = Solid(10, 10, 255); y1.Px[4 * 23] += 2; Ok("a shade nobody sees does not count", Program.Differ(x1, y1).share == 0);
            y1.Px[4 * 23] += 1; var (share, box) = Program.Differ(x1, y1); Near("one pixel of a hundred", share, 1, 1e-4f); Ok("and where it is", box.SequenceEqual(new[] { 3, 2, 4, 3 }), string.Join(" ", box));

            var many = Program.Together(Enumerable.Range(0, 500), i => i * i); Ok("together keeps the order", many.Select((q, i) => q == i * i).All(q => q));
            string said = null; try { Program.Together(Enumerable.Range(0, 50), i => i == 7 ? throw new ArgumentException("seven") : i); } catch (ArgumentException e) { said = e.Message; } Ok("and passes an error on as it was", said == "seven", said);
            // figures of one rig on many threads move exactly as they do alone
            var rig = Make(Two("2")).Rig; float[] Go(int i) { var s = new Skel(rig); s.Play("i"); s.Settle(); for (int n = 0; n < 60; n++) s.Update(1 / 60f + i * 1e-4f); return rig.Layers.SelectMany(l => s.Vertices(l)).ToArray(); }
            var alone = Enumerable.Range(0, 32).Select(Go).ToArray(); var crowd = Program.Together(Enumerable.Range(0, 32), Go); Ok("together moves as alone", alone.Select((q, i) => q.SequenceEqual(crowd[i])).All(q => q));
        }
    }
}
