// The follower: its numbers against the old JavaScript (tests/data/follow.json, made by a script from web/demo/face.js), and what goes round it: Skel.Cover, the follow file's messages, takes, and the steps it is played in.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Woora.Vtuber;

namespace Woora.Tests
{
    using Face = Woora.Vtuber.Face; // the core has a Face too, which would win inside Woora
    static partial class Tests
    {
        // The controls that a follow file of these tests can name. Each has a bone of its own, so that its value is in a channel after Update.
        static readonly string[] FollowProbes = { "turn", "nod", "tilt", "lookX", "lookY", "happy", "smileMouth", "purse", "talk", "lidR", "lidL", "mouthForm" };
        // the channels of the bones of the body, which a follow file may also name, such as "body.rot"
        static readonly string[] FollowChannels = { "body.rot", "body.x", "browR.y", "browL.y" };

        // The repository, found from where the tests run, so that they work from any folder.
        static string FollowRepo()
        {
            for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
                if (File.Exists(Path.Combine(d.FullName, "examples", "claude", "follow.json"))) return d.FullName;
            throw new Exception("the repository is not above " + AppContext.BaseDirectory);
        }
        static string FollowJ(string s) => s.Replace('\'', '"');
        static string FollowMapText() => File.ReadAllText(Path.Combine(FollowRepo(), "examples", "claude", "follow.json"));

        // A figure with a bone for each probe, and the three bones of the channels above. Every probe control drives its own bone's rot with gain 1, wide range.
        static Skel FollowFigure()
        {
            var bones = new List<string> { "\"body\":{\"at\":[100,100]}", "\"browR\":{\"at\":[100,100]}", "\"browL\":{\"at\":[100,100]}" }; var controls = new List<string>();
            for (int i = 0; i < FollowProbes.Length; i++) { bones.Add("\"k" + i + "\":{\"at\":[100,100]}"); controls.Add("\"" + FollowProbes[i] + "\":{\"range\":[-1000,1000],\"drive\":{\"k" + i + ".rot\":1}}"); }
            return Make("\"bones\":{" + string.Join(",", bones) + "},\"controls\":{" + string.Join(",", controls) + "}");
        }
        // What the figure shows of a control or channel of the follow file, after Update.
        static float FollowRead(Skel s, string name)
        {
            string channel = name.Contains(".") ? name : "k" + Array.IndexOf(FollowProbes, name) + ".rot";
            return s.Channels[s.Rig.Targets[channel]];
        }
        static float FollowCh(Skel s, string channel) => s.Channels[s.Rig.Targets[channel]];

        // One picture of the tracker, then two frames of 1/60 s, as the old JavaScript does it: next(), then blink(1/60) twice.
        static void FollowPicture(Follower f, Skel s, Face face, float dt) { f.See(face, dt); f.Step(s, 1f / 60); s.Update(1f / 60); f.Step(s, 1f / 60); s.Update(1f / 60); }

        static partial void FollowTests()
        {
            PackTests(); PosesTake();
            FollowParity(); FollowCover(); FollowHides(); FollowLost(); FollowAway(); FollowBands(); FollowEither(); FollowWears(); FollowRelease(); FollowMessages(); FollowTakes(); FollowHear(); FollowBoth(); FollowSteps();
        }

        // The old JavaScript and this port, picture by picture. From half a second on, Step has taken over fully, so the values are the targets themselves.
        static void FollowParity()
        {
            var data = new Node(Json.Parse(File.ReadAllText(Path.Combine(FollowRepo(), "tests", "data", "follow.json"))), "", new List<Issue>());
            var outs = data["outputs"].Items().Select(x => x.Str()).ToArray();
            var names = data["names"].Items().Select(x => x.Str()).ToArray();
            Ok("the data has the shapes in the order of Face", names.Length == Face.Names.Length && names.SequenceEqual(Face.Names));
            string follow = FollowMapText().Replace("\"from\": \"browR\"", "\"from\": \"brow\"").Replace("\"from\": \"browL\"", "\"from\": \"brow\""); // the JavaScript moved both brows as one
            foreach (var run in data["runs"].Items())
            {
                bool mirror = run["mirror"].Bool(true); string tag = mirror ? "mirror" : "no mirror";
                string text = mirror ? follow : follow.Replace("\"wooraFollow\": 1,", "\"wooraFollow\": 1, \"mirror\": false,");
                var map = FollowMap.Load(text); Ok($"{tag}: follow file reads", map.Ok && map.Mirror == mirror, string.Join(" | ", map.Issues));
                var f = new Follower(map); var s = FollowFigure(); var pics = run["pictures"].Items();
                // worst difference of each output, then of the lids after the first and after the second blink(1/60)
                var worst = new float[outs.Length + 4]; var at = new int[worst.Length];
                for (int i = 0; i < pics.Count; i++)
                {
                    var v = pics[i].Items().Select(x => (float)x.Num(0)).ToArray();
                    var face = new Face { Yaw = v[0], Pitch = v[1], Roll = v[2], X = v[3], Y = v[4] };
                    for (int k = 0; k < face.Shapes.Length; k++) face.Shapes[k] = v[5 + k];
                    f.See(face, i == 0 ? 0 : 1f / 30); f.Step(s, 1f / 60); s.Update(1f / 60);
                    float[] got = new float[worst.Length], want = new float[worst.Length];
                    for (int j = 0; j < outs.Length; j++) { got[j] = FollowRead(s, outs[j]); want[j] = v[57 + j]; }
                    got[outs.Length] = FollowRead(s, "lidL"); want[outs.Length] = v[70]; got[outs.Length + 1] = FollowRead(s, "lidR"); want[outs.Length + 1] = v[71];
                    f.Step(s, 1f / 60); s.Update(1f / 60);
                    for (int j = 0; j < outs.Length; j++) { got[j] = FollowRead(s, outs[j]); }
                    got[outs.Length + 2] = FollowRead(s, "lidL"); want[outs.Length + 2] = v[72]; got[outs.Length + 3] = FollowRead(s, "lidR"); want[outs.Length + 3] = v[73];
                    if (i < 15) continue; // 0.5 s: the links have not all taken over yet
                    for (int j = 0; j < worst.Length; j++) { float d = Math.Abs(got[j] - want[j]); if (!(d <= worst[j])) { worst[j] = d; at[j] = i; } }
                }
                for (int j = 0; j < worst.Length; j++)
                {
                    string what = j < outs.Length ? outs[j] : j == outs.Length ? "lidL after the first blink" : j == outs.Length + 1 ? "lidR after the first blink" : j == outs.Length + 2 ? "lidL after the second blink" : "lidR after the second blink";
                    Ok($"{tag}: {what} as the old JavaScript", worst[j] <= 1e-3f, $"off by {worst[j]} at picture {at[j]}");
                }
                Ok($"{tag}: {pics.Count} pictures", pics.Count == (mirror ? 360 : 180));
            }
        }

