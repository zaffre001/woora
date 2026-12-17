// Openings: two lines that keep their thickness, what lies between them, and what is inside.
using System;
using System.Linq;

namespace Woora.Tests
{
    static partial class Tests
    {
        static void OpeningTests()
        {
            string J(string s) => s.Replace('\'', '"');
            // every picture is 100 x 100 at (100,100). The lips are drawn shut, along y 150; the inside is drawn open, from 120 to 180
            const string Shut = "[[110,150],[150,150],[190,150]]", Top = "[[110,150],[130,126],[150,120],[170,126],[190,150]]", Low = "[[110,150],[130,174],[150,180],[170,174],[190,150]]", Wide = "[[105,150],[150,130],[195,150]]";
            string L(string name, string more = "") => "{'name':'" + name + "','image':'x.png','at':[100,100],'bind':'a','mesh':2" + more + "}";
            string Layers = ",'layers':[" + L("in") + "," + L("tongue", ",'clip':'in'") + "," + L("low") + "," + L("up") + "]";
            string Body(string keys, string parts = null, string by = "'open'") => Bones + J(Layers + ",'controls':{'open':{'range':[0,1],'drive':{}},'wide':{'range':[0,1],'drive':{}}},'openings':{'m':{'by':" + by + "," + (parts ?? "'upper':{'up':" + Shut + "},'lower':{'low':" + Shut + "},'fill':{'in':{'upper':" + Top + ",'lower':" + Low + "}},'inside':{'tongue':'lower'}") + ",'keys':[" + keys + "]}}");
            string keys2 = "{'at':0,'upper':" + Shut + "},{'at':1,'upper':" + Top + ",'lower':" + Low + "}";
            Skel At(string body, params (string n, float v)[] set) { var q = Make(body); foreach (var (n, v) in set) q.Set(n, v); q.Update(0.02f); return q; }
            (float x, float y) Goes(Skel s, string layer, float x, float y)
            {
                var l = s.Rig.Layers.Find(q => q.Name == layer); var v = s.Vertices(l); var r = l.Rest;
                for (int t = 0; t < l.Tris.Length; t += 3)
                {
                    int a = 2 * l.Tris[t], b = 2 * l.Tris[t + 1], c = 2 * l.Tris[t + 2]; float ux = r[b] - r[a], uy = r[b + 1] - r[a + 1], wx = r[c] - r[a], wy = r[c + 1] - r[a + 1], d = ux * wy - uy * wx, p = ((x - r[a]) * wy - (y - r[a + 1]) * wx) / d, q = (ux * (y - r[a + 1]) - uy * (x - r[a])) / d;
                    if (p < -1e-3f || q < -1e-3f || p + q > 1.001f) continue; return (v[a] + p * (v[b] - v[a]) + q * (v[c] - v[a]), v[a + 1] + p * (v[b + 1] - v[a + 1]) + q * (v[c + 1] - v[a + 1]));
                }
                return (float.NaN, float.NaN);
            }
            void Is(string what, (float x, float y) p, float x, float y, float tol = 0.3f) => Ok(what, Math.Abs(p.x - x) <= tol && Math.Abs(p.y - y) <= tol, $"got {p.x}, {p.y}, want {x}, {y}");

            // shut and wide open the lines are where the keys say, half way in between
            var s = At(Body(keys2)); Ok("an opening is a form", s.Rig.Forms.Count == 1 && s.Rig.Forms[0].Opening && s.Rig.Forms[0].Nodes.All(n => n == FormNode.Written || n == FormNode.Between));
            Is("shut, the lip is as drawn", Goes(s, "up", 150, 150), 150, 150, 0.01f); Is("shut, the inside is flat at the top", Goes(s, "in", 150, 120), 150, 150); Is("and at the bottom", Goes(s, "in", 150, 180), 150, 150); Is("also its margin", Goes(s, "in", 150, 190), 150, 150, 0.5f);
            s = At(Body(keys2), ("open", 1)); Is("open, upper", Goes(s, "up", 150, 150), 150, 120); Is("open, lower", Goes(s, "low", 150, 150), 150, 180); Is("open, upper at the side", Goes(s, "up", 130, 150), 130, 126); Is("open, the inside is as drawn", Goes(s, "in", 140, 140), 140, 140, 0.01f); Is("as drawn beyond the lines", Goes(s, "in", 150, 195), 150, 195, 0.01f);
            s = At(Body(keys2), ("open", 0.5f)); Is("half, upper", Goes(s, "up", 150, 150), 150, 135); Is("half, lower", Goes(s, "low", 150, 150), 150, 165); Is("half, the inside reaches the lip", Goes(s, "in", 150, 120), 150, 135); Is("the middle stays in the middle", Goes(s, "in", 150, 150), 150, 150);

            // the point of it all: lines are as thick as drawn, at every opening and everywhere along them
            foreach (float open in new[] { 0, 0.05f, 0.1f, 0.3f, 0.5f, 0.8f, 1 })
            {
                s = At(Body(keys2), ("open", open)); float least = 9, most = 0;
                foreach (var name in new[] { "up", "low" }) for (float x = 114; x <= 186; x += 4)
                    { var (ax, ay) = Goes(s, name, x - 0.5f, 150); var (bx, by) = Goes(s, name, x + 0.5f, 150); var (ux, uy) = Goes(s, name, x, 148); var (lx, ly) = Goes(s, name, x, 152); float len = MathF.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay)), thick = Math.Abs((lx - ux) * (by - ay) - (ly - uy) * (bx - ax)) / len; least = Math.Min(least, thick); most = Math.Max(most, thick); }
                Ok($"thickness at {open}", least > 3.8f && most < 4.2f, $"{least} to {most}, drawn 4");
            }
            // the tongue goes along with the lower line and keeps its size
            s = At(Body(keys2), ("open", 0)); var t1 = Goes(s, "tongue", 140, 160); var t2 = Goes(s, "tongue", 160, 180); Is("the tongue rides", t1, 140, 130, 0.01f); Ok("and is not squashed", Math.Abs(t2.x - t1.x - 20) < 0.01f && Math.Abs(t2.y - t1.y - 20) < 0.01f);
            s = At(Body(keys2, "'upper':{'up':" + Shut + "},'fill':{'in':{'upper':" + Top + ",'lower':" + Low + "}},'inside':{'tongue':'upper'}"), ("open", 0)); Is("teeth ride on the upper line", Goes(s, "tongue", 140, 160), 140, 190, 0.01f);

