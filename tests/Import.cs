// A picture that is imported again after it was rigged: the layers of the rig follow their pictures, and nothing else moves.
using System;
using System.IO;
using System.Linq;
using Woora.Cli;

namespace Woora.Tests
{
    static partial class Tests
    {
        static void ImportAgainTests()
        {
            string dir = Path.Combine(Path.GetTempPath(), "woora-test-" + Guid.NewGuid().ToString("N")), file = Path.Combine(dir, "a.psd"), to = Path.Combine(dir, "out"), rig = Path.Combine(to, "rig.json"), pngs = Path.Combine(dir, "pngs");
            string Run(string from)
            {
                var console = Console.Out; var error = Console.Error; var o = new StringWriter(); try { Console.SetOut(o); Console.SetError(o); Program.Main(new[] { "import", from, "-o", to }); } finally { Console.SetOut(console); Console.SetError(error); }
                return o.ToString();
            }
            string Take(params P[] layers) { File.WriteAllBytes(file, PsdOf(layers)); return Run(file); }
            void Fresh() { if (Directory.Exists(dir)) Directory.Delete(dir, true); Directory.CreateDirectory(pngs); }
            string At(string name) { var l = Rig.Load(File.ReadAllText(rig), n => Img.Alpha()).Layers.First(x => x.Name == name); return l.X + "," + l.Y; }
            Picture Full(int x, int y, int w, int h, int side = 40) { var p = new Picture(side, side); for (int j = y; j < y + h; j++) for (int i = x; i < x + w; i++) { int k = 4 * (j * side + i); p.Px[k] = (byte)(5 * i); p.Px[k + 1] = (byte)(5 * j); p.Px[k + 3] = 255; } return p; }
            string Png1(string name, Picture p) { Png.Write(Path.Combine(pngs, name + ".png"), p); return Run(pngs); }
            void Change(string a, string b) { string t = File.ReadAllText(rig); if (!t.Contains(a)) throw new Exception("the rig has no " + a); File.WriteAllText(rig, t.Replace(a, b)); }
            void Forget(string name) { string f = Path.Combine(to, "layers", name + ".png"); var p = Png.Read(f); p.Origin = null; Png.Write(f, p); } // as woora wrote it before

            try
            {
                var two = Full(3, 4, 5, 6).Cut(3, 4, 5, 6); two.Origin = new[] { -7, 300 }; two.Canvas = new[] { 70000, 2 }; Directory.CreateDirectory(dir); Png.Write(Path.Combine(dir, "o.png"), two); var back = Png.Read(Path.Combine(dir, "o.png"));
                Ok("a PNG keeps its place", back.Origin != null && back.Origin[0] == -7 && back.Origin[1] == 300 && back.Canvas[0] == 70000 && back.Canvas[1] == 2 && back.Px.SequenceEqual(two.Px));

                // a PSD
                Fresh(); Take(new P { Name = "a", X = 0, Y = 0 }, new P { Name = "b", X = 2, Y = 1 }); string first = File.ReadAllText(rig);
                string said = Take(new P { Name = "a", X = 0, Y = 0 }, new P { Name = "b", X = 2, Y = 1 }); Ok("the same picture again changes nothing", File.ReadAllText(rig) == first && !said.Contains("moved") && !said.Contains("notIn"), said);
                said = Take(new P { Name = "a", X = 0, Y = 0 }, new P { Name = "b", X = 1, Y = 3 }); Ok("a layer follows its picture", At("b") == "1,3" && At("a") == "0,0" && said.Contains("b: [2, 1] -> [1, 3]"), said);
                Change("\"at\": [1, 3], \"bind\": \"root\"", "\"at\": [11, 3.5], /* moved by hand */ \"bind\": \"root\""); said = Take(new P { Name = "a" }, new P { Name = "b", X = 3, Y = 2 });
                Ok("a layer moved by hand keeps its distance", At("b") == "13,2.5" && File.ReadAllText(rig).Contains("/* moved by hand */"), said);
                Change("\"image\": \"a.png\", ", ""); said = Take(new P { Name = "a", X = 2 }, new P { Name = "b", X = 3, Y = 2 }); Ok("a layer without \"image\" follows too", At("a") == "2,0" && !said.Contains("notInRig"), said);
                said = Take(new P { Name = "a" }, new P { Name = "c", X = 1 }); Ok("import names what is only in one of the two", said.Contains("\"notInRig\": [\"c\"]") && said.Contains("\"notInPicture\": [\"b\"]") && At("b") == "13,2.5" && !File.ReadAllText(rig).Contains("\"c\""), said);
                Change("\"canvas\": [8, 8]", "\"canvas\": [80, 80]"); said = Take(new P { Name = "a", X = 3 }); Ok("a canvas that was changed in the rig does not matter", At("a") == "3,0" && !said.Contains("canvasDiffers"), said);
                string png = Path.Combine(to, "layers", "a.png"); var wide = Png.Read(png); wide.Canvas = new[] { 9, 9 }; wide.Origin = new[] { 1, 1 }; Png.Write(png, wide); string kept = File.ReadAllText(rig); // as if the picture had been 9 x 9
                said = Take(new P { Name = "a", X = 4 }); Ok("another canvas of the picture moves nothing", File.ReadAllText(rig) == kept && said.Contains("canvasDiffers"), said);
                var still = Png.Read(png); Ok("and the PNG still counts from the old one", still.Canvas[0] == 9 && still.Origin[0] == 1 && still.Origin[1] == 1);
                still.Origin = null; Png.Write(png, still); said = Take(new P { Name = "a", X = 4 }); Ok("without a place the canvas of the rig counts", File.ReadAllText(rig) == kept && said.Contains("canvasDiffers"), said);
                File.WriteAllText(rig, "{ broken"); var stamp = File.ReadAllBytes(Path.Combine(to, "layers", "a.png")); said = Take(new P { Name = "a", X = 1 }); Ok("a rig that cannot be read stops import first", said.Contains("not valid JSON") && File.ReadAllBytes(Path.Combine(to, "layers", "a.png")).SequenceEqual(stamp), said);

                // PNGs as large as the canvas: something painted on at the left
                Fresh(); Png1("face", Full(15, 15, 10, 10)); said = Png1("face", Full(10, 15, 15, 10)); Ok("a picture that grew stays in place", At("face") == "10,15" && said.Contains("\"moved\""), said);
                Fresh(); Png1("face", Full(15, 15, 10, 10)); Forget("face"); said = Png1("face", Full(10, 15, 15, 10)); Ok("so does one of an older woora, by its pixels", At("face") == "10,15" && said.Contains("movedByLikeness"), said);
                Fresh(); Png1("face", Full(15, 15, 10, 10)); Forget("face"); Change("[15, 15]", "[25, 5]"); said = Png1("face", Full(10, 15, 15, 10)); Ok("one that was moved since is only named", At("face") == "25,5" && said.Contains("notMoved"), said);
                Fresh(); Png1("face", Full(15, 15, 10, 10)); Change("\"image\": \"face.png\"", "\"image\": \"face.png\", \"grid\": [2, 1], \"cell\": 1"); said = Png1("face", Full(10, 15, 15, 10)); Ok("a sheet is only named", At("face") == "15,15" && said.Contains("shows a part of face.png"), said);

                // PNGs that were cropped do not know their place
                Fresh(); Png.Write(Path.Combine(pngs, "body.png"), Full(0, 0, 40, 40)); Png1("eye", Full(0, 0, 8, 8, 8)); Change("\"eye.png\", \"at\": [0, 0]", "\"eye.png\", \"at\": [20, 12]"); said = Png1("eye", Full(0, 0, 8, 8, 8)); Ok("a cropped picture stays where it was put", At("eye") == "20,12" && !said.Contains("oved"), said);
                said = Png1("eye", Full(0, 0, 12, 12, 12)); Ok("and is named when its size changes", At("eye") == "20,12" && said.Contains("does not say where it lies"), said);

                Fresh(); Png.Write(Path.Combine(pngs, "body.png"), Full(0, 0, 40, 40)); Png1("eye", Full(0, 0, 8, 8, 8)); Change("\"eye.png\", \"at\": [0, 0]", "\"eye.png\", \"at\": [20, 12]"); said = Png1("eye", Full(3, 2, 5, 6, 8)); Ok("a frame with new empty edges moves by them", At("eye") == "23,14", said);

                Fresh(); Png1("hair back", Full(15, 15, 10, 10)); File.Move(Path.Combine(to, "layers", "hair_back.png"), Path.Combine(to, "layers", "hair back.png")); Change("\"image\": \"hair_back.png\", ", ""); said = Png1("hair back", Full(10, 15, 15, 10));
                Ok("a file that the rig names with a space is the one written", At("hair back") == "10,15" && Png.Read(Path.Combine(to, "layers", "hair back.png")).W == 15 && !File.Exists(Path.Combine(to, "layers", "hair_back.png")), said);

                // the folder of the rig itself
                Fresh(); Png1("face", Full(15, 15, 10, 10)); said = Run(Path.Combine(to, "layers")); Ok("import of its own layers changes nothing", At("face") == "15,15" && !said.Contains("oved"), said);
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }
    }
}
