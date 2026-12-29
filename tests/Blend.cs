using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Woora.Cli;

namespace Woora.Tests
{
    static partial class Tests
    {
        static Picture Flat(int w, int h, byte r, byte g, byte b, byte a) { var p = new Picture(w, h); for (int i = 0; i < p.Px.Length; i += 4) { p.Px[i] = r; p.Px[i + 1] = g; p.Px[i + 2] = b; p.Px[i + 3] = a; } return p; }

        static void BlendTests()
        {
            // under: 100x100 at 100,100. over: 100x100 at 150,100, so its right half has nothing below but the background
            var under = Flat(100, 100, 200, 100, 50, 255); var thin = Flat(100, 100, 200, 100, 50, 128); var over = Flat(100, 100, 100, 200, 150, 255); var mask = Flat(100, 100, 0, 0, 0, 51);
            Picture Of(string n) => n == "under.png" ? under : n == "thin.png" ? thin : n == "mask.png" ? mask : over;
            Skel Two(string mode, string below = "under", string more = "", string first = "", string rest = "")
            {
                var r = Rig.Load(("{'woora':1,'canvas':[400,400],'bones':{'a':{'at':[100,100]}},'layers':[" + first + "{'name':'below','image':'" + below + ".png','at':[100,100],'bind':'a'},{'name':'over','at':[150,100],'bind':'a'" + (mode == null ? "" : ",'blend':'" + mode + "'") + more + "}]" + rest + "}").Replace('\'', '"'), n => Of(n).Alpha());
                if (!r.Ok) throw new Exception(string.Join("\n", r.Issues)); return new Skel(r);
            }
            Picture Draw(Skel s, float[] bg) => new Raster(s.Rig, Of).Draw(s, new View { W = 400, H = 400, Scale = 1 }, bg);
            void Dot(string what, Picture p, int x, params int[] want)
            {
                int o = 4 * (150 * 400 + x); bool ok = true; for (int c = 0; c < 4; c++) ok &= Math.Abs(p.Px[o + c] - want[c]) <= 1;
                Ok(what, ok, $"got {p.Px[o]} {p.Px[o + 1]} {p.Px[o + 2]} {p.Px[o + 3]}, want {string.Join(" ", want)}");
            }
            var grey = new[] { 0.4f, 0.4f, 0.4f }; const int On = 175, Off = 225; // on the picture below, and beside it, where the background is 102
            int[] Want(string mode, float a, params float[] d)
            {
                var c = new float[] { 100, 200, 150 }; var o = new int[4]; o[3] = 255;
                for (int i = 0; i < 3; i++) { float D = d[i] / 255, C = c[i] / 255; o[i] = (int)MathF.Round(255 * (D * (1 - a) + a * (mode == "multiply" ? D * C : mode == "screen" ? 1 - (1 - D) * (1 - C) : C))); if (mode == "add") o[i] = (int)MathF.Round(255 * Math.Min(1, D + a * C)); }
                return o;
            }

            // the numbers themselves, once: 200 100 50 below, 100 200 150 on top
            Dot("normal", Draw(Two("normal"), grey), On, 100, 200, 150, 255); Dot("multiply", Draw(Two("multiply"), grey), On, 78, 78, 29, 255); Dot("add", Draw(Two("add"), grey), On, 255, 255, 200, 255); Dot("screen", Draw(Two("screen"), grey), On, 222, 222, 171, 255);
            Ok("normal is the default", Draw(Two(null), null).Px.SequenceEqual(Draw(Two("normal"), null).Px));
            foreach (var mode in new[] { "normal", "multiply", "add", "screen" })
            {
                var s = Two(mode); Dot(mode + " on the background", Draw(s, grey), Off, Want(mode, 1, 102, 102, 102));
                s.Set("over.alpha", -0.6f); s.Update(0); Dot(mode + " at alpha 0.4", Draw(s, grey), On, Want(mode, 0.4f, 200, 100, 50));
                s.Set("over.alpha", -1); s.Update(0); Dot(mode + " at alpha 0", Draw(s, grey), On, 200, 100, 50, 255);
                // with nothing below, every mode shows the layer as it is
                s = Two(mode); Dot(mode + " on nothing", Draw(s, null), Off, 100, 200, 150, 255); s.Set("over.alpha", -0.6f); s.Update(0); Dot(mode + " on nothing at alpha 0.4", Draw(s, null), Off, 100, 200, 150, 102);
                // half of the pixel is covered below: half the mode, half the layer as it is. On a background, it blends with what the two make
                float h = 128 / 255f; var full = Want(mode, 1, 200, 100, 50); if (mode == "add") full = new[] { 200 + 100, 100 + 200, 50 + 150 };
                var half = new[] { 100, 200, 150 }.Select((c, i) => Math.Min(255, (int)MathF.Round(c + h * (full[i] - c)))).Append(255).ToArray(); Dot(mode + " on a half transparent layer", Draw(Two(mode, "thin"), null), On, half);
                Dot(mode + " on a half transparent layer and a background", Draw(Two(mode, "thin"), grey), On, Want(mode, 1, 102 + h * 98, 102 - h * 2, 102 - h * 52));
                // a clip of alpha 0.2 that covers the left half only
                s = Two(mode, "under", ",'clip':'m'", "{'name':'m','image':'mask.png','at':[100,100],'bind':'a'},"); s.Set("m.alpha", -1); s.Set("over.alpha", -0.5f); s.Update(0); var cut = Draw(s, grey);
                Dot(mode + " with a clip", cut, On, Want(mode, 0.1f, 200, 100, 50)); Dot(mode + " outside its clip", cut, Off, 102, 102, 102, 255);
                // hidden, and behind what it blended with
                s = Two(mode, "under", ",'hidden':true"); Dot(mode + " hidden", Draw(s, grey), On, 200, 100, 50, 255); s.Set("over.alpha", 1); s.Update(0); Dot(mode + " no longer hidden", Draw(s, grey), On, Want(mode, 1, 200, 100, 50));
                s = Two(mode, "under", "", "", ",'clips':{'i':{'length':1,'tracks':{'a.x':0},'order':[[0,{'over':{'behind':'below'}}]]}}"); s.Play("i"); s.Settle(); var back = Draw(s, grey); Dot(mode + " behind the other", back, On, 200, 100, 50, 255); Dot(mode + " behind, beside it", back, Off, Want(mode, 1, 102, 102, 102));
                s = Two(mode, "under", "", "", ",'skins':{'g':{'default':'on','options':{'on':['over'],'off':[]}}}"); Dot(mode + " worn", Draw(s, grey), On, Want(mode, 1, 200, 100, 50)); s.Wear("g", "off"); s.Update(0); Dot(mode + " taken off", Draw(s, grey), On, 200, 100, 50, 255);
                // drawn large and averaged down, and through the atlas, which keeps the mode
                var small = new Raster(Two(mode).Rig, Of).Draw(Two(mode), new View { W = 400, H = 400, Scale = 0.5f }, grey); int q = 4 * (75 * 200 + 87); var w = Want(mode, 1, 200, 100, 50); Ok(mode + " drawn small", Enumerable.Range(0, 3).All(c => Math.Abs(small.Px[q + c] - w[c]) <= 1));
            }
            var packed = Atlas.Pack(Two("screen").Rig, n => Of(n).Px); string text = "{\"woora\":1,\"canvas\":[400,400]," + Bones + ",\"layers\":[{\"name\":\"over\",\"at\":[0,0],\"bind\":\"a\",\"blend\":\"screen\"}]}"; Ok("the mode without the pictures", Atlas.Load(packed.ToJson()).LoadRig(text).Layers[0].Blend == Blend.Screen);

            // an edit of the mode is a difference
            Program.Scene Cmp(string x, string y, float[] bg) => Program.Compare("s", Two(x), Two(y), s => Draw(s, bg), s => Draw(s, bg), new[] { ("", (Action<Skel, bool>)((s, first) => s.Settle())) });
            var white = new float[] { 1, 1, 1 }; foreach (var (x, y) in new[] { ("normal", "multiply"), ("normal", "add"), ("multiply", "screen"), ("add", "screen") }) { var d = Cmp(x, y, white); Ok($"diff sees {x} become {y}", !d.Same && d.Pixels > 3 && d.Layers.Count == 0, $"{d.Pixels}%"); }
            Ok("diff sees no other change", Cmp("multiply", "multiply", white).Same);

            // messages
            string L(string v) => Bones + ",\"layers\":[{\"name\":\"L\",\"at\":[100,100],\"bind\":\"a\",\"blend\":" + v + "}]";
            Error("misspelled mode", L("\"mulitply\""), "layers[0].blend", "unknown blend mode \"mulitply\"did you mean \"multiply\"?"); Error("a mode there is not", L("\"overlay\""), "layers[0].blend", "use normal, multiply, add or screen"); Error("an empty mode", L("\"\""), "layers[0].blend", "use normal, multiply, add or screen"); Error("no text", L("2"), "layers[0].blend", "expected text");

            PsdTests(); PsdInfoTests(); ImportAgainTests();
        }