        static void FollowCover()
        {
            const string rig = "'bones':{'a':{'at':[100,100]}},'controls':{'k':{'range':[0,100],'drive':{'a.x':1}}},'clips':{'c':{'length':1,'tracks':{'a.rot':10,'k':40,'a.y':7}}}";
            var s = Make(FollowJ(rig)); s.Play("c"); s.Update(1 / 60f);
            Near("clip moves a channel", FollowCh(s, "a.rot"), 10, 1e-4f); Near("clip moves a control", FollowCh(s, "a.x"), 40, 1e-4f);
            s.Cover("a.rot", 1); s.Update(1 / 60f); Near("cover 1 hides the channel", FollowCh(s, "a.rot"), 0, 1e-4f); Near("the other track plays on", FollowCh(s, "a.y"), 7, 1e-4f);
            s.Cover("a.rot", 0.5f); s.Update(1 / 60f); Near("cover 0.5 halves it", FollowCh(s, "a.rot"), 5, 1e-4f);
            s.Cover("a.rot", 0); s.Update(1 / 60f); Near("cover 0 gives it back", FollowCh(s, "a.rot"), 10, 1e-4f);
            s.Cover("a.rot", 1); s.Set("a.rot", 3); s.Update(1 / 60f); Near("set adds on top of a cover", FollowCh(s, "a.rot"), 3, 1e-4f);
            s.Cover("a.rot", 0.5f); s.Update(1 / 60f); Near("set adds on top of a half cover", FollowCh(s, "a.rot"), 8, 1e-4f);
            s.Set("a.rot", 0); s.Cover("a.rot", 0); s.Update(1 / 60f);
            s.Cover("k", 0.5f); s.Update(1 / 60f); Near("cover hides a control too", FollowCh(s, "a.x"), 20, 1e-4f);
            s.Cover("k", 0); s.Update(1 / 60f); Near("and gives it back", FollowCh(s, "a.x"), 40, 1e-4f);
            string msg = null; try { s.Cover("a.rotx", 1); } catch (ArgumentException e) { msg = e.Message; }
            Ok("unknown name throws with a hint", msg != null && msg.Contains("did you mean \"a.rot\""), msg ?? "no exception");

            // a cover goes on through Swap to a rig made with an outfit
            s.Cover("a.rot", 0.5f); s.Update(1 / 60f);
            s.Swap(Load(FollowJ(rig)).With("{\"wooraOutfit\": 1, \"name\": \"z\", \"bones\":{\"z\":{\"at\":[50,50]}}}", n => Img.Alpha())); s.Update(1 / 60f);
            Near("cover survives Swap", FollowCh(s, "a.rot"), 5, 1e-4f); Near("the clip plays on after Swap", FollowCh(s, "a.y"), 7, 1e-4f);
        }