            // two controls: the corner is the sum, as lines, unless it is written
            string two = "{'at':[0,0],'upper':" + Shut + "},{'at':[1,0],'upper':" + Top + ",'lower':" + Low + "},{'at':[0,1],'upper':" + Wide + ",'lower':[[105,150],[150,170],[195,150]]}", by2 = "['open','wide']";
            s = At(Body(two, null, by2), ("open", 1), ("wide", 1)); Ok("sum", s.Rig.Forms[0].Nodes.Count(n => n == FormNode.Sum) == 1); Is("the corner adds up", Goes(s, "up", 150, 150), 150, 100, 0.5f); Is("also its ends", Goes(s, "up", 110, 150), 105, 150, 1);
            s = At(Body(two + ",{'at':[1,1],'upper':" + Wide + ",'lower':" + Low + "}", null, by2), ("open", 1), ("wide", 1)); Is("a written corner", Goes(s, "up", 150, 150), 150, 130);

            // nothing turns over on the way, and what runs every frame costs no memory
            s = Make(Body(keys2)); int turned = 0; for (int i = 0; i <= 50; i++) { s.Set("open", i / 50f); s.Update(0.02f); foreach (var l in s.Rig.Layers) { var v = s.Vertices(l); for (int t = 0; t < l.Tris.Length; t += 3) { int a = 2 * l.Tris[t], b = 2 * l.Tris[t + 1], c = 2 * l.Tris[t + 2]; if (l.Name != "in" && Math.Abs(l.Rest[a + 1] - 150) > 4) continue; // a lip is thin: far from its line a picture has nothing
                 if ((v[b] - v[a]) * (v[c + 1] - v[a + 1]) - (v[b + 1] - v[a + 1]) * (v[c] - v[a]) < -0.01f) turned++; } } }
            Ok("no triangle turns over", turned == 0, $"{turned}");
            long before = GC.GetAllocatedBytesForCurrentThread(); for (int i = 0; i < 100; i++) { s.Set("open", i / 100f); s.Update(0.01f); s.Vertices(s.Rig.Layers[0]); } Ok("no memory per frame", GC.GetAllocatedBytesForCurrentThread() == before);

            Error("no key at 0", Body("{'at':1,'upper':" + Top + "}"), "openings.m.keys", "a key at 0 is required"); Error("lines that cross", Body("{'at':0,'upper':" + Shut + "},{'at':1,'upper':" + Low + ",'lower':" + Top + "}"), "openings.m.keys[1]", "above the upper");
            Error("right to left", Body(keys2.Replace("[[110,150],[150,150],[190,150]]", "[[190,150],[110,150]]")), "openings.m.keys[0].upper", "left to right"); Error("inside without a clip", Body(keys2, "'upper':{'up':" + Shut + "},'inside':{'low':'lower'}"), "openings.m.inside.low", "must be clipped");
            Error("a layer twice", Body(keys2, "'upper':{'up':" + Shut + "},'lower':{'up':" + Shut + "}"), "openings.m.lower.up", "there twice"); Error("no layers", Body(keys2, "'notes':1"), "openings.m", "needs layers"); Error("a wrong side", Body(keys2, "'fill':{'in':{'upper':" + Top + ",'lower':" + Low + "}},'inside':{'tongue':'middle'}"), "openings.m.inside.tongue", "expected \"upper\" or \"lower\"");
            Error("three controls", Body(keys2, null, "['open','wide','a.x']"), "openings.m.by", "one or two"); Error("unknown control", Body(keys2, null, "'opne'"), "openings.m.by", "open"); Error("a name that is taken", Body(keys2).Replace("\"m\":", "\"open\":"), "openings.open", "already used");
            Ok("a line beside the picture", Load(Body(keys2, "'upper':{'up':[[110,50],[190,50]]}")).Issues.Any(i => i.Message.Contains("leaves the picture")));
        }
    }
}
