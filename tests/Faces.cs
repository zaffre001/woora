// Cells of sheets, and expressions chosen by name.
using System;
using System.Collections.Generic;
using System.Linq;
using Woora.Cli;

namespace Woora.Tests
{
    static partial class Tests
    {
        static void FaceTests() { CellTests(); FaceChoiceTests(); FaceFadeTests(); FaceClipTests(); FaceMessages(); }

        // ---- cells ----

        static void CellTests()
        {
            // the same drawings once as files and once on a sheet that its grid does not divide evenly
            var rnd = new Random(11); const int W = 200, H = 131, Cols = 3, Rows = 2; var sheet = new Picture(W, H); var files = new Dictionary<string, Picture> { ["sheet.png"] = sheet };
            int[] Box(int n) { int c = n % Cols, r = n / Cols, x = c * W / Cols, y = r * H / Rows; return new[] { x, y, (c + 1) * W / Cols - x, (r + 1) * H / Rows - y }; }
            for (int n = 0; n < Cols * Rows; n++) { var b = Box(n); var p = files[$"{n}.png"] = Blob(rnd, b[2], b[3]); for (int y = 0; y < b[3]; y++) Buffer.BlockCopy(p.Px, 4 * y * b[2], sheet.Px, 4 * ((b[1] + y) * W + b[0]), 4 * b[2]); }
            Ok("every pixel of the sheet is in one cell", Enumerable.Range(0, 6).Sum(n => Box(n)[2] * Box(n)[3]) == W * H);
            string Rows2(Func<int, string> image) => Figure(Enumerable.Range(0, 6).Select(n => $"{{\"name\":\"L{n}\",{image(n)},\"at\":[{20 + 60 * n},{30 + 20 * n}],\"bind\":{{\"base\":\"a\",\"zones\":{{\"b\":[200,130,150,90]}}}}{(n == 4 ? ",\"mesh\":9" : "")}{(n == 5 ? ",\"clip\":\"L4\"" : "")}}}"));
            string cell(int n) => "[" + string.Join(",", Box(n)) + "]";
            Rig Of(string text) => Rig.Load(text, f => files[f].Alpha()); string one = Rows2(n => $"\"image\":\"{n}.png\""), grid = Rows2(n => $"\"image\":\"sheet.png\",\"grid\":[3,2],\"cell\":{n + 1}"), rect = Rows2(n => $"\"image\":\"sheet.png\",\"cell\":{cell(n)}");
            Picture Image(Rig r, string name) { var l = r.Layers.Find(x => x.Image == name); return l.Cell == null ? files[l.File] : files[l.File].Cut(l.Cell.X, l.Cell.Y, l.Cell.W, l.Cell.H); }
            byte[] Drawing(Rig r) { var s = new Skel(r); s.Set("a.rot", 11); s.Set("b.rot", -17); s.Update(0.1f); return new Raster(r, i => Image(r, i)).Draw(s, new View { W = 400, H = 400, Scale = 1 }, null).Px; }
            var plain = Of(one); var cut = Atlas.Pack(plain, f => files[f].Px); var want = Drawing(plain);
            foreach (var (what, text) in new[] { ("by number", grid), ("by rectangle", rect) })
            {
                var r = Of(text); Ok("cells " + what, r.Ok, string.Join(" | ", r.Issues)); Ok($"a cell {what} has the mesh of a file of its own", r.Layers.Zip(plain.Layers, SameMesh).All(q => q));
                Ok($"a cell {what} is drawn as a file of its own", Drawing(r).SequenceEqual(want));
                var a = Atlas.Pack(r, f => files[f].Px); Ok($"a cell {what} is packed as a file of its own", a.Pages.Count == cut.Pages.Count && a.Pages[0].Px.SequenceEqual(cut.Pages[0].Px) && a.Images.Values.Select(e => (e.X, e.Y)).SequenceEqual(cut.Images.Values.Select(e => (e.X, e.Y))));
                var back = Atlas.Load(a.ToJson()).LoadRig(text); Ok($"and comes back from the atlas {what}", back.Ok && back.Layers.Zip(plain.Layers, SameMesh).All(q => q), string.Join(" | ", back.Issues));
            }
            // the same part of a sheet under two names, once with another mesh
            string twice = Figure(new[] { Row("A", "sheet.png", ",\"grid\":[3,2],\"cell\":2"), Row("B", "sheet.png", ",\"cell\":" + cell(1) + ",\"mesh\":7"), Row("C", "sheet.png", ",\"grid\":[3,2],\"cell\":2") }); var both = Of(twice); var pack = Atlas.Pack(both, f => files[f].Px);
            Ok("the same cell is packed once", pack.Images.Count == 2 && pack.Images.Values.Select(e => (e.X, e.Y)).Distinct().Count() == 1); var again = Atlas.Load(pack.ToJson()).LoadRig(twice); Ok("with a mesh for each layer", again.Ok && again.Layers.Zip(both.Layers, SameMesh).All(q => q), string.Join(" | ", again.Issues));