        // A clip's blink drives the same lid as a followed one: while the face is followed the blink is hidden, and the unrelated track plays on.
        static string FollowHideRig = FollowJ("'bones':{'k':{'at':[100,100]},'a':{'at':[100,100]}},'controls':{'lidR':{'range':[-1000,1000],'drive':{'k.rot':1}},'blink':{'range':[0,1],'drive':{'k.rot':1}}},'clips':{'c':{'length':1,'tracks':{'blink':1,'a.y':7}}}");
        static void FollowHides()
        {
            var s = Make(FollowHideRig); s.Play("c"); s.Update(1 / 60f);
            Near("the blink plays without a face", FollowCh(s, "k.rot"), 1, 1e-4f);
            var f = new Follower(FollowMap.Load(FollowJ("{'wooraFollow':1,'controls':{'lidR':'lidR'}}")));
            for (int i = 0; i < 40; i++) FollowPicture(f, s, new Face(), 1f / 30);
            Near("a followed lid hides the clip's blink", FollowCh(s, "k.rot"), 0, 1e-3f); Near("the unrelated track plays on", FollowCh(s, "a.y"), 7, 1e-4f);
        }

        // The face is lost: the clip comes back softly, in less than a second after it is forgotten, and without a jump.
        static void FollowLost()
        {
            var s = Make(FollowHideRig); s.Play("c"); s.Update(1 / 60f);
            var f = new Follower(FollowMap.Load(FollowJ("{'wooraFollow':1,'controls':{'lidR':'lidR'}}")));
            for (int i = 0; i < 40; i++) FollowPicture(f, s, new Face(), 1f / 30);
            float prev = FollowCh(s, "k.rot"), most = 0, back = -1; // back: seconds after the loss until the blink is back
            for (int j = 1; j <= 150; j++)
            {
                if (j % 2 == 0) f.See(null, 1f / 30); // a picture every two frames, with none to see
                f.Step(s, 1f / 60); s.Update(1f / 60);
                float now = FollowCh(s, "k.rot"); most = Math.Max(most, Math.Abs(now - prev)); prev = now;
                if (back < 0 && Math.Abs(now - 1) < 0.01f) back = j / 60f;
            }
            Ok("the clip comes back within a second after the face is forgotten", back > 0 && back - 0.6f <= 1, $"back after {back} s");
            // the blink fades with a time of 0.15 s (Soft), so one frame of 1/60 s moves it by at most 1 - exp(-(1/60) / 0.15)
            float fastest = 1 - MathF.Exp(-(1 / 60f) / 0.15f); Ok("no jump as the clip comes back", most <= fastest + 1e-4f, $"largest step {most}, allowed {fastest}");
        }

        // Holds the yaw at one angle until the figure has caught up, and gives what the figure shows.
        static float FollowAt(Follower f, Skel s, float yaw, double seconds)
        {
            for (int i = 0; i < (int)Math.Round(seconds * 30); i++) FollowPicture(f, s, new Face { Yaw = yaw }, 1f / 30);
            return FollowRead(s, "turn");
        }
        static float FollowBlind(Follower f, Skel s, double seconds)
        {
            for (int i = 0; i < (int)Math.Round(seconds * 30); i++) FollowPicture(f, s, null, 1f / 30);
            return FollowRead(s, "turn");
        }

        // A face turned away is lost by every tracker. Lost from far round, the figure stays where it stands for Hold seconds; lost near the front, it is let go after Forget as before.
        static void FollowAway()
        {
            string map = FollowJ("{'wooraFollow':1,'mirror':false,'controls':{'turn':{'from':'yaw','full':26,'most':14}}}");
            var f = new Follower(FollowMap.Load(map)); var s = FollowFigure();
            FollowAt(f, s, 0, 1); float far = FollowAt(f, s, 45, 2);
            Ok("turned far round", far > 12, $"turn {far}"); Ok("and counted as turned away", f.Away);
            float held = FollowBlind(f, s, 1.5); // past Forget, well inside Hold
            Ok("a face lost from far round is held", f.Following); Near("and the figure stays turned", held, far, 1e-3f);
            FollowBlind(f, s, 2); Ok("and let go after Hold", !f.Following);
            Near("then the figure comes back to rest", FollowBlind(f, s, 1), 0, 1e-2f);

            f = new Follower(FollowMap.Load(map)); s = FollowFigure();
            FollowAt(f, s, 0, 1); FollowAt(f, s, 10, 2); Ok("a face near the front is not turned away", !f.Away);
            FollowBlind(f, s, 0.8); Ok("and losing it lets the figure go as before", !f.Following);
        }

        // Steps cut a signal into bands and give a whole number, counted from the band that holds 0, so that one link picks a drawing on both sides of the front.
        static void FollowBands()
        {
            var map = FollowMap.Load(FollowJ("{'wooraFollow':1,'mirror':false,'controls':{'turn':{'from':'yaw','steps':[-60,-25,25,60],'slack':5}}}"));
            Ok("a steps link reads", map.Ok, string.Join(" | ", map.Issues));
            Ok("its reach is the bands on both sides of the front", map.Links[0].Reach() == (-2f, 2f), $"{map.Links[0].Reach()}");
            var f = new Follower(map); var s = FollowFigure();
            Near("at rest it is the front", FollowAt(f, s, 0, 1), 0, 1e-4f);
            Near("far to one side is the last band", FollowAt(f, s, 70, 2), 2, 1e-4f);
            Near("part way is the one between", FollowAt(f, s, 40, 2), 1, 1e-4f);
            Near("and far to the other side", FollowAt(f, s, -70, 3), -2, 1e-4f);
            Near("a band is whole as it is picked, never half way", FollowAt(f, s, -40, 2), -1, 1e-4f);
            // slack: 28 is within 5 of the step at 25, so it keeps the band it came from, whichever side that was
            var back = new Follower(FollowMap.Load(FollowJ("{'wooraFollow':1,'mirror':false,'controls':{'turn':{'from':'yaw','steps':[-60,-25,25,60],'slack':5}}}"))); var t = FollowFigure();
            FollowAt(back, t, 0, 1); FollowAt(back, t, 70, 2);
            Near("coming back, slack holds the band", FollowAt(back, t, 28, 2), 1, 1e-4f);
            Near("and lets it go further in", FollowAt(back, t, 18, 2), 0, 1e-4f);
            Near("back at the front", FollowAt(f, s, 0, 2), 0, 1e-4f);
            Near("and going out, slack holds the front", FollowAt(f, s, 28, 2), 0, 1e-4f);
        }

