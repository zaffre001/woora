// Pictures from a painting program: what a layer of a PSD has beside its pixels reaches the rig, or is named as lost.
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
        /// <summary>A layer of a PSD to write. Group: 1 is the head of a folder, 3 its end; a file has the end first.</summary>
        sealed class P
        {
            public string Name = "L", Mode = "norm", Keys = ""; public int X, Y, Side = 4, Group, Opacity = 255, Fill = 255, Flags; public bool Clip, NoAlpha;
            public int[] Mask; public byte[] MaskPx; public byte Outside; public int MaskFlags, Density = -1, Feather; public int Range = 0xFFFF;
        }
        static byte[] PsdOf(params P[] layers)
        {
            var b = new List<byte>(); void N(int v, int bytes) { for (int i = bytes - 1; i >= 0; i--) b.Add((byte)(v >> 8 * i)); } void T(string s) => b.AddRange(Encoding.Latin1.GetBytes(s));
            T("8BPS"); N(1, 2); N(0, 6); N(4, 2); N(8, 4); N(8, 4); N(8, 2); N(3, 2); N(0, 4); N(0, 4); int at = b.Count; N(0, 8); N(layers.Length, 2);
            void Len(int from) { int n = b.Count - from - 4; for (int i = 0; i < 4; i++) b[from + i] = (byte)(n >> 24 - 8 * i); }
            void Key(string key, Action body) { T("8BIM" + key); int from = b.Count; N(0, 4); body(); Len(from); if ((b.Count - from & 1) != 0) N(0, 1); }
            foreach (var l in layers)
            {
                int side = l.Group == 0 ? l.Side : 0; N(l.Y, 4); N(l.X, 4); N(l.Y + side, 4); N(l.X + side, 4); int mw = l.Mask == null ? 0 : l.Mask[2] * l.Mask[3];
                N((l.NoAlpha ? 3 : 4) + (l.Mask != null ? 1 : 0), 2); for (int c = 0; c < (l.NoAlpha ? 3 : 4); c++) { N(c == 3 ? -1 : c, 2); N(2 + side * side, 4); } if (l.Mask != null) { N(-2, 2); N(2 + mw, 4); }
                T("8BIM" + l.Mode); N(l.Opacity, 1); N(l.Clip ? 1 : 0, 1); N(l.Flags, 1); N(0, 1); int extra = b.Count; N(0, 4);
                int mask = b.Count; N(0, 4);
                if (l.Mask != null)
                {
                    N(l.Mask[1], 4); N(l.Mask[0], 4); N(l.Mask[1] + l.Mask[3], 4); N(l.Mask[0] + l.Mask[2], 4); N(l.Outside, 1); bool more = l.Density >= 0 || l.Feather > 0; N(l.MaskFlags | (more ? 16 : 0), 1);
                    if (more) { N((l.Density >= 0 ? 1 : 0) | (l.Feather > 0 ? 2 : 0), 1); if (l.Density >= 0) N(l.Density, 1); if (l.Feather > 0) b.AddRange(BitConverter.GetBytes((double)l.Feather).Reverse()); } else N(0, 2);
                    Len(mask);
                }
                N(8, 4); N(l.Range, 4); N(0xFFFF, 4); N(0, 4);      // blend-if, then an empty short name
                Key("luni", () => { N(l.Name.Length, 4); b.AddRange(Encoding.BigEndianUnicode.GetBytes(l.Name)); });
                if (l.Fill != 255) Key("iOpa", () => { N(l.Fill, 1); N(0, 3); }); if (l.Group != 0) Key("lsct", () => N(l.Group, 4));
                foreach (var k in l.Keys.Split('|', StringSplitOptions.RemoveEmptyEntries)) Key(k.Substring(0, 4), () => T(k.Substring(4)));
                Len(extra);
            }
            foreach (var l in layers)
            {
                int n = l.Group == 0 ? l.Side * l.Side : 0; for (int c = 0; c < (l.NoAlpha ? 3 : 4); c++) { N(0, 2); for (int i = 0; i < n; i++) b.Add((byte)(c == 3 ? 255 : 200)); }
                if (l.Mask != null) { N(0, 2); b.AddRange(l.MaskPx ?? new byte[l.Mask[2] * l.Mask[3]]); }
            }
            Len(at); int all = b.Count - at - 8; for (int i = 0; i < 4; i++) b[at + 4 + i] = (byte)(all >> 24 - 8 * i); return b.ToArray();
        }
        static void PsdInfoTests()
        {
            string dir = Path.Combine(Path.GetTempPath(), "woora-test-" + Guid.NewGuid().ToString("N")), file = Path.Combine(dir, "a.psd"), to = Path.Combine(dir, "out");
            (string said, Rig rig, Func<string, Picture> pic) Import(params P[] layers)
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true); Directory.CreateDirectory(dir); File.WriteAllBytes(file, PsdOf(layers)); var console = Console.Out; var o = new StringWriter();
                try { Console.SetOut(o); Program.Main(new[] { "import", file, "-o", to }); } finally { Console.SetOut(console); }
                var rig = Rig.Load(File.ReadAllText(Path.Combine(to, "rig.json")), n => Img.Alpha()); Ok("the rig of a PSD loads", rig.Ok, o.ToString());
                return (o.ToString(), rig, n => Png.Read(Path.Combine(to, "layers", n + ".png")));
            }
            int A(Picture p, int x, int y) => p.Px[4 * (y * p.W + x) + 3]; Layer Of(Rig r, string n) => r.Layers.First(l => l.Name == n);
            try
            {
                // opacity, fill and both
                var (said, rig, pic) = Import(new P { Name = "plain" }, new P { Name = "half", Opacity = 128 }, new P { Name = "fill", Fill = 51 }, new P { Name = "both", Opacity = 128, Fill = 128 });
                Ok("PSD opacity", A(pic("plain"), 1, 1) == 255 && A(pic("half"), 1, 1) == 128 && A(pic("fill"), 1, 1) == 51 && A(pic("both"), 1, 1) == 64, said); Ok("import tells the opacity", said.Contains("\"opacityInPicture\": 0.502") && !said.Contains("\"lost\""), said);
                Ok("the colour stays", pic("half").Px[4] == 200);

                // masks: inside, outside, switched off, thinned, softened
                var m = new byte[] { 255, 0, 100, 255 };
                (said, rig, pic) = Import(new P { Name = "in", X = 2, Y = 2, Mask = new[] { 3, 3, 2, 2 }, MaskPx = m, Outside = 255 }, new P { Name = "out", X = 2, Y = 2, Mask = new[] { 3, 3, 2, 2 }, MaskPx = m }, new P { Name = "off", Mask = new[] { 0, 0, 2, 2 }, MaskFlags = 2 },
                    new P { Name = "drawn", Mask = new[] { 0, 0, 4, 4 }, MaskFlags = 8 }, new P { Name = "thin", Mask = new[] { 0, 0, 4, 4 }, Density = 128 }, new P { Name = "soft", Mask = new[] { 0, 0, 4, 4 }, MaskPx = Enumerable.Repeat((byte)255, 16).ToArray(), Feather = 3 }, new P { Name = "gone", Mask = new[] { 0, 0, 4, 4 } }, new P { Name = "noalpha", NoAlpha = true, Mask = new[] { 0, 0, 4, 4 }, MaskPx = Enumerable.Repeat((byte)77, 16).ToArray() });
                var q = pic("in"); Ok("PSD mask inside", A(q, 0, 0) == 255 && A(q, 1, 1) == 255 && A(q, 2, 1) == 0 && A(q, 1, 2) == 100 && A(q, 2, 2) == 255);
                q = pic("out"); Ok("PSD mask outside", q.W == 2 && q.H == 2 && A(q, 0, 0) == 255 && A(q, 1, 0) == 0 && A(q, 0, 1) == 100 && said.Contains("\"at\": [3, 3]"), said);
                Ok("a mask that is off", A(pic("off"), 0, 0) == 255); Ok("a mask that the alpha already holds", A(pic("drawn"), 0, 0) == 255); Ok("a thinned mask", A(pic("thin"), 1, 1) == 127); Ok("a mask without an alpha", A(pic("noalpha"), 1, 1) == 77);
                Ok("a soft mask edge is told", said.Contains("\"lost\": [\"layer \\\"soft\\\": feathered mask edge\"]"), said); Ok("a layer that is masked away is told", said.Contains("\"emptyLayersSkipped\": [\"gone\"]"), said);

                // clipping: two on one, across a folder, on a folder, on a hidden and an empty layer
                (said, rig, pic) = Import(new P { Name = "skin" }, new P { Name = "shade", Clip = true, Mode = "mul " }, new P { Name = "blush", Clip = true }, new P { Name = "free" });
                Ok("PSD clipping", Of(rig, "shade").ClipName == "skin" && Of(rig, "blush").ClipName == "skin" && string.IsNullOrEmpty(Of(rig, "free").ClipName) && Of(rig, "shade").Blend == Blend.Multiply && !said.Contains("\"lost\""), said);
                (said, rig, pic) = Import(new P { Name = "a" }, new P { Group = 3 }, new P { Name = "b", Clip = true }, new P { Name = "c" }, new P { Name = "d", Clip = true }, new P { Name = "set", Group = 1, Mode = "pass" }, new P { Name = "e", Clip = true });
                Ok("clipping stays in its folder", string.IsNullOrEmpty(Of(rig, "b").ClipName) && Of(rig, "d").ClipName == "c" && string.IsNullOrEmpty(Of(rig, "e").ClipName) && said.Contains("\"lost\": [\"layer \\\"e\\\": clipping to the folder \\\"set\\\"\"]"), said);
                (said, rig, pic) = Import(new P { Name = "a" }, new P { Group = 3 }, new P { Name = "b" }, new P { Name = "set", Group = 1, Mode = "pass", Clip = true }, new P { Name = "c", Clip = true }); Ok("a clipped folder is told", said.Contains("folder \\\"set\\\": clipping to \\\"a\\\"") && Of(rig, "c").ClipName == "a", said);
                (said, rig, pic) = Import(new P { Name = "off", Flags = 2 }, new P { Name = "x", Clip = true }, new P { Name = "none", Side = 0 }, new P { Name = "y", Clip = true }); Ok("clipped to what is not seen", Of(rig, "off").Hidden && Of(rig, "x").Hidden && Of(rig, "y").Hidden && said.Contains("clipping to \\\"none\\\", which is empty") && said.Contains("\"emptyLayersSkipped\": [\"none\"]"), said);
                (said, rig, pic) = Import(new P { Name = "x" }, new P { Name = "x" }, new P { Name = "y", Clip = true }); Ok("clipping finds a renamed layer", Of(rig, "y").ClipName == "x 2");

                // folders: hidden, see-through and masked ones, one in another
                (said, rig, pic) = Import(new P { Group = 3 }, new P { Name = "a" }, new P { Group = 3 }, new P { Name = "b", Opacity = 128 }, new P { Name = "in", Group = 2, Mode = "pass", Opacity = 128 }, new P { Name = "out", Group = 1, Mode = "norm", Mask = new[] { 0, 0, 2, 4 }, MaskPx = Enumerable.Repeat((byte)255, 8).ToArray() }, new P { Name = "c" });
                Ok("folders reach what is in them", pic("a").W == 2 && A(pic("a"), 0, 0) == 255 && pic("b").W == 2 && A(pic("b"), 0, 0) == 64 && A(pic("c"), 3, 3) == 255 && pic("c").W == 4, said);
                (said, rig, pic) = Import(new P { Group = 3 }, new P { Name = "a" }, new P { Name = "set", Group = 1, Mode = "pass", Flags = 2 }, new P { Name = "b" }, new P { Name = "c", Opacity = 0 }); Ok("hidden folders and layers", Of(rig, "a").Hidden && !Of(rig, "b").Hidden && Of(rig, "c").Hidden && A(pic("c"), 0, 0) == 255 && said.Contains("hiddenNote"), said);

                // what a rig cannot have
                string On(string e, int on) => $"{e}Objc\0\0enabbool{(char)on}"; string fx = "lfx2\0\0masterFXSwitchbool";
                (said, rig, pic) = Import(new P { Name = "a", Keys = fx + "\x01" + On("DrSh", 1) + On("FrFX", 0) + On("SoFi", 1) }, new P { Name = "b", Keys = fx + "\0" + On("DrSh", 1) }, new P { Name = "c", Keys = fx + "\x01" + On("DrSh", 0) }, new P { Name = "d", Keys = "lrFXxx" }, new P { Name = "curve", Side = 0, Keys = "curvxx" }, new P { Name = "e", Keys = "vmsk\0\0\0\x03\0\0\0\0\0\0" }, new P { Name = "f", Keys = "vmsk\0\0\0\x03\0\0\0\x04\0\0" }, new P { Name = "shape", Keys = "SoCoxx|vmsk\0\0\0\x03\0\0\0\0\0\0" }, new P { Name = "g", Range = 0x2060FFFF });
                Ok("import names what is lost", said.Contains("\"lost\": [\"layer \\\"a\\\": effects: drop shadow, color overlay\", \"layer \\\"d\\\": effects: of an old Photoshop\", \"layer \\\"curve\\\": adjustment: curves\", \"layer \\\"e\\\": vector mask\", \"layer \\\"g\\\": blend-if range\"]"), said);
                (said, rig, pic) = Import(new P { Name = "a" }); Ok("import says nothing without any loss", !said.Contains("lost") && !said.Contains("hiddenNote") && !said.Contains("InPicture"), said);

                // a file that ends too early is an error with words, wherever it ends
                var whole = PsdOf(new P { Group = 3 }, new P { Name = "a", Mask = new[] { 0, 0, 4, 4 }, Density = 9 }, new P { Name = "set", Group = 1 }, new P { Name = "b", Clip = true }); string bad = null;
                for (int n = 4; n < whole.Length && bad == null; n++) { File.WriteAllBytes(file, whole.Take(n).ToArray()); try { Psd.Read(file, out _, out _); bad = $"{n} bytes are read without an error"; } catch (InvalidDataException) { } catch (Exception e) { bad = $"{n} bytes: {e.GetType().Name}"; } }
                Ok("a PSD that is cut short", bad == null, bad);
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }
    }
}
