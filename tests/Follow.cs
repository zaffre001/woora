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
            FollowParity(); FollowCover(); FollowHides(); FollowLost(); FollowAway(); FollowBands(); FollowEither(); FollowWears(); FollowBodySignals(); FollowFive(); FollowGateLost(); FollowGestures(); FollowFingers(); FollowFlatTurn(); FollowPicks(); FollowBodyTake(); FollowRelease(); FollowMessages(); FollowTakes(); FollowHear(); FollowBoth(); FollowSteps();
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

        // A body standing square to the camera: the shoulders a fifth of the picture apart, each arm hanging straight down in two equal pieces.
        // yaw turns it about the upright, roll tilts the shoulder line clockwise, and scale is how near the person sits. The person's own left lies at the larger picture x.
        static Body FollowBodyAt(float yaw = 0, float roll = 0, float scale = 1, float x = 0.5f, float y = 0.4f, bool handL = true, bool handR = true)
        {
            var b = new Body { HandL = handL, HandR = handR };
            double ry = yaw * Math.PI / 180, rr = roll * Math.PI / 180;
            float w = 0.1f * scale, arm = 0.12f * scale;
            double cx = Math.Cos(rr) * Math.Cos(ry), cy = Math.Sin(rr), cz = Math.Sin(ry);
            void Limb(int s, int e, int wrist, float side)
            {
                float sx = (float)(x + side * w * cx), sy = (float)(y + side * w * cy), sz = (float)(-side * w * cz);   // turned to the picture's right, the right shoulder comes toward the camera
                b.Put(s, sx, sy, sz); b.Put(e, sx, sy + arm, sz); b.Put(wrist, sx, sy + 2 * arm, sz);
            }
            Limb(Body.ShoulderL, Body.ElbowL, Body.WristL, 1); Limb(Body.ShoulderR, Body.ElbowR, Body.WristR, -1);
            return b;
        }
        // Bends one arm so its wrist lands ax, ay from its shoulder, measured in arm lengths, with both pieces of the arm the length they were drawn. The elbow bends to the side it has to.
        static void FollowReach(Body b, bool left, float ax, float ay)
        {
            int s = left ? Body.ShoulderL : Body.ShoulderR, e = left ? Body.ElbowL : Body.ElbowR, w = left ? Body.WristL : Body.WristR;
            float sx = b.X(s), sy = b.Y(s), z = b.Z(s);
            double piece = Math.Sqrt(FollowSq(b.X(e) - sx) + FollowSq(b.Y(e) - sy)), arm = 2 * piece;
            double dx = ax * arm, dy = ay * arm, d = Math.Sqrt(dx * dx + dy * dy);
            double outward = Math.Sqrt(Math.Max(0, piece * piece - d * d / 4)), ux = d < 1e-9 ? 1 : dx / d, uy = d < 1e-9 ? 0 : dy / d;
            b.Put(w, (float)(sx + dx), (float)(sy + dy), z);
            b.Put(e, (float)(sx + dx / 2 - uy * outward), (float)(sy + dy / 2 + ux * outward), z);
        }
        static double FollowSq(double v) => v * v;

        // One picture of a tracker that sees a body as well, then two frames, as FollowPicture does.
        static void FollowSeen(Follower f, Skel s, Face face, Body body, float dt) { f.See(face, body, dt); f.Step(s, 1f / 60); s.Update(1f / 60); f.Step(s, 1f / 60); s.Update(1f / 60); }
        static float FollowStood(Follower f, Skel s, Face face, Body body, double seconds, string probe)
        {
            for (int i = 0; i < (int)Math.Round(seconds * 30); i++) FollowSeen(f, s, face, body, 1f / 30);
            return FollowRead(s, probe);
        }

        static string FollowBodyMap = FollowJ("{'wooraFollow':1,'mirror':false,'controls':{'turn':'bodyYaw','tilt':'bodyRoll','nod':'bodyX'," +
            "'lookX':'handLX','lookY':'handLY','happy':'handRX','smileMouth':'handRY','talk':'gripL','purse':'gripR','mouthForm':'handLRot'}}");

        // A body is measured in shoulder widths and arm lengths, so how near the person sits changes nothing, and which way it is turned comes from the depth of the two shoulders.
        static void FollowBodySignals()
        {
            var map = FollowMap.Load(FollowBodyMap, FollowFigure().Rig);
            Ok("a follow file may go by the body", map.Ok, string.Join(" | ", map.Issues));
            var f = new Follower(map); var s = FollowFigure();
            var square = FollowBodyAt();
            Near("square on, no turn", FollowStood(f, s, null, square, 1, "turn"), 0, 0.5f);
            Near("and no tilt", FollowRead(s, "tilt"), 0, 0.5f);
            Near("an arm hanging down is one arm length below the shoulder", FollowRead(s, "lookY"), 1, 0.02f);
            Near("and none of it to the side", FollowRead(s, "lookX"), 0, 0.02f);

            Near("turned to the right of the picture", FollowStood(f, s, null, FollowBodyAt(yaw: 30), 2, "turn"), 30, 1f);
            Near("and to the left", FollowStood(f, s, null, FollowBodyAt(yaw: -30), 2, "turn"), -30, 1f);
            Near("shoulders tilted clockwise", FollowStood(f, s, null, FollowBodyAt(roll: 20), 2, "tilt"), 20, 1f);

            // sitting twice as near doubles every number the tracker gives, and must change none of ours
            var near2 = new Follower(FollowMap.Load(FollowBodyMap)); var q = FollowFigure();
            Near("sitting nearer does not move the hand", FollowStood(near2, q, null, FollowBodyAt(scale: 2), 1, "lookY"), 1, 0.02f);
            Near("nor does it turn the body", FollowStood(near2, q, null, FollowBodyAt(yaw: 30, scale: 2), 2, "turn"), 30, 1f);

            // a hand away from the shoulder, half an arm to the person's left and half an arm up
            var reach = FollowBodyAt(); FollowReach(reach, true, 0.5f, -0.5f);
            var f3 = new Follower(FollowMap.Load(FollowBodyMap)); var s3 = FollowFigure();
            Near("a hand reached out to the side", FollowStood(f3, s3, null, reach, 1, "lookX"), 0.5f, 0.02f);
            Near("and lifted above the shoulder", FollowRead(s3, "lookY"), -0.5f, 0.02f);

            // the mirror swaps the figure's hands and turns them round, as it does the brows and the lids
            var mir = new Follower(FollowMap.Load(FollowBodyMap.Replace("\"mirror\":false", "\"mirror\":true"))); var s4 = FollowFigure();
            var one = FollowBodyAt(); FollowReach(one, true, 0.5f, 0); one.GripL = 1; one.GripR = 0;
            FollowStood(mir, s4, null, one, 1, "lookX");
            Near("mirrored, the person's left hand is the figure's right", FollowRead(s4, "happy"), -0.5f, 0.02f);
            Near("and the figure's left is where the person's right is", FollowRead(s4, "lookX"), 0, 0.02f);
            Near("a fist swaps sides too", FollowRead(s4, "purse"), 1, 0.02f); Near("and the other hand is open", FollowRead(s4, "talk"), 0, 0.02f);

            // A turn foreshortens the line between the shoulders: at 50 degrees it is two thirds as wide. Measured against that, a body that stood
            // still would slide further the further it turned, so it is measured against the width it stood at while it was being centred.
            var still = new Follower(FollowMap.Load(FollowBodyMap)); var s5 = FollowFigure();
            Near("standing square, the body is where it stood", FollowStood(still, s5, null, FollowBodyAt(), 1, "nod"), 0, 0.5f);
            Near("turning on the spot does not take it sideways", FollowStood(still, s5, null, FollowBodyAt(yaw: 50), 2, "nod"), 0, 1f);
            Near("nor up or down", FollowStood(still, s5, null, FollowBodyAt(roll: 25), 2, "nod"), 0, 1f);
            Near("but a step of a quarter of its width does", FollowStood(still, s5, null, FollowBodyAt(x: 0.55f), 2, "nod"), 25, 1f);

            // An arm held straight at the camera is barely any arm in the picture: shoulder, elbow and wrist all but on top of each other. Measured
            // against that, a wrist a hair to one side of the shoulder would read as an arm held all the way out, and the tracker's trembling would
            // throw it from one side to the other. It is measured against no less than the shoulders' width, which the arm is longer than.
            var point = new Follower(FollowMap.Load(FollowBodyMap)); var s6 = FollowFigure();
            FollowStood(point, s6, null, FollowBodyAt(), 1, "lookX");
            var at = FollowBodyAt(); float px = at.X(Body.ShoulderL), py = at.Y(Body.ShoulderL);
            at.Put(Body.ElbowL, px + 0.0015f, py + 0.0005f, 0.12f); at.Put(Body.WristL, px + 0.003f, py + 0.001f, 0.24f);
            Near("an arm held at the camera keeps its hand by the shoulder", FollowStood(point, s6, null, at, 2, "lookX"), 0, 0.05f);
            Near("not out to the side", FollowRead(s6, "lookY"), 0, 0.05f);
            var out1 = FollowBodyAt(); FollowReach(out1, true, 1, 0);
            Near("while an arm held out is still one arm out", FollowStood(point, s6, null, out1, 2, "lookX"), 1, 0.02f);
        }

        // Face, voice, body, left hand and right hand are let go of one at a time, so losing a hand takes back its own arm and nothing else.
        static void FollowFive()
        {
            var map = FollowMap.Load(FollowJ("{'wooraFollow':1,'mirror':false,'controls':{'turn':{'from':'yaw','full':26,'most':14},'nod':'bodyYaw','lookX':'handLX','happy':'handRX'}}"), FollowFigure().Rig);
            Ok("a file may mix a face, a body and the hands", map.Ok, string.Join(" | ", map.Issues));
            var f = new Follower(map); var s = FollowFigure();
            var body = FollowBodyAt(); FollowReach(body, true, 0.5f, 0); FollowReach(body, false, -0.5f, 0);
            FollowStood(f, s, new Face { Yaw = 0 }, body, 1, "turn");
            var turned = FollowBodyAt(yaw: 20); FollowReach(turned, true, 0.5f, 0); FollowReach(turned, false, -0.5f, 0);
            FollowStood(f, s, new Face { Yaw = 20 }, turned, 2, "turn");
            Ok("the face is followed", f.Following); Ok("and so is the body", f.Watching); Ok("with both hands", f.HandL && f.HandR);
            float face = FollowRead(s, "turn"), left = FollowRead(s, "lookX"), right = FollowRead(s, "happy");
            Ok("the face moves the figure", face > 1, $"{face}"); Ok("the left hand too", left > 0.1f, $"{left}"); Ok("and the right", right < -0.1f, $"{right}");

            // the left hand leaves the picture; the face, the body and the other arm carry on
            var gone = FollowBodyAt(yaw: 20, handL: false); FollowReach(gone, false, -0.5f, 0);
            FollowStood(f, s, new Face { Yaw = 20 }, gone, 2, "turn");
            Ok("the lost hand is let go", !f.HandL); Ok("the other one is not", f.HandR);
            Ok("the face is still followed", f.Following); Ok("and the body", f.Watching);
            Near("the arm that lost its hand goes back to the clips", FollowRead(s, "lookX"), 0, 1e-3f);
            Near("the other arm stays where it was", FollowRead(s, "happy"), right, 0.05f);
            Ok("and the face keeps the figure turned", Math.Abs(FollowRead(s, "turn") - face) < 0.05f, $"{FollowRead(s, "turn")} was {face}");

            // now the face goes but the body stays: a tracker loses the two on their own
            FollowStood(f, s, null, FollowBodyAt(yaw: 20, handL: false), 2, "turn");
            Ok("the face is let go", !f.Following); Ok("while the body is still watched", f.Watching);
            Near("so the head goes back to the clips", FollowRead(s, "turn"), 0, 1e-3f);
            Ok("and the body is still turned", Math.Abs(FollowRead(s, "nod")) > 10, $"{FollowRead(s, "nod")}");

            // and the body goes while the face comes back
            FollowStood(f, s, new Face { Yaw = 20 }, null, 2, "turn");
            Ok("the body is let go", !f.Watching); Ok("with both its hands", !f.HandL && !f.HandR); Ok("and the face is back", f.Following);
            Near("the body goes back to the clips", FollowRead(s, "nod"), 0, 1e-3f);
        }

        // A link that waits on a switch of another source: a face that smiles only counts while an arm is held out. When the hand goes, so does the gate,
        // rather than staying open on what the hand last did.
        static void FollowGateLost()
        {
            var map = FollowMap.Load(FollowJ("{'wooraFollow':1,'mirror':false,'controls':{'lookX':{'from':'handLX','above':0.5,'below':0.3}," +
                "'happy':{'from':'yaw','above':10,'below':5,'with':'lookX'}}}"), FollowFigure().Rig);
            Ok("a gate may be of another source", map.Ok, string.Join(" | ", map.Issues));
            var f = new Follower(map); var s = FollowFigure();
            FollowStood(f, s, new Face(), FollowBodyAt(), 1, "happy");
            var held = FollowBodyAt(); FollowReach(held, true, 0.8f, 0);
            Near("turned with the arm out, it is on", FollowStood(f, s, new Face { Yaw = 20 }, held, 1, "happy"), 1, 1e-3f);
            Near("the hand leaves the picture and the gate shuts", FollowStood(f, s, new Face { Yaw = 20 }, FollowBodyAt(handL: false), 2, "happy"), 0, 1e-3f);
            FollowStood(f, s, new Face { Yaw = 20 }, held, 1, "happy");
            Near("so it does when the whole body goes", FollowStood(f, s, new Face { Yaw = 20 }, null, 2, "happy"), 0, 1e-3f);
        }

        // What a gesture needs beyond one switch: a signal turned round, a time to hold it, a toggle, and more than one gate.
        static void FollowGestures()
        {
            var rig = FollowFigure().Rig;
            FollowMap Map(string controls) { var m = FollowMap.Load(FollowJ("{'wooraFollow':1,'mirror':false,'controls':{" + controls + "}}"), rig); Ok("reads: " + controls, m.Ok, string.Join(" | ", m.Issues)); return m; }
            Body Arm(float ax, float ay, float gripL = 0, bool handL = true) { var b = FollowBodyAt(handL: handL); FollowReach(b, true, ax, ay); b.GripL = gripL; return b; }
            Body Down(float gripL = 0) { var b = FollowBodyAt(); b.GripL = gripL; return b; }

            // a hand raised is a negative handLY, and a switch only goes on as its signal rises: turned round, it rises
            var up = new Follower(Map("'lookX':{'from':'-handLY','above':0.5,'below':0.3},'lookY':'-handLY'")); var s = FollowFigure();
            Near("an arm hanging down reads turned round", FollowStood(up, s, null, Down(), 1, "lookY"), -1, 0.02f);
            Near("and does not switch", FollowRead(s, "lookX"), 0, 1e-3f);
            Near("a hand raised switches", FollowStood(up, s, null, Arm(0, -0.8f), 1, "lookX"), 1, 1e-3f);
            Near("and lowered, it is off again", FollowStood(up, s, null, Down(), 1, "lookX"), 0, 1e-3f);

            // hold: a fist must be held half a second before it counts, and so must an open hand after it
            var hold = new Follower(Map("'happy':{'from':'gripL','above':0.7,'below':0.4,'hold':0.5}")); var h = FollowFigure();
            FollowStood(hold, h, null, Down(), 1, "happy");
            Near("a fist for a moment does nothing", FollowStood(hold, h, null, Down(1), 0.3, "happy"), 0, 1e-3f);
            Near("nor does opening it again", FollowStood(hold, h, null, Down(), 1, "happy"), 0, 1e-3f);
            Near("a fist held does", FollowStood(hold, h, null, Down(1), 0.7, "happy"), 1, 1e-3f);
            Near("a hand opened for a moment changes nothing", FollowStood(hold, h, null, Down(), 0.3, "happy"), 1, 1e-3f);
            Near("opened for good, it goes off", FollowStood(hold, h, null, Down(), 0.7, "happy"), 0, 1e-3f);

            // a toggle changes over each time it goes on, and stays where it was put
            var tog = new Follower(Map("'happy':{'from':'gripL','above':0.7,'below':0.4,'toggle':true}")); var t = FollowFigure();
            FollowStood(tog, t, null, Down(), 1, "happy");
            Near("a fist puts it on", FollowStood(tog, t, null, Down(1), 0.5, "happy"), 1, 1e-3f);
            Near("and it stays on when the hand opens", FollowStood(tog, t, null, Down(), 0.5, "happy"), 1, 1e-3f);
            Near("a second fist puts it off", FollowStood(tog, t, null, Down(1), 0.5, "happy"), 0, 1e-3f);
            FollowStood(tog, t, null, Down(), 0.5, "happy"); FollowStood(tog, t, null, Down(1), 0.5, "happy");
            Near("it stays on while the hand is out of the picture", FollowStood(tog, t, null, Arm(0, 1, 1, handL: false), 2, "happy"), 1, 1e-3f);
            Near("and coming back as a fist is no second press", FollowStood(tog, t, null, Down(1), 1, "happy"), 1, 1e-3f);
            Near("and while the whole body is gone", FollowStood(tog, t, null, null, 2, "happy"), 1, 1e-3f);

            // a toggle behind a gate counts only the presses made while the gate is open
            var gated = new Follower(Map("'lookX':{'from':'handLX','above':0.5,'below':0.3},'happy':{'from':'gripL','above':0.7,'below':0.4,'toggle':true,'with':'lookX'}")); var g = FollowFigure();
            FollowStood(gated, g, null, Down(), 1, "happy");
            Near("a fist with the arm down does not count", FollowStood(gated, g, null, Down(1), 0.5, "happy"), 0, 1e-3f);
            Near("nor does holding it out still closed", FollowStood(gated, g, null, Arm(0.8f, 0, 1), 0.5, "happy"), 0, 1e-3f);
            FollowStood(gated, g, null, Arm(0.8f, 0), 0.5, "happy");
            Near("a fist made with the arm out does", FollowStood(gated, g, null, Arm(0.8f, 0, 1), 0.5, "happy"), 1, 1e-3f);
            Near("and it stays when the arm goes down", FollowStood(gated, g, null, Down(), 1, "happy"), 1, 1e-3f);

            // more than one gate: all must be on. Switches that only open others need not move anything of the rig
            var both = new Follower(Map("'armL':{'from':'handLX','above':0.5,'below':0.3},'armR':{'from':'handRX','above':0.5,'below':0.3},'happy':{'from':'gripL','above':0.7,'below':0.4,'with':['armL','armR']}"));
            var w = FollowFigure(); Body Arms(bool left, bool right) { var b = FollowBodyAt(); if (left) FollowReach(b, true, 0.8f, 0); if (right) FollowReach(b, false, 0.8f, 0); b.GripL = 1; return b; }
            Near("a fist with one arm out is not enough", FollowStood(both, w, null, Arms(true, false), 1, "happy"), 0, 1e-3f);
            Near("nor with the other", FollowStood(both, w, null, Arms(false, true), 1, "happy"), 0, 1e-3f);
            Near("with both out it is on", FollowStood(both, w, null, Arms(true, true), 1, "happy"), 1, 1e-3f);
        }

        // Each finger is a signal of its own, of its own hand, with the mirror in it, so that a V can be told from a fist and from an open hand.
        static void FollowFingers()
        {
            var rig = FollowFigure().Rig;
            Body Hand(params float[] left) { var b = FollowBodyAt(); for (int k = 0; k < Body.Fingers; k++) b.FingersL[k] = left[k]; b.GripL = (left[1] + left[2] + left[3] + left[4]) / 4; return b; }
            var map = FollowMap.Load(FollowJ("{'wooraFollow':1,'mirror':false,'controls':{'lookX':'thumbL','lookY':'indexL','happy':'pinkyL','talk':'middleR'}}"), rig);
            Ok("a follow file may go by each finger", map.Ok, string.Join(" | ", map.Issues));
            var f = new Follower(map); var s = FollowFigure();
            FollowStood(f, s, null, Hand(1, 0, 0.5f, 0, 1), 1, "lookX");
            Near("the thumb", FollowRead(s, "lookX"), 1, 1e-3f); Near("the index finger", FollowRead(s, "lookY"), 0, 1e-3f); Near("the little finger", FollowRead(s, "happy"), 1, 1e-3f);
            Near("and the other hand's are its own", FollowRead(s, "talk"), 0, 1e-3f);
            FollowStood(f, s, null, FollowBodyAt(handL: false), 2, "lookX");
            Near("a finger goes with its hand when it leaves the picture", FollowRead(s, "lookX"), 0, 1e-3f);

            var mir = new Follower(FollowMap.Load(FollowJ("{'wooraFollow':1,'controls':{'lookX':'thumbL','lookY':'thumbR'}}"), rig)); var m = FollowFigure();
            FollowStood(mir, m, null, Hand(1, 0, 0, 0, 0), 1, "lookX");
            Near("mirrored, the person's left thumb is the figure's right", FollowRead(m, "lookY"), 1, 1e-3f); Near("and not its left", FollowRead(m, "lookX"), 0, 1e-3f);

            // a V: the index and the middle finger up and the ring finger down. Turned round, a straight finger rises, so a switch can wait for it
            var v = new Follower(FollowMap.Load(FollowJ("{'wooraFollow':1,'mirror':false,'controls':{'ringIn':{'from':'ringL','above':0.6,'below':0.4},'indexUp':{'from':'-indexL','above':-0.3,'below':-0.5,'with':'ringIn'}," +
                "'happy':{'from':'-middleL','above':-0.3,'below':-0.5,'with':['ringIn','indexUp']}}}"), rig)); var t = FollowFigure();
            Near("an open hand is no V", FollowStood(v, t, null, Hand(0, 0, 0, 0, 0), 1, "happy"), 0, 1e-3f);
            Near("nor is a fist", FollowStood(v, t, null, Hand(1, 1, 1, 1, 1), 1, "happy"), 0, 1e-3f);
            Near("nor a finger pointing", FollowStood(v, t, null, Hand(1, 0, 1, 1, 1), 1, "happy"), 0, 1e-3f);
            Near("a V is", FollowStood(v, t, null, Hand(1, 0, 0, 1, 1), 1, "happy"), 1, 1e-3f);

            // a take written before the fingers were still reads, and has them straight
            var old = Take.Load(FollowJ("{'wooraTake':1,'names':['shoulderLX','gripL','handLSeen'],'frames':[[0,0.6,1,1]]}"));
            Ok("a take without fingers reads", old.Ok, string.Join(" | ", old.Issues)); Ok("and its fingers are straight", old.Frames[0].body.FingersL.All(x => x == 0));
            var b = new Body(); Ok("a finger is set by its name", b.Set("ringR", 0.7f) && Math.Abs(b.FingersR[Body.Ring] - 0.7f) < 1e-6 && Math.Abs(b.Get("ringR") - 0.7f) < 1e-6);
            Ok("and the fingers come last in a take", Body.Names.Skip(Body.Names.Length - 10).SequenceEqual(new[] { "thumbL", "indexL", "middleL", "ringL", "pinkyL", "thumbR", "indexR", "middleR", "ringR", "pinkyR" }));
        }

        // A tracker without depth leaves Z at 0. How far the body is turned is then read from how narrow the shoulders are against the width they stood at, and which way
        // from the head. A little narrower, as from leaning back, is still square.
        static void FollowFlatTurn()
        {
            Body Flat(float yaw = 0, float scale = 1) { var b = FollowBodyAt(yaw: yaw, scale: scale); for (int i = 0; i < Body.Spots; i++) b.Put(i, b.X(i), b.Y(i), 0); return b; }
            float Want(double yaw) => (float)(Math.Acos(Math.Min(1, Math.Cos(yaw * Math.PI / 180) / 0.95)) * 180 / Math.PI);
            var f = new Follower(FollowMap.Load(FollowBodyMap)); var s = FollowFigure();
            Near("square on, no turn", FollowStood(f, s, new Face(), Flat(), 1, "turn"), 0, 0.5f);
            Near("turned with the head, it turns that way", FollowStood(f, s, new Face { Yaw = 20 }, Flat(40), 2, "turn"), Want(40), 1f);
            Near("as far as the shoulders say, and not as far as the head", FollowStood(f, s, new Face { Yaw = 20 }, Flat(60), 2, "turn"), Want(60), 1f);
            Near("back to square", FollowStood(f, s, new Face(), Flat(), 2, "turn"), 0, 0.5f);
            Near("and to the other side with the head", FollowStood(f, s, new Face { Yaw = -20 }, Flat(-40), 2, "turn"), -Want(40), 1f);
            Near("the side is kept while the face is away", FollowStood(f, s, null, Flat(-60), 2, "turn"), -Want(60), 1f);
            FollowStood(f, s, new Face(), Flat(), 2, "turn");
            Near("leaning back a little turns nothing", FollowStood(f, s, new Face(), Flat(scale: 0.97f), 2, "turn"), 0, 0.5f);
            Near("and a turn the head does not show waits for it", FollowStood(f, s, new Face { Yaw = 2 }, Flat(40), 2, "turn"), 0, 0.5f);
            Ok("which Want gives a little less of than it is, near square", Want(40) < 40 && Want(40) > 35, $"{Want(40)}");
        }

        // What a host is told: each link that picks, when it lands on another value, and nothing in between.
        static void FollowPicks()
        {
            var rig = FollowFigure().Rig; var said = new List<string>();
            Follower Told(string controls) { var m = FollowMap.Load(FollowJ("{'wooraFollow':1,'mirror':false,'controls':{" + controls + "}}"), rig); Ok("reads: " + controls, m.Ok, string.Join(" | ", m.Issues)); var o = new Follower(m); o.Picked += (n, v) => said.Add(n + "=" + v); return o; }
            string Heard() { var a = string.Join(" ", said); said.Clear(); return a; }
            Body Down(float gripL = 0, bool handL = true) { var b = FollowBodyAt(handL: handL); b.GripL = gripL; return b; }
            Body Out(float gripL = 0) { var b = FollowBodyAt(); FollowReach(b, true, 0.8f, 0); b.GripL = gripL; return b; }

            var f = Told("'happy':{'from':'gripL','above':0.7,'below':0.4},'lookX':{'from':'handLX','full':1,'most':1}"); var s = FollowFigure();
            FollowStood(f, s, null, Down(), 1, "happy"); Ok("nothing at rest", Heard() == "", string.Join(" ", said));
            FollowStood(f, s, null, Down(1), 1, "happy"); Ok("a switch going on is told once", Heard() == "happy=1", string.Join(" ", said));
            FollowStood(f, s, null, Out(1), 1, "happy"); Ok("a link that moves is never told", Heard() == "");
            FollowStood(f, s, null, Down(0), 1, "happy"); Ok("and going off", Heard() == "happy=0");
            FollowStood(f, s, null, Down(1), 1, "happy"); Heard(); FollowStood(f, s, null, Down(1, handL: false), 2, "happy");
            Ok("a hand that leaves takes its switch back to 0, and says so", Heard() == "happy=0");

            var tog = Told("'gate':{'from':'handLX','above':0.5,'below':0.3},'happy':{'from':'gripL','above':0.7,'below':0.4,'hold':0.3,'toggle':true,'with':'gate'}"); var t = FollowFigure();
            FollowStood(tog, t, null, Down(), 1, "happy"); FollowStood(tog, t, null, Out(), 1, "happy");
            Ok("a switch that only opens others is told too", Heard() == "gate=1");
            FollowStood(tog, t, null, Out(1), 0.2, "happy"); Ok("not before its hold", Heard() == "");
            FollowStood(tog, t, null, Out(1), 0.5, "happy"); Ok("a toggle when it changes over", Heard() == "happy=1");
            FollowStood(tog, t, null, Out(), 1, "happy"); Ok("and not when the hand opens", Heard() == "");
            FollowStood(tog, t, null, Down(), 1, "happy"); Ok("the gate going off is told, and the toggle keeps where it is", Heard() == "gate=0");
            FollowStood(tog, t, null, Out(), 1, "happy"); FollowStood(tog, t, null, Out(1), 1, "happy"); Ok("a second press puts it off", Heard() == "gate=1 happy=0");

            var steps = Told("'turn':{'from':'yaw','steps':[-60,-25,25,60],'slack':5}"); var w = FollowFigure();
            FollowStood(steps, w, new Face(), null, 1, "turn"); FollowStood(steps, w, new Face { Yaw = 40 }, null, 1, "turn"); FollowStood(steps, w, new Face { Yaw = 70 }, null, 1, "turn");
            Ok("steps say each band they land on", Heard() == "turn=1 turn=2", string.Join(" ", said));
            FollowStood(steps, w, new Face { Yaw = -40 }, null, 1, "turn");
            Ok("also below the band of 0", said.LastOrDefault() == "turn=-1", string.Join(" ", said)); said.Clear();

            // told when the figure is set, so a host may act on it at once; and Release says nothing
            var again = Told("'happy':{'from':'gripL','above':0.7,'below':0.4}"); var a = FollowFigure(); float seen = -1;
            again.Picked += (n, v) => { seen = again.Given(0); again.Step(a, 0); };
            FollowStood(again, a, null, Down(), 1, "happy"); FollowStood(again, a, null, Down(1), 1, "happy");
            Ok("it is told once the link gives it", seen == 1 && Heard() == "happy=1", $"{seen}");
            again.Release(a); Ok("Release says nothing", Heard() == "");
        }

        // A take says who was there in each frame, since a tracker loses a face and a body on their own.
        static void FollowBodyTake()
        {
            var t = Take.Load(FollowJ("{'wooraTake':1,'names':['yaw','faceSeen','bodySeen','shoulderLX','shoulderLY','shoulderRX','shoulderRY','handLSeen']," +
                "'frames':[[0,10,1,1,0.6,0.4,0.4,0.4,1],[0.033,0,0,1,0.6,0.4,0.4,0.4,1],[0.066,10,1,0,0,0,0,0,0],[0.1]]}"));
            Ok("a take may hold a body", t.Ok, string.Join(" | ", t.Issues));
            Ok("both at once", t.Frames[0].face.Seen && t.Frames[0].body.Seen);
            Ok("a body while the face is gone", !t.Frames[1].face.Seen && t.Frames[1].body.Seen);
            Ok("a face while the body is gone", t.Frames[2].face.Seen && !t.Frames[2].body.Seen);
            Ok("and a time alone is neither", !t.Frames[3].face.Seen && !t.Frames[3].body.Seen);
            Near("the body's numbers are kept", t.Frames[0].body.X(Body.ShoulderL), 0.6f, 1e-5f);
            Ok("and which hands were in the picture", t.Frames[0].body.HandL && !t.Frames[2].body.HandL);
            var old = Take.Load(FollowJ("{'wooraTake':1,'names':['yaw'],'frames':[[0,10],[0.033]]}"));
            Ok("a take from before, with no body in it, still reads", old.Ok && old.Frames[0].face.Seen && !old.Frames[0].body.Seen, string.Join(" | ", old.Issues));
            var limbs = Take.Load(FollowJ("{'wooraTake':1,'names':['shoulderLX','shoulderRX','gripL'],'frames':[[0,0.6,0.4,1],[0.033]]}"));
            Ok("and one with no face in it has no face in its frames", limbs.Ok && !limbs.Frames[0].face.Seen && limbs.Frames[0].body.Seen, string.Join(" | ", limbs.Issues));

            // what is written while somebody is tracked reads back the same, body and all
            var w = new Take.Writer(); var b = FollowBodyAt(yaw: 15); b.GripR = 0.5f;
            w.Add(new Face { Yaw = 12 }, b, 0); w.Add(null, b, 1f / 30); w.Add(new Face { Yaw = 12 }, null, 1f / 30); w.Add(null, null, 1f / 30);
            var back = Take.Load(w.ToString());
            Ok("a written take reads back", back.Ok, string.Join(" | ", back.Issues));
            Ok("with the body where the face was missing", !back.Frames[1].face.Seen && back.Frames[1].body.Seen);
            Ok("and the face where the body was", back.Frames[2].face.Seen && !back.Frames[2].body.Seen);
            Near("every shoulder to the fourth decimal", back.Frames[0].body.X(Body.ShoulderR), b.X(Body.ShoulderR), 1e-4f);
            Near("the depth too", back.Frames[0].body.Z(Body.ShoulderL), b.Z(Body.ShoulderL), 1e-4f);
            Near("and the grip", back.Frames[0].body.GripR, 0.5f, 1e-4f);
            Ok("a frame with nobody in it stays a time alone", !back.Frames[3].face.Seen && !back.Frames[3].body.Seen);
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

            // The game may put on another option itself, as from a key for an outfit. A link puts on its own only when what it picks changes, so that
            // one call of the game's stays, and a link that was never on leaves the group as it found it.
            var h = new Follower(two); var u = Make(FollowViewRig);
            u.Wear("view", "side"); for (int i = 0; i < 30; i++) FollowPicture(h, u, null, 1f / 30);
            Ok("with nobody there, the game's own choice stays", u.Worn("view") == "side", u.Worn("view"));
            for (int i = 0; i < 30; i++) FollowPicture(h, u, new Face(), 1f / 30);
            Ok("once it follows, the link's pick goes on", u.Worn("view") == "front", u.Worn("view"));
            u.Wear("view", "side"); for (int i = 0; i < 30; i++) FollowPicture(h, u, new Face(), 1f / 30);
            Ok("and the game may change it again while the pick holds still", u.Worn("view") == "side", u.Worn("view"));
            for (int i = 0; i < 30; i++) FollowPicture(h, u, new Face { Yaw = 45 }, 1f / 30);
            Ok("until the pick changes", u.Worn("view") == "side", u.Worn("view"));
            for (int i = 0; i < 30; i++) FollowPicture(h, u, new Face(), 1f / 30);
            Ok("and back", u.Worn("view") == "front", u.Worn("view"));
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
            Bad("hold on a link that moves", FollowJ("{'wooraFollow':1,'controls':{'turn':{'from':'yaw','full':26,'most':12,'hold':0.5}}}"), "only a link that picks can hold", "nothing to wait for");
            Bad("a toggle that is no switch", FollowJ("{'wooraFollow':1,'controls':{'turn':{'from':'yaw','steps':[20],'toggle':true}}}"), "only a switch can toggle", "above");
            Bad("two switches that wait on each other", FollowJ("{'wooraFollow':1,'controls':{'happy':{'from':'gripL','above':0.5,'with':'purse'},'purse':{'from':'gripR','above':0.5,'with':'happy'}}}"), "waits on itself", "could ever go on");
            Bad("a list of no switches", FollowJ("{'wooraFollow':1,'controls':{'happy':{'from':'gripL','above':0.5,'with':[]}}}"), "names no switch", "must all be on");
            Bad("one of the list is no switch", FollowJ("{'wooraFollow':1,'controls':{'happy':{'from':'gripL','above':0.5,'with':['turn']},'turn':'yaw'}}"), "\"turn\" is no switch", null);
            Bad("a signal turned round that does not exist", FollowJ("{'wooraFollow':1,'controls':{'turn':'-yew'}}"), "no signal named \"yew\"", "yaw");
            var told = FollowMap.Load(FollowJ("{'wooraFollow':1,'controls':{'armL':{'from':'handLX','above':0.5},'sceneB':{'from':'yaw','steps':[30]},'tun':{'from':'yaw','above':20}}}"), FollowFigure().Rig);
            string Of(string name) => string.Join(" | ", told.Issues.Where(i => i.Message.Contains("\"" + name + "\"")).Select(i => i.Level + ": " + i.Message + " / " + i.Hint));
            Ok("a switch named nowhere in the rig that opens nothing is only told, and that is a warning", told.Ok && Of("armL").StartsWith("warning:") && Of("armL").Contains("only told to the host"), Of("armL"));
            Ok("so are steps", Of("sceneB").StartsWith("warning:") && Of("sceneB").Contains("as a gesture for OBS"), Of("sceneB"));
            Ok("one that looks misspelled says what it may have meant", Of("tun").StartsWith("warning:") && Of("tun").Contains("turn"), Of("tun"));
            Bad("a link that moves, named nowhere in the rig", FollowJ("{'wooraFollow':1,'controls':{'blink':{'from':'lidL','range':[0,1],'to':[0,1]}}}"), "no control or channel named \"blink\"", null, FollowFigure().Rig);
            Bad("a ramp that begins below 0 while reading either way", FollowJ("{'wooraFollow':1,'controls':{'turn':{'from':'yaw','range':[-30,30],'to':[-1,1],'either':true}}}"), "-30 is below 0", "ever reached");
            Bad("a threshold below 0 while reading either way", FollowJ("{'wooraFollow':1,'controls':{'turn':{'from':'yaw','above':-5,'either':true}}}"), "-5 is below 0", "ever reached");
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