        // A figure whose other side is the same drawing mirrored only wants to know how far the head is turned, not which way.
        static void FollowEither()
        {
            var map = FollowMap.Load(FollowJ("{'wooraFollow':1,'mirror':false,'controls':{'turn':{'from':'yaw','steps':[25,60],'slack':5,'either':true}}}"));
            Ok("a steps link may read either way", map.Ok, string.Join(" | ", map.Issues));
            Ok("and then its bands have no side", map.Links[0].Reach() == (0f, 2f), $"{map.Links[0].Reach()}");
            var f = new Follower(map); var s = FollowFigure();
            Near("at rest it is the front", FollowAt(f, s, 0, 1), 0, 1e-4f);
            Near("far to one side is the last band", FollowAt(f, s, 70, 2), 2, 1e-4f);
            Near("as far to the other side is the same", FollowAt(f, s, -70, 2), 2, 1e-4f);
            Near("and part way, either way", FollowAt(f, s, -40, 2), 1, 1e-4f);
            Near("back at the front", FollowAt(f, s, 0, 2), 0, 1e-4f);
            Near("slack holds the front on the way out, on that side too", FollowAt(f, s, -28, 2), 0, 1e-4f);
            FollowAt(f, s, -70, 2);
            Near("and holds the band on the way back", FollowAt(f, s, -28, 2), 1, 1e-4f);

            var bend = FollowMap.Load(FollowJ("{'wooraFollow':1,'mirror':false,'controls':{'turn':{'from':'yaw','full':30,'most':10,'either':true}}}"));
            Ok("a bend may read either way as well", bend.Ok, string.Join(" | ", bend.Issues));
            Ok("and then never goes below rest", bend.Links[0].Reach() == (0f, 10f), $"{bend.Links[0].Reach()}");
            var g = new Follower(bend); var r = FollowFigure(); FollowAt(g, r, 0, 1);
            float one = FollowAt(g, r, 30, 2), other = FollowAt(g, r, -30, 2);
            Near("both sides give the same", one, other, 1e-4f); Ok("and it is not nothing", one > 1, $"{one}");
        }

        // A rig that draws itself three times over: one skin group, one option for each view, each bringing its own bones.
        static string FollowViewRig = FollowJ("'bones':{'body':{'at':[100,100]},'quarterRoot':{'parent':'body','at':[100,100]},'sideRoot':{'parent':'body','at':[100,100]}}," +
            "'layers':[{'name':'F','at':[1,1],'bind':'body'},{'name':'Q','at':[1,1],'bind':'quarterRoot'},{'name':'S','at':[1,1],'bind':'sideRoot'}]," +
            "'skins':{'view':{'default':'front','options':{'front':{'show':['F']},'quarter':{'show':['Q'],'with':['quarterRoot']},'side':{'show':['S'],'with':['sideRoot']}}}}");