            string L(string more) => Bones + ",\"layers\":[{\"name\":\"L\",\"at\":[0,0],\"bind\":\"a\"," + more + "}]"; // the picture is 100 x 100
            Error("grid without a cell", L("\"grid\":[2,2]"), "layers[0].grid", "\"cell\": 1"); Error("number without a grid", L("\"cell\":2"), "layers[0].cell", "needs a grid"); Error("past the grid", L("\"grid\":[2,2],\"cell\":5"), "layers[0].cell", "1..4"); Error("counted from 0", L("\"grid\":[2,2],\"cell\":0"), "layers[0].cell", "1..4");
            Error("half a cell", L("\"grid\":[2,2],\"cell\":1.5"), "layers[0].cell", "whole number"); Error("a rectangle in a grid", L("\"grid\":[2,2],\"cell\":[0,0,5,5]"), "layers[0].cell", "is a number"); Error("no columns", L("\"grid\":[0,2],\"cell\":1"), "layers[0].grid", "1..256");
            Error("outside the sheet", L("\"cell\":[50,0,51,10]"), "layers[0].cell", "100x100"); Error("no size", L("\"cell\":[50,0,0,10]"), "layers[0].cell", "at least 1"); Error("too fine", L("\"grid\":[200,1],\"cell\":1"), "layers[0].grid", "no room"); Error("not a cell", L("\"cell\":\"5\""), "layers[0].cell", "expected a rectangle");
        }

        // ---- choosing ----

        const string FaceBase = "\"bones\":{\"a\":{\"at\":[200,200]},\"b\":{\"parent\":\"a\",\"at\":[200,100]}},\"layers\":[{\"name\":\"head\",\"at\":[0,0],\"bind\":\"a\"},{\"name\":\"rest\",\"at\":[0,0],\"bind\":\"a\"},{\"name\":\"grin\",\"at\":[0,0],\"bind\":\"a\"},{\"name\":\"frown\",\"at\":[0,0],\"bind\":\"a\"},{\"name\":\"eye\",\"at\":[0,0],\"bind\":\"b\"},{\"name\":\"star\",\"at\":[0,0],\"bind\":\"b\"},{\"name\":\"scarf\",\"at\":[0,0],\"bind\":\"a\"}],\"controls\":{\"shut\":{\"range\":[0,2],\"drive\":{\"b.sy\":-0.4}},\"cheer\":{\"range\":[0,1],\"drive\":{\"b.y\":-10}}}";
        const string Mouths = "\"mouth\":{\"options\":{\"neutral\":[\"rest\"],\"smile\":{\"show\":[\"grin\"],\"set\":{\"cheer\":0.6,\"a.x\":20}},\"angry\":{\"show\":[\"frown\"],\"set\":{\"a.x\":-30}}}}", Eyes = "\"eyes\":{\"options\":{\"smile\":{\"hide\":[\"eye\"],\"show\":[\"star\"]},\"wink\":{\"set\":{\"shut\":1}}}}";
        static string Faced(string groups = Mouths, string more = "") => FaceBase + ",\"faces\":{" + groups + "}" + more;
        static string OnFace(Skel s) => string.Join(" ", s.Rig.Layers.Where(l => s.Alpha(l) > 0).Select(l => l.Name));
        static float Value(Skel s, string name) => s.Channels[s.Rig.Targets[name]];

        static void FaceChoiceTests()
        {
            var s = Make(Faced()); Same("neutral at the start", OnFace(s), "head rest eye star scarf"); Ok("its name", s.FaceNow() == "neutral");
            s.Face("smile", fade: 0); s.Update(0.01f); Same("another drawing", OnFace(s), "head grin eye star scarf"); Near("with what it sets", Value(s, "a.x"), 20, 1e-4f); Near("through a control", Value(s, "b.y"), -6, 1e-4f);
            s.Set("a.x", 5); s.Set("cheer", 0.7f); s.Update(0.01f); Near("which is added to the rest", Value(s, "a.x"), 25, 1e-4f); Near("inside the range of the control", Value(s, "b.y"), -10, 1e-4f); s.ClearSet();
            s.Face("angry", fade: 0); s.Update(0.01f); Same("one at a time", OnFace(s), "head frown eye star scarf"); Near("the last one is gone", Value(s, "b.y"), 0, 1e-4f); s.Face("neutral"); s.Settle(); Same("settling ends the change", OnFace(s), "head rest eye star scarf"); Near("and its values", Value(s, "a.x"), 0, 0);

            s = Make(Faced(Mouths + "," + Eyes)); Same("without a drawn neutral nothing is added", OnFace(s), "head rest eye scarf"); void Now(string what, string mouth, string eyes, string seen) { s.Settle(); Same(what, $"{s.FaceNow("mouth")} {s.FaceNow("eyes")}: {OnFace(s)}", $"{mouth} {eyes}: {seen}"); }
            s.Face("wink"); Now("only the group that has it", "neutral", "wink", "head rest eye scarf"); s.Face("smile"); Now("every group that has it", "smile", "smile", "head grin star scarf"); s.Face("neutral", "mouth"); Now("one group", "neutral", "smile", "head rest star scarf");
            s.Face("angry"); Now("the other group keeps its own", "angry", "smile", "head frown star scarf"); s.Face("neutral"); Now("neutral is in every group", "neutral", "neutral", "head rest eye scarf");
            Ok("unknown face", Says(() => s.Face("smiel")).Contains("did you mean \"smile\"")); Ok("not in this group", Says(() => s.Face("angry", "eyes")).Contains("\"eyes\" has no face")); Ok("unknown group", Says(() => s.Face("smile", "eye")).Contains("did you mean \"eyes\"")); Ok("which group", Says(() => s.FaceNow()).Contains("mouth, eyes")); Ok("a rig without faces", Says(() => Make(FaceBase).Face("smile")).Contains("no faces"));

            s = Make(Faced(Mouths.Replace("{\"options\"", "{\"default\":\"angry\",\"options\""), ",\"skins\":{\"neck\":{\"default\":null,\"options\":{\"mask\":{\"show\":[\"scarf\"],\"hide\":[\"frown\",\"grin\"]}}}}")); Same("another default", OnFace(s), "head frown eye star"); Near("is there at once", Value(s, "a.x"), -30, 0);
            s.Wear("neck", "mask"); Same("clothes can hide a face", OnFace(s), "head eye star scarf"); s.Face("smile"); s.Settle(); Same("whichever it is", OnFace(s), "head eye star scarf"); s.Wear("neck", null); Same("and give it back", OnFace(s), "head grin eye star"); s.Face(null); s.Settle(); Ok("let go, the default comes back", s.FaceNow() == "angry");
            s = Make(Faced("\"g\":{\"options\":{\"windy\":{\"set\":{\"wind\":1}}}}", ",\"chains\":{\"c\":{\"parent\":\"a\",\"path\":[[200,200],[200,300]],\"spring\":{\"wind\":20}}}")); s.Settle(); float calm = At(s, "c_4", 200, 300)[0]; s.Face("windy"); s.Settle(); Ok("a face may blow", Math.Abs(At(s, "c_4", 200, 300)[0] - calm) > 5);
        }

        // ---- changing ----

        static void FaceFadeTests()
        {
            // half way through the drawings change, and the values go from one face to the other
            var s = Make(Faced()); s.Face("smile"); float last = 0, at = -1, fastest = 0; for (int i = 1; i <= 60; i++) { s.Update(1 / 240f); float x = Value(s, "a.x"); Ok("the fade only rises", x >= last); fastest = Math.Max(fastest, x - last); last = x; if (at < 0 && s.FaceNow() == "smile") at = i / 240f; }
            Near("drawings change half way", at, 0.1f, 0.005f); Near("the fade arrives", last, 20, 0); Ok("without a jump", fastest < 1, $"{fastest}");
            s.Face("angry", fade: 1); s.Update(0.25f); s.Update(0.25f); Near("half way between two faces", Value(s, "a.x"), -5, 0.1f); Same("one of them drawn", OnFace(s), "head frown eye star scarf"); s.Face("smile", fade: 1); s.Update(0.0001f); Near("turning back starts where it was", Value(s, "a.x"), -5, 0.2f); Ok("with the drawing that was there", s.FaceNow() == "angry"); s.Update(0.25f); s.Update(0.26f); Ok("until half way", s.FaceNow() == "smile");
            s.Face("smile", fade: 0); s.Update(0); Near("the same face without a fade ends the change", Value(s, "a.x"), 20, 0);

            // the eyes shut while drawings change, and only then
            string blink = Mouths.Replace("{\"options\"", "{\"blink\":\"shut\",\"options\"").Replace("\"angry\":", "\"grim\":{\"show\":[\"rest\"],\"set\":{\"a.x\":4}},\"angry\":"); s = Make(Faced(blink)); float Shut() => Value(s, "b.sy") / -0.8f; // 1 at the far end of the control
            s.Face("smile"); s.Update(0.05f); Near("closing", Shut(), 0.5f, 0.02f); s.Update(0.045f); Ok("nearly shut, the drawing still there", Shut() > 0.98f && s.FaceNow() == "neutral"); s.Update(0.01f); Ok("shut, the drawing has changed", Shut() == 1 && s.FaceNow() == "smile"); s.Update(0.14f); Near("opening", Shut(), 0.5f, 0.06f); s.Update(0.12f); Near("open", Shut(), 0, 0);
            s.Face("neutral"); s.Settle(); s.Face("grim"); bool any = false; for (int i = 0; i < 60; i++) { s.Update(0.01f); any |= Shut() > 0; } Ok("no blink when the drawings stay", !any && Value(s, "a.x") == 4); s.Face("angry", fade: 0); s.Update(0.01f); Near("nor without a fade", Shut(), 0, 0);
            s.Face("smile", fade: 1); s.Update(0.25f); s.Update(0.1f); Near("a slow change shuts them late", Shut(), 0, 0); s.Update(0.15f); Near("at its middle", Shut(), 1, 0.01f);
            s = Make(Faced(blink)); last = 0; float jump = 0; s.Face("smile"); for (int i = 0; i < 200; i++) { if (i == 13) s.Face("angry"); if (i == 31) s.Face("neutral"); if (i == 40) s.Face("grim"); if (i == 55) s.Face(null); s.Update(1 / 120f); jump = Math.Max(jump, Math.Abs(Shut() - last)); last = Shut(); } Ok("changes on top of each other do not jump", jump < 0.14f && last == 0, $"{jump} {last}");
            s = Make(Faced(blink)); s.Set("shut", 1.5f); s.Face("smile"); s.Update(0.1f); s.Update(0.01f); Near("shut eyes stay in the range of the control", Shut(), 1, 0);

        }

        // ---- in clips ----

        static string FaceClip(string keys, float length = 3, bool loop = true, string tracks = "") => $"{{\"length\":{length},\"loop\":{(loop ? "true" : "false")},\"tracks\":{{{tracks}}},\"faces\":{keys}}}";
        static void FaceClipTests()
        {
            string blink = (Mouths + "," + Eyes).Replace("\"mouth\":{", "\"mouth\":{\"blink\":\"shut\","); string Keys = "[[0.1,\"angry\"],[0.2,\"smile\"],[1.5,\"wink\",0.6],[2,{\"mouth\":\"neutral\"}],[2.95,{\"eyes\":null}]]";
            string clips = ",\"clips\":{\"loop\":" + FaceClip(Keys, 3, true, "\"a.x\":{\"wave\":[[3,1,0]]}") + ",\"once\":" + FaceClip("[[0,\"smile\"],[1,\"angry\",2],[3,\"neutral\"]]", 3, false) + ",\"top\":" + FaceClip("[[0.5,\"angry\"],[1.5,null]]", 2, false) + ",\"bare\":{\"length\":1}}";
            string hair = ",\"chains\":{\"c\":{\"parent\":\"b\",\"path\":[[200,100],[200,200]]}}"; var rig = Load(Faced(blink, hair + clips)); Ok("faces in clips", rig.Ok, string.Join(" | ", rig.Issues)); if (!rig.Ok) return;
            string State(Skel s) => $"{s.FaceNow("mouth")} {s.FaceNow("eyes")}: {OnFace(s)}"; Skel Playing(string c) { var s = new Skel(rig); s.Play(c); s.Settle(); return s; } string[] values = { "a.x", "b.y", "b.sy" };
            foreach (string c in new[] { "loop", "once" })
            {
                // a jump to a time and playing up to it give the same, whatever the frames, and a loop comes back to itself
                foreach (float step in new[] { 1 / 60f, 0.0173f, 0.05f })
                {
                    var play = Playing(c); float t = 0; string bad = ""; for (int i = 0; t < 4; i++)
                    {
                        var jump = new Skel(rig); jump.Play(c); jump.Settle(t); bool near = new[] { 0.15f, 0.3f, 1.8f, 2.1f, 2.975f, 3.15f, 3.3f, 0.1f, 2f, 3.1f }.Any(x => Math.Abs(t - x) < 2e-4f); // rounding may put the moment of a change on either side
                        if (!near && State(play) != State(jump)) bad += $" {t:0.000} {State(play)} not {State(jump)}"; foreach (string n in values) if (Math.Abs(Value(play, n) - Value(jump, n)) > 0.01f) bad += $" {t:0.000} {n} {Value(play, n)} not {Value(jump, n)}";
                        play.Update(step); t += step;
                    }
                    Ok($"playing {c} up to a time is as jumping there, {step}", bad == "", bad);
                }
            }
            float Far(Skel x, Skel y) => values.Max(n => Math.Abs(Value(x, n) - Value(y, n))); Skel Jump(string c, float t) { var s = new Skel(rig); s.Play(c); s.Settle(t); return s; }
            Ok("the loop closes", Far(Jump("loop", 0), Jump("loop", 3)) < 1e-3f && State(Jump("loop", 0)) == State(Jump("loop", 3))); Ok("without a jump", Far(Jump("loop", 0.0001f), Jump("loop", 2.9999f)) < 0.05f);
            Same("before the first key of a loop the last ones hold", State(Jump("loop", 0)), "neutral wink: head rest eye scarf");
            Same("after both keys", State(Jump("loop", 1)), "smile smile: head grin star scarf"); Same("only the eyes", State(Jump("loop", 1.9f)), "smile wink: head grin eye scarf"); Same("only the mouth", State(Jump("loop", 2.5f)), "neutral wink: head rest eye scarf");
            Near("keys closer than the fade: the first is done when the second begins", Value(Jump("loop", 0.2f), "a.x") - 3 * MathF.Sin(2 * MathF.PI * 0.2f / 3), -30, 0.01f);
            Near("the last change of a clip comes to an end after it", Value(Jump("once", 3.5f), "a.x"), 0, 0); Near("eyes open too", Value(Jump("once", 3.5f), "b.sy"), 0, 0);

            var s = Playing("once"); s.Update(0.25f); s.Update(0.25f); Same("the clip smiles", State(s), "smile smile: head grin star scarf"); s.Face("angry"); s.Update(0.25f); s.Update(0.25f); Same("the game has the last word", State(s), "angry smile: head frown star scarf"); Near("with its values", Value(s, "a.x"), -30, 0);
            s.Face(null); s.Update(0.25f); s.Update(0.25f); Near("let go, the clip counts again", Value(s, "a.x"), Value(Jump("once", 1.5f), "a.x"), 0.05f);

            s = new Skel(rig); s.Play("loop"); s.Settle(1); s.Play("top", 0, 1); s.Update(0.2f); Same("a clip above has no say before its key", State(s), "smile smile: head grin star scarf"); for (int i = 0; i < 4; i++) s.Update(0.2f); Same("then it has, in the group it names", State(s), "angry wink: head frown eye scarf"); for (int i = 0; i < 5; i++) s.Update(0.2f); Ok("and null gives it back", s.FaceNow("mouth") == "neutral", State(s));
            s = new Skel(rig); s.Play("once"); s.Settle(0.5f); s.Play("bare", 0.4f); float before = Value(s, "a.x"), most = 0; for (int i = 0; i < 60; i++) { s.Update(0.01f); most = Math.Max(most, Math.Abs(Value(s, "a.x") - before)); before = Value(s, "a.x"); } Ok("another clip takes the face away softly", most < 1.2f && before == 0 && s.FaceNow("mouth") == "neutral", $"{most} {before}");
            s = new Skel(rig); s.Play("once"); s.Settle(0.5f); s.Strength(0, 0.5f); s.Update(0); Near("half strength, half the values", Value(s, "a.x"), 10, 0.01f);

            s = Playing("loop"); s.Play("top", 0.1f, 1); for (int i = 0; i < 400; i++) s.Update(0.016f); long had = GC.GetAllocatedBytesForCurrentThread(); for (int i = 0; i < 400; i++) { if (i % 50 == 0) s.Face(i % 100 == 0 ? "smile" : "neutral"); s.Update(0.016f); } Near("no memory per frame", GC.GetAllocatedBytesForCurrentThread() - had, 0, 0);
        }

        static void FaceMessages()
        {
            Error("a face outside a group", Faced("\"smile\":{\"show\":[\"grin\"]}"), "faces.smile.options", "faces holds groups"); Error("unknown layer", Faced("\"m\":{\"options\":{\"smile\":[\"gin\"]}}"), "faces.m.options.smile[0]", "\"grin\""); Error("unknown channel", Faced("\"m\":{\"options\":{\"smile\":{\"set\":{\"cheers\":1}}}}"), "faces.m.options.smile.set.cheers", "\"cheer\"");
            Error("shown and hidden", Faced("\"m\":{\"options\":{\"smile\":{\"show\":[\"grin\"],\"hide\":[\"grin\"]}}}"), "faces.m.options.smile.hide", "both"); Error("unknown key", Faced("\"m\":{\"options\":{\"smile\":{\"with\":[\"a\"]}}}"), "faces.m.options.smile", "known keys: show, hide, set"); Error("unknown blink", Faced("\"m\":{\"blink\":\"shot\",\"options\":{\"smile\":[\"grin\"]}}"), "faces.m.blink", "\"shut\""); Error("unknown default", Faced("\"m\":{\"default\":\"smle\",\"options\":{\"smile\":[\"grin\"]}}"), "faces.m.default", "\"smile\"");
            Error("no options", Faced("\"m\":{\"options\":{}}"), "faces.m.options", "empty"); Error("time below 0", Faced("\"m\":{\"fade\":-1,\"options\":{\"smile\":[\"grin\"]}}"), "faces.m.fade", "0..60");
            string C(string keys) => Faced(Mouths, ",\"clips\":{\"c\":" + FaceClip(keys) + "}");
            Error("unknown face in a clip", C("[[0,\"smille\"]]"), "clips.c.faces[0][1]", "\"smile\""); Error("unknown group in a clip", C("[[0,{\"moth\":\"smile\"}]]"), "clips.c.faces[0][1].moth", "\"mouth\""); Error("unknown face of a group", C("[[0,{\"mouth\":\"angri\"}]]"), "clips.c.faces[0][1].mouth", "\"angry\""); Error("order of time", C("[[1,\"smile\"],[1,\"angry\"]]"), "clips.c.faces[1]", "increase"); Error("not a key", C("[\"smile\"]"), "clips.c.faces[0]", "[time, expression]"); Error("past the end", C("[[4,\"smile\"]]"), "clips.c.faces[0][0]", "0..3");
            Error("the loop jumps", C("[[0,\"smile\"],[3,\"angry\"]]"), "clips.c.faces[1]", "never used"); Ok("the same at both ends is fine", Load(C("[[0,\"smile\"],[1,\"angry\"],[3,\"smile\"]]")).Clips["c"].Faces[0].Time.Length == 2); Error("no faces in the rig", FaceBase + ",\"clips\":{\"c\":" + FaceClip("[[0,\"smile\"]]") + "}", "clips.c.faces", "no faces");

            string Doubts(string body) { var r = Load(body); if (!r.Ok) return string.Join(" | ", r.Issues); var l = new List<string>(); Program.CheckSkins(r, (a, m, h) => l.Add($"{a}: {m}")); Program.CheckFaces(r, (a, m, h) => l.Add($"{a}: {m}")); return string.Join(" | ", l); }
            Same("nothing to say about good faces", Doubts(Faced(Mouths + "," + Eyes)), ""); string d = Doubts(Faced("\"m\":{\"options\":{\"smile\":{},\"angry\":{\"show\":[\"grin\"]},\"cross\":[\"grin\"]}}")); Ok("a face that does nothing", d.Contains("faces.m.options.smile: the expression changes nothing") && d.Contains("the same as \"angry\""), d);
            d = Doubts(Faced("\"m\":{\"options\":{\"smile\":{\"show\":[\"grin\"],\"hide\":[\"rest\"]},\"neutral\":{\"hide\":[\"rest\"]}}}")); Ok("a layer that is never seen", d.Contains("layers.rest: the layer is never visible: every option of \"m\" hides it"), d);
            d = Doubts(Faced(Mouths).Replace("{\"name\":\"grin\"", "{\"hidden\":true,\"name\":\"grin\"")); Ok("shown but marked hidden", d.Contains("faces.mouth.options.smile: layer \"grin\" is shown but cannot be seen"), d);
            d = Doubts(Faced("\"m\":{\"blink\":\"shut\",\"options\":{\"smile\":{\"set\":{\"cheer\":1}}}}")); Ok("a blink for nothing", d.Contains("faces.m.blink"), d); d = Doubts(Faced(Mouths.Replace("\"a.x\":20", "\"a.x\":20,\"a.sx\":-0.95"))); Ok("a face that folds", d.Contains("faces.mouth.options.smile: layer \"head\" folds"), d);
            d = Doubts(C("[[0,\"smile\"],[1,\"smile\"],[2,\"angry\"]]")); Ok("a key that changes nothing", d.Contains("clips.c.faces: the key at 1s"), d); d = Doubts(Faced(Mouths).Replace("{\"name\":\"eye\"", "{\"clip\":\"grin\",\"name\":\"eye\"")); Ok("cut by a layer that is not there", d.Contains("layers.eye: the layer is visible while \"grin\"") && d.Contains("in the default outfit"), d);
        }
    }
}
