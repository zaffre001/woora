// Layers that change places.
using System;
using System.Collections.Generic;
using System.Linq;
using Skel2D.Cli;

namespace Skel2D.Tests
{
    static partial class Tests
    {
        /// <summary>Four layers, back to front: legs body arm hat.</summary>
        static string Ordered(string clips) => Cloth("legs", "body", "arm", "hat") + ",\"clips\":{" + clips + "}";
        static string OrderClip(string order, float length = 2, bool loop = true, string tracks = "") => $"{{\"length\":{length},\"loop\":{(loop ? "true" : "false")},\"tracks\":{{{tracks}}},\"order\":{order}}}";
        static string Drawn(Skel s) => string.Join(" ", s.DrawOrder.Select(i => s.Rig.Layers[i].Name));
        static List<string> OrderDoubts(Rig r) { var l = new List<string>(); Program.CheckOrder(r, (at, m, hint) => l.Add($"{at}: {m}")); return l; }

        static void OrderTests()
        {
            const string Plain = "legs body arm hat";
            string Moved(string moves) { var r = Load(Ordered("\"c\":" + OrderClip("[[0," + moves + "]]"))); return r.Ok ? string.Join(" ", r.Clips["c"].Order[0].Layers.Select(i => r.Layers[i].Name)) : string.Join(" | ", r.Issues); }
            Same("no moves", Moved("{}"), Plain);
            Same("behind", Moved("{\"arm\":{\"behind\":\"legs\"}}"), "arm legs body hat"); Same("front", Moved("{\"legs\":{\"front\":\"arm\"}}"), "body arm legs hat");
            Same("directly behind, not just somewhere", Moved("{\"hat\":{\"behind\":\"body\"}}"), "legs hat body arm"); Same("to the very front", Moved("{\"legs\":{\"front\":\"hat\"}}"), "body arm hat legs");
            Same("already there", Moved("{\"arm\":{\"front\":\"body\"}}"), Plain);
            Same("two to the same place: the later one is nearer", Moved("{\"arm\":{\"behind\":\"legs\"},\"hat\":{\"behind\":\"legs\"}}"), "arm hat legs body");
            Same("a chain follows what has moved", Moved("{\"arm\":{\"behind\":\"legs\"},\"hat\":{\"behind\":\"arm\"}}"), "hat arm legs body");
            Same("the same moves the other way round differ", Moved("{\"hat\":{\"behind\":\"arm\"},\"arm\":{\"behind\":\"legs\"}}"), "arm legs body hat");

            // over time: each key starts again from the rig's order
            string keys = "[[0.5,{\"arm\":{\"behind\":\"body\"}}],[1.2,{\"hat\":{\"behind\":\"legs\"}}]]"; const string Arm = "legs arm body hat", Hat = "hat legs body arm";
            var s = Make(Ordered("\"loop\":" + OrderClip(keys) + ",\"once\":" + OrderClip(keys, 2, false) + ",\"bare\":{\"length\":1},\"back\":" + OrderClip("[[0.5,{\"arm\":{\"behind\":\"body\"}}],[2,{}]]") + ",\"end\":" + OrderClip("[[2,{\"arm\":{\"behind\":\"body\"}}]]", 2, false)));
            Same("no clip", Drawn(s), Plain); Ok("starts at order 0", s.OrderVersion == 0);
            string At2(string clip, float t) { s.Play(clip); s.Settle(t); return Drawn(s); }
            Same("loop: before the first key the last one holds", At2("loop", 0.2f), Hat); Same("at the key", At2("loop", 0.5f), Arm); Same("just before it", At2("loop", 0.4998f), Hat);
            Same("between keys", At2("loop", 1.1f), Arm); Same("at the second", At2("loop", 1.2f), Hat); Same("at the end", At2("loop", 2), Hat); Same("second round", At2("loop", 2.6f), Arm);
            Same("once: before the first key the rig's order", At2("once", 0.2f), Plain); Same("once at the key", At2("once", 0.5f), Arm); Same("once at the second", At2("once", 1.2f), Hat); Same("once after the end", At2("once", 9), Hat);
            Same("a key at the end of a loop holds until the first", At2("back", 0.1f), Plain); Same("and gives way to it", At2("back", 0.6f), Arm); Same("a key at the end of a clip", At2("end", 2), Arm); Same("not before", At2("end", 1.99f), Plain);
            Same("a clip without keys", At2("bare", 0.5f), Plain);
            s.Play("once"); s.Settle(); for (int i = 0; i < 30; i++) s.Update(0.1f); Same("running past the end", Drawn(s), Hat);

            // a step key for the same moment changes in the same frame, whatever the frame rate
            s = Make(Ordered("\"c\":" + OrderClip("[[0,{}],[0.35,{\"arm\":{\"behind\":\"body\"}}],[0.85,{}]]", 1.3f, true, "\"a.x\":{\"keys\":[[0,0,\"step\"],[0.35,1,\"step\"],[0.85,0,\"step\"]]}"))); int apart = 0, seen = 0;
            foreach (float fps in new float[] { 24, 60, 120, 144, 37.3f })
            {
                s.Play("c"); s.Settle(); int x = s.Rig.Targets["a.x"];
                for (int i = 0; i < 400; i++) { s.Update(1 / fps); bool moved = Drawn(s) != Plain; if (moved) seen++; if (moved != s.Channels[x] > 0.5f) apart++; }
            }
            Ok("the order changes with the pose", apart == 0 && seen > 300, $"{apart} frames apart, {seen} moved");

            // the version counts real changes only
            string twice = "\"c\":" + OrderClip("[[0,{}],[0.5,{\"arm\":{\"behind\":\"body\"}}],[1,{\"body\":{\"front\":\"arm\"}}]]") + ",\"d\":" + OrderClip("[[0,{\"arm\":{\"front\":\"legs\"}}]]");
            s = Make(Ordered(twice)); s.Play("c"); s.Settle(); Ok("the rig's order is no change", s.OrderVersion == 0); for (int i = 0; i < 24; i++) s.Update(1 / 60f); Ok("nor is time passing", s.OrderVersion == 0);
            for (int i = 0; i < 12; i++) s.Update(1 / 60f); Same("moved", Drawn(s), Arm); Ok("a change counts once", s.OrderVersion == 1); for (int i = 0; i < 60; i++) s.Update(1 / 60f); Ok("another key with the same order does not count", s.OrderVersion == 1 && Drawn(s) == Arm);
            s.Play("d"); s.Update(1 / 60f); Ok("nor another clip with the same order", s.OrderVersion == 1 && Drawn(s) == Arm); s.Play("c"); s.Update(1 / 60f); Ok("going back counts", s.OrderVersion == 2 && Drawn(s) == Plain);
            s.Settle(); s.Update(0.1f); long bytes = GC.GetAllocatedBytesForCurrentThread(); for (int i = 0; i < 400; i++) s.Update(1 / 60f); Ok("changing the order allocates nothing", GC.GetAllocatedBytesForCurrentThread() == bytes && s.OrderVersion > 4);

            // during a fade the clip with the largest share decides
            string fade = "\"plain\":{\"length\":1},\"arm\":" + OrderClip("[[0,{\"arm\":{\"behind\":\"body\"}}]]") + ",\"hat\":" + OrderClip("[[0,{\"hat\":{\"behind\":\"legs\"}}]]");
            s = Make(Ordered(fade)); void Fade(string from, string to, float until) { s.Play(from); s.Settle(); s.Play(to, 1); s.Update(0.0001f); for (int i = 0; i < 10; i++) s.Update(until / 10); }
            Fade("arm", "hat", 0.4f); Same("first half of a fade", Drawn(s), Arm); Fade("arm", "hat", 0.6f); Same("second half", Drawn(s), Hat);
            Fade("arm", "plain", 0.4f); Same("fading to a clip without keys", Drawn(s), Arm); Fade("arm", "plain", 0.6f); Same("ends in the rig's order", Drawn(s), Plain);
            Fade("plain", "arm", 0.4f); Same("fading from a clip without keys", Drawn(s), Plain); Fade("plain", "arm", 0.6f); Same("takes over half way", Drawn(s), Arm);
            Fade("arm", "hat", 0.2f); s.Settle(); Same("settling finishes the fade", Drawn(s), Hat);
            Fade("arm", "hat", 0.5f); s.Play("plain", 0.1f); s.Update(0.04f); Same("when nobody has half, the largest share decides", Drawn(s), Hat);

            // lanes: the highest one with an order decides, as long as it counts for half
            void Over(string low, string high) { s = new Skel(s.Rig); s.Play(low); s.Play(high, 0, 1); s.Update(0.01f); }
            Over("arm", "hat"); Same("the upper lane decides", Drawn(s), Hat); s.Strength(1, 0.4f); s.Update(0); Same("a weak lane does not", Drawn(s), Arm); s.Strength(1, 1); s.Update(0);
            s.Stop(1, 1); s.Update(0.25f); Same("a lane going out still does", Drawn(s), Hat); for (int i = 0; i < 2; i++) s.Update(0.2f); Same("until it is half gone", Drawn(s), Arm);
            Over("arm", "plain"); Same("a lane without an order leaves it to the one below", Drawn(s), Arm); s.Play("hat", 1, 2); s.Update(0.2f); Same("a lane coming in", Drawn(s), Arm); for (int i = 0; i < 2; i++) s.Update(0.2f); Same("once it is half there", Drawn(s), Hat);

            // drawing
            string Solo(string layers, string order) => layers + ",\"clips\":{\"c\":" + OrderClip(order) + "}";
            Picture Paint(byte r, byte g, byte b) { var p = Solid(100, 100, 255); for (int i = 0; i < p.Px.Length; i += 4) { p.Px[i] = r; p.Px[i + 1] = g; p.Px[i + 2] = b; } return p; }
            var red = Paint(200, 0, 0); var blue = Paint(0, 0, 200); var green = Paint(0, 200, 0); var half = Paint(0, 200, 0); for (int y = 0; y < 100; y++) for (int x = 0; x < 50; x++) half.Px[4 * (y * 100 + x) + 3] = 0;
            string Pixel(Raster d, int x) { var p = d.Draw(s, new View { W = 400, H = 400, Scale = 1 }, null).Px; int o = 4 * (150 * 400 + x); return $"{p[o]} {p[o + 1]} {p[o + 2]} {p[o + 3]}"; }
            s = Make(Solo(Cloth("red", "blue"), "[[0,{}],[1,{\"blue\":{\"behind\":\"red\"}}]]")); var draw = new Raster(s.Rig, n => n == "red.png" ? red : blue);
            s.Play("c"); s.Settle(0.9f); Same("the front layer covers", Pixel(draw, 150), "0 0 200 255"); s.Update(0.2f); Same("and is covered after the key", Pixel(draw, 150), "200 0 0 255"); for (int i = 0; i < 10; i++) s.Update(0.095f); Same("and covers again in the next round", Pixel(draw, 150), "0 0 200 255");

            // a clipped layer keeps its mask wherever the two are: spot shows only where mask has alpha, on the right half
            string masked = Cloth("mask", "spot>mask", "wall"); Raster See() => new Raster(s.Rig, n => n == "mask.png" ? half : n == "spot.png" ? blue : red);
            void Look(string moves) { s = Make(Solo(masked, $"[[0,{moves}]]")); s.Play("c"); s.Settle(); }
            Look("{}"); Same("covered by the wall", Pixel(See(), 175), "200 0 0 255");
            Look("{\"spot\":{\"front\":\"wall\"}}"); Same("clipped far from its mask", Pixel(See(), 175), "0 0 200 255"); Same("and not drawn outside it", Pixel(See(), 125), "200 0 0 255");
            Look("{\"wall\":{\"behind\":\"spot\"}}"); Same("with a layer in between", Pixel(See(), 175), "0 0 200 255"); Same("which shows outside the mask", Pixel(See(), 125), "200 0 0 255");
            Look("{\"spot\":{\"behind\":\"mask\"}}"); s.Set("wall.alpha", -1); s.Update(0.02f); Same("behind its own mask it is covered", Pixel(See(), 175), "0 200 0 255"); Same("but still clipped", Pixel(See(), 125), "0 0 0 0");

            // messages
            void Wrong(string what, string order, string path, string says, bool loop = true) => Error(what, Ordered("\"c\":" + OrderClip(order, 2, loop)), "clips.c.order" + path, says);
            Wrong("unknown layer to move", "[[0,{\"amr\":{\"behind\":\"body\"}}]]", "[0][1].amr", "did you mean \"arm\""); Wrong("unknown layer to move next to", "[[0,{}],[1,{\"arm\":{\"front\":\"bodi\"}}]]", "[1][1].arm.front", "did you mean \"body\"");
            Wrong("next to itself", "[[0,{\"arm\":{\"behind\":\"arm\"}}]]", "[0][1].arm.behind", "next to itself"); Wrong("neither", "[[0,{\"arm\":{}}]]", "[0][1].arm", "behind or front is required"); Wrong("both", "[[0,{\"arm\":{\"behind\":\"body\",\"front\":\"legs\"}}]]", "[0][1].arm", "not both");
            Wrong("misspelled side", "[[0,{\"arm\":{\"behnd\":\"body\"}}]]", "[0][1].arm", "unknown key \"behnd\""); Wrong("not an object", "[[0,{\"arm\":\"body\"}]]", "[0][1].arm", "\"behind\""); Wrong("a side that is no name", "[[0,{\"arm\":{\"behind\":3}}]]", "[0][1].arm.behind", "expected text");
            Wrong("a layer twice", "[[0,{\"arm\":{\"behind\":\"body\"},\"arm\":{\"front\":\"hat\"}}]]", "[0][1]", "appears twice");
            Wrong("past the end", "[[2.5,{}]]", "[0][0]", "0..2"); Wrong("before the start", "[[-1,{}]]", "[0][0]", "out of range"); Wrong("time is no number", "[[\"a\",{}]]", "[0][0]", "expected a number"); Wrong("not increasing", "[[1,{}],[1,{\"arm\":{\"behind\":\"body\"}}]]", "[1]", "must increase");
            Wrong("no moves given", "[[1]]", "[0]", "expected a key"); Wrong("null moves", "[[1,null]]", "[0]", "expected a key"); Wrong("moves of the wrong kind", "[[1,3]]", "[0][1]", "expected an object"); Wrong("not a key", "[4]", "[0]", "expected a key"); Wrong("not a list", "{}", "", "expected a list"); Wrong("empty", "[]", "", "order is empty");
            Wrong("a last key that the loop never reaches", "[[0,{}],[2,{\"arm\":{\"behind\":\"body\"}}]]", "[1]", "never used");
            var closed = Load(Ordered("\"c\":" + OrderClip("[[0,{}],[1,{\"arm\":{\"behind\":\"body\"}}],[2,{}]]"))); Ok("closing a loop with its first key is fine", closed.Ok && closed.Clips["c"].Order.Length == 2);
            Ok("without a loop it is an ordinary key", Load(Ordered("\"c\":" + OrderClip("[[0,{}],[2,{\"arm\":{\"behind\":\"body\"}}]]", 2, false))).Clips["c"].Order.Length == 2);
            Ok("a clip without order has none", Load(Ordered("\"c\":{\"length\":1}")).Clips["c"].Order == null);

            // rigging problems
            List<string> Say(string body) => OrderDoubts(Load(body)); string All(List<string> l) => string.Join(" | ", l);
            Same("sound orders have no warnings", All(Say(Ordered("\"c\":" + OrderClip(keys) + ",\"d\":" + OrderClip("[[0,{}]]") + ",\"e\":{\"length\":1}"))), "");
            var still = Load(Ordered("\"c\":" + OrderClip("[[0.4,{\"arm\":{\"front\":\"body\"}}]]"))); Ok("an order that changes nothing", still.Ok && still.Issues.Count == 1 && still.Issues[0].Path == "clips.c.order" && still.Issues[0].Message.Contains("already is"), string.Join(" | ", still.Issues));
            Same("a key that changes nothing", All(Say(Ordered(twice))), "clips.c.order[2]: the key changes nothing: the order is the same as from the key before it");
            Same("a layer behind its mask", All(Say(Solo(masked, "[[0,{}],[1,{\"mask\":{\"front\":\"wall\"}}]]"))), "clips.c.order[1]: layer \"spot\" is now behind \"mask\", which it clips to, and is covered by it");
            Same("moved together", All(Say(Solo(masked, "[[0,{}],[1,{\"mask\":{\"front\":\"wall\"},\"spot\":{\"front\":\"mask\"}}]]"))), "");
        }
    }
}