        // A link may wear a skin instead of moving a control, so the figure changes to another drawing of itself as the head turns. Only a link that picks may: a figure is in one skin or the other.
        static void FollowWears()
        {
            var s = Make(FollowViewRig);
            var map = FollowMap.Load(FollowJ("{'wooraFollow':1,'mirror':false,'controls':{'view':{'from':'yaw','steps':[25,60],'slack':5,'either':true,'wear':['front','quarter','side']}}}"), s.Rig);
            Ok("a link may wear a skin", map.Ok, string.Join(" | ", map.Issues));
            var f = new Follower(map);
            string At(float yaw, double seconds) { for (int i = 0; i < (int)Math.Round(seconds * 30); i++) FollowPicture(f, s, new Face { Yaw = yaw }, 1f / 30); return s.Worn("view"); }
            bool Moves(string bone) => s.Active(s.Rig.Bones.Find(b => b.Name == bone));
            Ok("the front to begin with", At(0, 1) == "front", s.Worn("view"));
            Ok("turned, the quarter", At(40, 2) == "quarter", s.Worn("view"));
            Ok("further round, the side", At(70, 2) == "side", s.Worn("view"));
            Ok("the bones of the view it wears move", Moves("sideRoot")); Ok("and those of the views it does not are still", !Moves("quarterRoot"));
            Ok("the other way wears the same drawing", At(-70, 2) == "side", s.Worn("view"));
            Ok("back at the front", At(0, 2) == "front", s.Worn("view"));
            Ok("and slack holds it there on the way out", At(28, 1) == "front", s.Worn("view"));
            At(70, 2); for (int i = 0; i < 30 * 5; i++) FollowPicture(f, s, null, 1f / 30);
            Ok("a face that goes for good brings it home", s.Worn("view") == "front", s.Worn("view"));
            At(70, 2); f.Release(s); Ok("and so does letting the figure go", s.Worn("view") == "front", s.Worn("view"));

            // a switch wears one option while it is off and one while it is on
            var two = FollowMap.Load(FollowJ("{'wooraFollow':1,'mirror':false,'controls':{'view':{'from':'yaw','above':30,'below':20,'wear':['front','side']}}}"), s.Rig);
            Ok("a switch may wear as well", two.Ok, string.Join(" | ", two.Issues));
            var g = new Follower(two); var r = Make(FollowViewRig);
            string Flip(float yaw, double seconds) { for (int i = 0; i < (int)Math.Round(seconds * 30); i++) FollowPicture(g, r, new Face { Yaw = yaw }, 1f / 30); return r.Worn("view"); }
            Flip(0, 1); Ok("off is the first option", Flip(10, 1) == "front", r.Worn("view")); Ok("on is the second", Flip(45, 1) == "side", r.Worn("view"));
            Ok("and below holds it on", Flip(25, 1) == "side", r.Worn("view"));
        }

        static void FollowRelease()
        {
            var s = Make(FollowHideRig); s.Play("c"); s.Update(1 / 60f);
            var f = new Follower(FollowMap.Load(FollowJ("{'wooraFollow':1,'controls':{'lidR':'lidR'}}")));
            for (int i = 0; i < 40; i++) FollowPicture(f, s, new Face(), 1f / 30);
            Near("hidden while followed", FollowCh(s, "k.rot"), 0, 1e-3f);
            f.Release(s); s.Update(1 / 60f);
            Near("release gives the clip back at once", FollowCh(s, "k.rot"), 1, 1e-4f); Near("and its other track", FollowCh(s, "a.y"), 7, 1e-4f);
        }

        // what a follow file must not do: each mistake is an error that names it
        static void FollowMessages()
        {
            void Bad(string what, string text, string says, string hint, Rig rig = null)
            {
                var m = FollowMap.Load(text, rig);
                Ok(what, !m.Ok && m.Issues.Any(i => i.Level == "error" && (i.Message + " " + (i.Hint ?? "")).Contains(says) && (hint == null || (i.Hint ?? "").Contains(hint))), "got: " + string.Join(" | ", m.Issues));
                bool threw = false; try { new Follower(m); } catch (ArgumentException) { threw = true; }
                Ok(what + " stops the follower", threw);
            }
            var probe = FollowFigure().Rig;
            Ok("the example file fits the probe figure", FollowMap.Load(FollowMapText(), probe) is FollowMap ok && ok.Ok);
            Bad("misspelled control", FollowJ("{'wooraFollow':1,'controls':{'tun':{'from':'yaw','full':26,'most':14}}}"), "tun", "turn", probe);
            Bad("misspelled signal", FollowJ("{'wooraFollow':1,'controls':{'turn':{'from':'yw','full':26,'most':14}}}"), "yw", "yaw");
            Bad("two ways at once", FollowJ("{'wooraFollow':1,'controls':{'turn':{'from':'yaw','full':26,'most':14,'range':[0,1]}}}"), "one way only", null);
            Bad("with a non-switch", FollowJ("{'wooraFollow':1,'controls':{'turn':{'from':'yaw','full':26,'most':14},'happy':{'from':'smile','range':[0.5,0.85],'to':[1,0],'with':'turn'}}}"), "\"turn\" is no switch", "above");
            Bad("unknown key", FollowJ("{'wooraFollow':1,'controls':{'turn':{'from':'yaw','full':26,'most':14,'fulll':2}}}"), "unknown key \"fulll\"", null);
            Bad("steps and a bend at once", FollowJ("{'wooraFollow':1,'controls':{'turn':{'from':'yaw','steps':[-25,25],'full':26,'most':14}}}"), "one way only", null);
            Bad("steps that do not rise", FollowJ("{'wooraFollow':1,'controls':{'turn':{'from':'yaw','steps':[25,-25]}}}"), "must rise", null);
            Bad("steps with no numbers", FollowJ("{'wooraFollow':1,'controls':{'turn':{'from':'yaw','steps':[]}}}"), "at least one number", "[-60, -25, 25, 60]");
            Bad("slack with no steps", FollowJ("{'wooraFollow':1,'controls':{'turn':{'from':'yaw','slack':5}}}"), "is missing", "[-60, -25, 25, 60]");
            Bad("a step below 0 while reading either way", FollowJ("{'wooraFollow':1,'controls':{'turn':{'from':'yaw','steps':[-25,25],'either':true}}}"), "has no side", "[25, 60]");
            var views = Make(FollowViewRig).Rig;
            Bad("wearing from a link that does not pick", FollowJ("{'wooraFollow':1,'controls':{'view':{'from':'yaw','full':26,'most':14,'wear':['front','side']}}}"), "only a link that picks", "steps", views);
            Bad("too few options for the bands", FollowJ("{'wooraFollow':1,'controls':{'view':{'from':'yaw','steps':[25,60],'either':true,'wear':['front','side']}}}"), "names 2 options, but the link gives 3", "one option for each band", views);
            Bad("too many for a switch", FollowJ("{'wooraFollow':1,'controls':{'view':{'from':'yaw','above':30,'wear':['front','quarter','side']}}}"), "the link gives 2", "while it is on", views);
            Bad("wearing nothing", FollowJ("{'wooraFollow':1,'controls':{'view':{'from':'yaw','above':30,'wear':[]}}}"), "names no option", "\"quarter\"", views);
            Bad("a skin group the rig has not", FollowJ("{'wooraFollow':1,'controls':{'veiw':{'from':'yaw','above':30,'wear':['front','side']}}}"), "no skin group named \"veiw\"", "view", views);
            Bad("an option the group has not", FollowJ("{'wooraFollow':1,'controls':{'view':{'from':'yaw','above':30,'wear':['front','sideways']}}}"), "no option named \"sideways\"", "side", views);
            var wide = FollowMap.Load(FollowJ("{'wooraFollow':1,'controls':{'turn':{'from':'yaw','steps':[-25,25],'slack':30}}}"));
            Ok("slack as wide as a band is a warning, not an error", wide.Ok && wide.Issues.Any(i => i.Level == "warning" && i.Message.Contains("as wide as")), string.Join(" | ", wide.Issues));
        }