        static void PsdTests()
        {
            // layers of 2x2 pixels, back to front, and one folder around the last of them
            string dir = Path.Combine(Path.GetTempPath(), "woora-test-" + Guid.NewGuid().ToString("N")), file = Path.Combine(dir, "a.psd");
            byte[] Make(params (string name, string mode, int group)[] layers)
            {
                var b = new List<byte>(); void N(int v, int bytes) { for (int i = bytes - 1; i >= 0; i--) b.Add((byte)(v >> 8 * i)); } void T(string s) => b.AddRange(Encoding.ASCII.GetBytes(s));
                T("8BPS"); N(1, 2); N(0, 6); N(4, 2); N(8, 4); N(8, 4); N(8, 2); N(3, 2); N(0, 4); N(0, 4); int at = b.Count; N(0, 8); N(layers.Length, 2);
                foreach (var (name, mode, group) in layers)
                {
                    int side = group == 0 ? 2 : 0; N(1, 4); N(1, 4); N(1 + side, 4); N(1 + side, 4); N(4, 2); for (int c = 0; c < 4; c++) { N(c == 3 ? -1 : c, 2); N(2 + side * side, 4); }
                    T("8BIM"); T(mode); N(255, 1); N(0, 3); int pad = (4 - (name.Length + 1) % 4) % 4; N(8 + name.Length + 1 + pad + (group == 0 ? 0 : 16), 4); N(0, 8); N(name.Length, 1); T(name); N(0, pad); if (group != 0) { T("8BIMlsct"); N(4, 4); N(group, 4); }
                }
                foreach (var l in layers) for (int c = 0; c < 4; c++) { N(0, 2); if (l.group == 0) for (int i = 0; i < 4; i++) b.Add(255); }
                int len = b.Count - at - 4; for (int i = 0; i < 4; i++) { b[at + i] = (byte)(len >> 24 - 8 * i); b[at + 4 + i] = (byte)(len - 4 >> 24 - 8 * i); } return b.ToArray();
            }
            (string said, string rig) Import(params (string, string, int)[] layers)
            {
                Directory.CreateDirectory(dir); File.WriteAllBytes(file, Make(layers)); string to = Path.Combine(dir, "out"); var console = Console.Out; var o = new StringWriter();
                try { Console.SetOut(o); Program.Main(new[] { "import", file, "-o", to }); } finally { Console.SetOut(console); }
                string r = File.ReadAllText(Path.Combine(to, "rig.json")); Directory.Delete(dir, true); return (o.ToString(), r);
            }
            var (said, text) = Import(("base", "norm", 0), ("shade", "mul ", 0), ("glow", "lddg", 0), ("shine", "scrn", 0), ("tone", "over", 0), ("end", "norm", 3), ("odd", "zzzz", 0), ("hair", "mul ", 1), ("end", "norm", 3), ("face", "pass", 2));
            var rig = Rig.Load(text, n => Img.Alpha()); Ok("PSD modes", rig.Ok && string.Join(" ", rig.Layers.Select(l => $"{l.Name}:{l.Blend}")) == "base:Normal shade:Multiply glow:Add shine:Screen tone:Normal odd:Normal", text);
            Ok("normal is not written", text.Split("\"blend\"").Length == 4); Ok("import tells which modes it lost", said.Contains("\"blendModesLost\": [\"layer \\\"tone\\\": overlay\", \"layer \\\"odd\\\": zzzz\", \"folder \\\"hair\\\": multiply\"]"), said); Ok("import tells which it kept", said.Contains("\"blend\": \"multiply\"") && said.Contains("\"blend\": \"add\""), said);
            (said, text) = Import(("base", "norm", 0), ("end", "norm", 3), ("top", "norm", 0), ("face", "pass", 1)); Ok("import says nothing without any", !said.Contains("lend") && !text.Contains("blend"), said);
        }
    }
}