        // A take: written as Writer does it, read again to the same numbers, with a frame without a face; and a wrong name is an error.
        static void FollowTakes()
        {
            var w = new Take.Writer(); var times = new List<float>(); var faces = new List<Face>(); float time = 0;
            for (int i = 0; i < 40; i++)
            {
                float dt = i == 0 ? 0 : 1f / 30; time += dt; times.Add(time);
                if (i == 20) { w.Add(null, dt); faces.Add(null); continue; }
                var f = new Face { Yaw = 30 * MathF.Sin(i * 0.4f), Pitch = 9 * MathF.Cos(i * 0.3f), Roll = 5 * MathF.Sin(i), X = 2 * MathF.Sin(i * 0.2f), Y = MathF.Cos(i * 0.1f) };
                for (int k = 0; k < f.Shapes.Length; k++) f.Shapes[k] = (float)(0.5 + 0.5 * Math.Sin(i * 0.7 + k));
                faces.Add(f); w.Add(f, dt, i % 5 == 0 ? -1 : 0.25f * (i % 4), 0.1f * (i % 7) - 0.3f);
            }
            var take = Take.Load(w.ToString()); Ok("written take reads", take.Ok, string.Join(" | ", take.Issues));
            Ok("the same number of frames", take.Frames.Count == 40, $"{take.Frames.Count}");
            float worst = 0; bool seenOk = true;
            for (int i = 0; i < take.Frames.Count && i < 40; i++)
            {
                var q = take.Frames[i]; worst = Math.Max(worst, Math.Abs(q.time - times[i]));
                var want = faces[i]; if (want == null) { seenOk &= !q.face.Seen; continue; }
                seenOk &= q.face.Seen;
                for (int k = 0; k < 52; k++) worst = Math.Max(worst, Math.Abs(q.face.Shapes[k] - want.Shapes[k]));
                worst = Math.Max(worst, Math.Abs(q.face.Yaw - want.Yaw)); worst = Math.Max(worst, Math.Abs(q.face.Pitch - want.Pitch)); worst = Math.Max(worst, Math.Abs(q.face.Y - want.Y));
            }
            Ok("a frame without a face has none", seenOk); Ok("written numbers come back", worst < 2e-4f, $"worst difference {worst}");
            Ok("a frame without a face has no voice", take.Frames[20].voice < 0 && !take.Frames[20].face.Seen);
            var bad = Take.Load("{\"wooraTake\": 1, \"names\": [\"yaw\", \"jawOpenX\"], \"frames\": [[0, 1, 2]]}");
            Ok("a wrong name is an error", bad.Issues.Any(i => i.Level == "error" && i.Message.Contains("\"jawOpenX\"") && (i.Hint ?? "").Contains("jawOpen\"")), string.Join(" | ", bad.Issues));
        }

        // Hear alone moves only talk and mouthForm, and with mouth "face" it moves nothing.
        static void FollowHear()
        {
            var map = FollowJ("{'wooraFollow':1,'controls':{'turn':{'from':'yaw','full':26,'most':14},'happy':'smile','talk':'talk','mouthForm':'mouthForm'}}");
            var s = FollowFigure(); var f = new Follower(FollowMap.Load(map));
            for (int i = 0; i < 60; i++) { f.Hear(0.8f, 0.5f); f.Step(s, 1f / 60); s.Update(1f / 60); } // Hear lasts a quarter of a second, so it is called all the time
            Near("voice opens the mouth", FollowRead(s, "talk"), 0.8f, 1e-3f); Near("voice gives the form", FollowRead(s, "mouthForm"), 0.5f, 1e-3f);
            Near("voice alone does not turn", FollowRead(s, "turn"), 0, 1e-4f); Near("nor smile", FollowRead(s, "happy"), 0, 1e-4f);

            var face = FollowJ("{'wooraFollow':1,'mouth':'face','controls':{'talk':'talk','mouthForm':'mouthForm'}}");
            s = FollowFigure(); f = new Follower(FollowMap.Load(face));
            for (int i = 0; i < 40; i++) { f.Hear(0.8f, 0.5f); f.Step(s, 1f / 60); s.Update(1f / 60); }
            Near("mouth face ignores Hear", FollowRead(s, "talk"), 0, 1e-4f); Near("and its form", FollowRead(s, "mouthForm"), 0, 1e-4f);
        }

        // A camera and a voice at once, as they come in life: the voice in pieces of 1/23 s, the camera 80 ms later and at 30 pictures a second, each with a form of its own.
        static void FollowBoth()
        {
            var f = new Follower(FollowMap.Load(FollowMapText())); var s = FollowFigure(); float talk = 0, form = 0, step = 0, turn = 0; int opened = 0; bool open = false, loud = false;
            double Syllable(double t) => t > 1 && t < 5 && (t * 4) % 1 < 0.6 ? 1 : 0; // four a second
            void Run(double from, double to, Func<double, double> voice, Func<double, double> jaw)
            {
                double piece = 2048 / 48000.0;
                for (int i = (int)Math.Round(from * 60); i < to * 60; i++)
                {
                    double t = i / 60.0; if (i % 2 == 0) { var p = new Face(); p.Set("jawOpen", (float)jaw(t)); f.See(p, 1f / 30); }
                    double v = voice(Math.Floor(t / piece) * piece); f.Hear((float)v, v > 0 ? -0.9f : 0.5f); f.Step(s, 1f / 60); s.Update(1f / 60);
                    float a = FollowRead(s, "talk"), b = FollowRead(s, "mouthForm"); step = Math.Max(step, Math.Abs(a - talk)); turn = Math.Max(turn, Math.Abs(b - form)); talk = a; form = b;
                    if (a > 0.5f && !open) { open = true; opened++; } else if (a < 0.35f) open = false; loud |= a > 0.7f;
                }
            }
            Run(0, 5, Syllable, t => 0.4 * Syllable(t - 0.08));
            Ok("each syllable opens the mouth once, though the camera comes later", opened == 16 && loud, $"{opened} openings of 16 syllables");
            Ok("the mouth never jumps", step < 0.4f, $"{step} in a frame"); Ok("nor does its form", turn < 0.25f, $"{turn} in a frame");
            Run(5, 7, t => 0, t => 0.5); Near("quiet, the mouth follows the camera", talk, 1, 1e-3f);
            Run(7, 8, t => 0.6, t => 0.02); Near("and speaking, the voice", talk, 0.6f, 1e-2f);
        }

        // The same take in steps of 1/30 and of 1/120 s ends in the same place. A synthetic take: 4 s, a voice, and a gap without a face.
        static void FollowSteps()
        {
            var w = new Take.Writer();
            for (int i = 0; i < 120; i++)
            {
                float dt = i == 0 ? 0 : 1f / 30, t = i / 30f;
                if (i >= 60 && i < 75) { w.Add(null, dt); continue; }
                var f = new Face { Yaw = 25 * MathF.Sin(t * 2.1f), Pitch = 8 * MathF.Sin(t * 1.3f), Roll = 6 * MathF.Sin(t * 0.7f), X = 2 * MathF.Sin(t), Y = MathF.Sin(t * 0.5f) };
                f.Shapes[Face.Find("jawOpen")] = 0.5f + 0.5f * MathF.Sin(t * 9f); f.Shapes[Face.Find("mouthSmileLeft")] = 0.5f + 0.5f * MathF.Sin(t * 0.9f); f.Shapes[Face.Find("mouthSmileRight")] = f.Shapes[Face.Find("mouthSmileLeft")];
                f.Shapes[Face.Find("eyeBlinkLeft")] = i % 50 < 3 ? 1 : 0; f.Shapes[Face.Find("eyeBlinkRight")] = f.Shapes[Face.Find("eyeBlinkLeft")];
                w.Add(f, dt, 0.5f + 0.5f * MathF.Sin(t * 5f), 0.3f * MathF.Sin(t * 2f));
            }
            var take = Take.Load(w.ToString()); Ok("synthetic take reads", take.Ok, string.Join(" | ", take.Issues));
            float turnMax30 = 0, turnMax120 = 0;
            var a = FollowPlay(take, 1.0 / 30, out turnMax30); var b = FollowPlay(take, 1.0 / 120, out turnMax120);
            Ok("the take moves the figure", turnMax30 > 5, $"largest turn {turnMax30}");
            float worst = 0; string where = "";
            for (int i = 0; i < a.Length; i++) { float d = Math.Abs(a[i] - b[i]); if (d > worst) { worst = d; where = FollowAll[i]; } }
            Ok("steps of 1/30 and 1/120 end together", worst < 0.02f, $"off by {worst} at {where}"); // a voice on the move is read once a frame, so a little is left
        }
        // skills/woora/poses.take.json makes one face a second, and skills/woora/vtuber.md has a table of them. Both say the same
        static void PosesTake()
        {
            var take = Take.Load(File.ReadAllText(Path.Combine(FollowRepo(), "skills", "woora", "poses.take.json"))); Ok("the poses read", take.Ok && take.Length == 20, string.Join(" | ", take.Issues));
            var f = new Follower(FollowMap.Load(FollowMapText())); var s = FollowFigure(); double from = -1; string[] all = { "turn", "nod", "tilt", "lookX", "lookY", "browR.y", "lidR", "lidL", "happy", "talk", "mouthForm" };
            // what each second shows: + or - for a control that is far on one side. The others are at rest
            string[] want = { "", "turn-", "turn+", "nod+", "nod-", "turn- nod+", "turn+ nod-", "tilt-", "tilt+", "lookX+", "lookY+", "browR.y-", "browR.y+", "lidR+ lidL+", "lidR+", "happy+", "talk+", "talk+ mouthForm-", "talk+ mouthForm+", "happy+ talk+" };
            float[] rest = null;
            for (int i = 0; i < want.Length; i++)
            {
                for (double to = i == 0 ? 0 : from + 1 / 60.0; to <= i + 1e-6; to += 1 / 60.0) { take.Play(f, s, (float)from, (float)to); s.Update((float)(to - Math.Max(0, from))); from = to; }
                var now = all.Select(n => FollowRead(s, n)).ToArray(); rest ??= now; var far = new[] { 8, 6, 6, 0.6f, 0.6f, 2, 0.9f, 0.9f, 0.8f, 0.25f, 0.6f };
                string got = string.Join(" ", all.Select((n, k) => (n, d: now[k] - rest[k], far: far[k])).Where(x => Math.Abs(x.d) >= x.far).Select(x => x.n + (x.d > 0 ? "+" : "-")));
                Ok($"pose {i} is what the guide says", got == want[i], $"\"{got}\", not \"{want[i]}\"");
            }
        }
        // a whole figure in one file: what a page reads out of it is what was put in
        static void PackTests()
        {
            string dir = Path.Combine(Path.GetTempPath(), "woora-pack-" + Guid.NewGuid().ToString("N")), o = Path.Combine(dir, "hero.woora"), rigPath = Path.Combine(FollowRepo(), "examples", "claude", "rig.json");
            int Run(out string said, params string[] args) { var was = Console.Out; var w = new StringWriter(); Console.SetOut(w); try { return Woora.Cli.Program.Main(args); } finally { Console.SetOut(was); said = w.ToString(); } }
            try
            {
                Ok("pack works", Run(out var said, "pack", rigPath, "-o", o, "--crop", "520,230,640,770") == 0, said); var m = ((JObj)Json.Parse(File.ReadAllText(o))).Map;
                Ok("pack keeps the rig", (string)m["rig"] == File.ReadAllText(rigPath)); Ok("pack keeps the follow file", (string)m["follow"] == FollowMapText()); Ok("pack takes the name of the file", (string)m["name"] == "hero");
                var a = Atlas.Load((string)m["atlas"]); Ok("the rig loads from the pack", a.LoadRig((string)m["rig"]).Ok);
                string png = Path.Combine(dir, "page.png"); File.WriteAllBytes(png, System.Convert.FromBase64String((string)((JObj)m["pages"]).Map[a.Pages[0].Image])); var p = Woora.Cli.Png.Read(png); Ok("the page is a picture of its size", p.W == a.Pages[0].W && p.H == a.Pages[0].H);
                string bad = Path.Combine(dir, "bad.json"); File.WriteAllText(bad, FollowJ("{'wooraFollow':1,'controls':{'nobody':'talk'}}")); Ok("pack turns down a follow file that does not fit", Run(out said, "pack", rigPath, "-o", Path.Combine(dir, "x.woora"), "--map", bad) == 1 && said.Contains("nobody") && !File.Exists(Path.Combine(dir, "x.woora")), said);
            }
            finally { Directory.Delete(dir, true); }
        }
        static readonly string[] FollowAll = FollowProbes.Concat(FollowChannels).ToArray();

        static float[] FollowPlay(Take take, double h, out float turnMax)
        {
            var f = new Follower(FollowMap.Load(FollowMapText())); var s = FollowFigure(); turnMax = 0;
            double from = -1, to = 0; // the first interval takes the frame at 0
            while (true)
            {
                take.Play(f, s, (float)from, (float)to); s.Update((float)(to - Math.Max(0, from)));
                turnMax = Math.Max(turnMax, Math.Abs(FollowRead(s, "turn")));
                if (to >= take.Length) break;
                from = to; to = Math.Min(take.Length, to + h);
            }
            return FollowAll.Select(n => FollowRead(s, n)).ToArray();
        }
    }
}
