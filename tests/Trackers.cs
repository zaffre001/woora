// VMC tracker and OSC parser: packets are built by hand here, and the decoder and sockets are checked against known answers.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Woora.Vtuber;

namespace Woora.Tests
{
    // The rig has its own Woora.Face; here Face is the tracker's one.
    using Face = Woora.Vtuber.Face;

    /// <summary>Writes OSC bytes by hand: big endian, strings and blobs padded to 4.</summary>
    static class OscBuild
    {
        public static byte[] Cat(IEnumerable<byte[]> parts) => parts.SelectMany(p => p).ToArray();
        public static byte[] Pad(byte[] b) { var r = new byte[(b.Length + 3) & ~3]; Array.Copy(b, r, b.Length); return r; }
        public static byte[] Str(string s) => Pad(Encoding.ASCII.GetBytes(s + "\0"));
        public static byte[] Be(uint v) => new[] { (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v };
        public static byte[] Int(int v) => Be((uint)v);
        public static byte[] Float(float f) => Be((uint)BitConverter.SingleToInt32Bits(f));
        public static byte[] Long(long v) => Cat(new[] { Be((uint)(v >> 32)), Be((uint)v) });
        public static byte[] Double(double d) => Long(BitConverter.DoubleToInt64Bits(d));
        public static byte[] Blob(byte[] data) => Cat(new[] { Int(data.Length), Pad(data) });

        /// <summary>One letter per argument: T F N I [ ] take no value; the others take one: int (i c), float (f), double (d), long (h), string (s), byte[] (b, r, m, t raw).</summary>
        public static byte[] Msg(string addr, string tags, params object[] values)
        {
            var parts = new List<byte[]> { Str(addr), Str("," + tags) };
            int k = 0;
            foreach (char t in tags)
            {
                if ("TFNI[]".IndexOf(t) >= 0) continue;
                object v = values[k++];
                parts.Add(v switch
                {
                    int i => Int(i), float f => Float(f), double d => Long(BitConverter.DoubleToInt64Bits(d)), long l => Long(l),
                    string s => Str(s), byte[] raw => t == 'b' ? Blob(raw) : raw,
                    _ => throw new ArgumentException("bad test value")
                });
            }
            return Cat(parts);
        }

        /// <summary>A bundle: "#bundle" and a zero time tag, then each element with its size.</summary>
        public static byte[] Bundle(params byte[][] elements)
        {
            var parts = new List<byte[]> { Encoding.ASCII.GetBytes("#bundle\0"), new byte[8] };
            foreach (var e in elements) { parts.Add(Int(e.Length)); parts.Add(e); }
            return Cat(parts);
        }
    }

    /// <summary>Records what a decoder would see, copied out of the reused message object.</summary>
    sealed class OscProbe : IOscSink
    {
        public readonly List<string> Addr = new List<string>();
        public readonly List<OscArg[]> Args = new List<OscArg[]>();
        public void Message(OscMessage m)
        {
            Addr.Add(Encoding.ASCII.GetString(m.Buf, m.Addr, m.AddrLen));
            Args.Add(m.Args.Take(m.Count).ToArray());
        }
    }

    static partial class Tests
    {
        static byte[] VBlend(string name, float v) => OscBuild.Msg("/VMC/Ext/Blend/Val", "sf", name, v);
        static readonly byte[] ApplyMsg = OscBuild.Msg("/VMC/Ext/Blend/Apply", "");
        /// <summary>A rotation of deg about one axis: 'x', 'y' or 'z', as a unit quaternion.</summary>
        static float[] Turn(char axis, double deg)
        {
            double h = deg * Math.PI / 360, s = Math.Sin(h);
            return new[] { (float)(axis == 'x' ? s : 0), (float)(axis == 'y' ? s : 0), (float)(axis == 'z' ? s : 0), (float)Math.Cos(h) };
        }
        static float[] Mul(float[] a, float[] b) => new[]
        {
            a[3] * b[0] + a[0] * b[3] + a[1] * b[2] - a[2] * b[1], a[3] * b[1] - a[0] * b[2] + a[1] * b[3] + a[2] * b[0],
            a[3] * b[2] + a[0] * b[1] - a[1] * b[0] + a[2] * b[3], a[3] * b[3] - a[0] * b[0] - a[1] * b[1] - a[2] * b[2]
        };
        static byte[] HeadTurn(string bone, float[] q) => OscBuild.Msg("/VMC/Ext/Bone/Pos", "sfffffff", bone, 0f, 0f, 0f, q[0], q[1], q[2], q[3]);
        static byte[] BoneAt(string bone, float x, float y, float z, float[] q) => OscBuild.Msg("/VMC/Ext/Bone/Pos", "sfffffff", bone, x, y, z, q[0], q[1], q[2], q[3]);
        static readonly float[] Still = { 0f, 0f, 0f, 1f };
        // A model in a T pose, as VMC sends it: each bone where it sits from its parent and how it is turned. In Unity's frame the character looks along +z, so its own right arm lies along +x.
        static void Skeleton(VmcDecoder d, float[] chest, bool upperChest = true)
        {
            void B(string n, float x, float y, float z, float[] q) => Feed(d, BoneAt(n, x, y, z, q));
            B("Hips", 0, 0, 0, Still); B("Spine", 0, 0.1f, 0, Still); B("Chest", 0, 0.15f, 0, chest); if (upperChest) B("UpperChest", 0, 0.15f, 0, Still);
            B("LeftShoulder", -0.05f, 0.1f, 0, Still); B("LeftUpperArm", -0.1f, 0, 0, Still); B("LeftLowerArm", -0.25f, 0, 0, Still); B("LeftHand", -0.25f, 0, 0, Still);
            B("RightShoulder", 0.05f, 0.1f, 0, Still); B("RightUpperArm", 0.1f, 0, 0, Still); B("RightLowerArm", 0.25f, 0, 0, Still); B("RightHand", 0.25f, 0, 0, Still);
        }
        static void Feed(VmcDecoder d, byte[] p) => d.Read(p, p.Length);
        static float Shape(Face f, string name) => f.Get(name);
        static bool Throws(Action a) { try { a(); return false; } catch (Exception) { return true; } }

        /// <summary>VMC also carries the body: the arms come out of the bone chain, and what it says about which way the person is turned must agree with what the head says.</summary>
        static void VmcBody()
        {
            var d = new VmcDecoder(); var body = new Body(); Skeleton(d, Still);
            Ok("a body comes out of the bones", d.Take(null, body) && body.Seen);
            Ok("with both hands", body.HandL && body.HandR);
            Ok("the person's left shoulder is on the right of the picture", body.X(Body.ShoulderL) > body.X(Body.ShoulderR), $"{body.X(Body.ShoulderL)} and {body.X(Body.ShoulderR)}");
            Near("the shoulders are level", body.Y(Body.ShoulderL), body.Y(Body.ShoulderR), 1e-5f);
            Near("square on, neither shoulder is nearer", body.Z(Body.ShoulderL) - body.Z(Body.ShoulderR), 0, 1e-5f);
            Ok("the wrist lies beyond the elbow, and that beyond the shoulder", body.X(Body.WristL) > body.X(Body.ElbowL) && body.X(Body.ElbowL) > body.X(Body.ShoulderL));
            Near("an arm reaches as far each way", body.Arm(true), body.Arm(false), 1e-5f);
            Near("and is as long as the bones that make it", body.Arm(true), 0.5f, 1e-5f);

            // the chest turned about y carries the whole shoulder line with it
            d = new VmcDecoder(); body = new Body(); Skeleton(d, Turn('y', 30)); d.Take(null, body);
            Ok("turned, the shoulders are no longer the same distance away", Math.Abs(body.Z(Body.ShoulderL) - body.Z(Body.ShoulderR)) > 0.1f, $"{body.Z(Body.ShoulderL)} and {body.Z(Body.ShoulderR)}");
            Ok("and they are nearer each other across the picture", body.X(Body.ShoulderL) - body.X(Body.ShoulderR) < 0.3f);

            // the head and the body must say the same thing about which way the person is turned, or the figure tears in two
            var map = FollowMap.Load(FollowJ("{'wooraFollow':1,'mirror':false,'controls':{'turn':'yaw','nod':'bodyYaw'}}"), FollowFigure().Rig);
            Ok("a file may read the head and the body at once", map.Ok, string.Join(" | ", map.Issues));
            var square = new VmcDecoder(); var f0 = new Face(); var b0 = new Body(); Skeleton(square, Still); Feed(square, HeadTurn("Head", Still)); square.Take(f0, b0);
            var round = new VmcDecoder(); var f1 = new Face(); var b1 = new Body(); Skeleton(round, Turn('y', 30)); Feed(round, HeadTurn("Head", Turn('y', 30))); round.Take(f1, b1);
            var follower = new Follower(map); var s = FollowFigure();
            FollowStood(follower, s, f0, b0, 1, "turn"); FollowStood(follower, s, f1, b1, 2, "turn");
            float head = FollowRead(s, "turn"), trunk = FollowRead(s, "nod");
            Near("the head reads the turn about y", head, -30, 1f);
            Near("and the body reads the same turn", trunk, -30, 2f);
            Ok("so the two never pull opposite ways", head * trunk > 0, $"head {head}, body {trunk}");

            // which way a hand points in the picture: in a T pose each hand points out to its own side, and the chest carries the hands round with it
            d = new VmcDecoder(); body = new Body(); Skeleton(d, Still); d.Take(null, body);
            Near("in a T pose the left hand points to the right of the picture", body.WristLRot, 90, 0.01f);
            Near("and the right hand to the left", body.WristRRot, -90, 0.01f);
            d = new VmcDecoder(); body = new Body(); Skeleton(d, Still); Feed(d, HeadTurn("LeftHand", Turn('z', 30))); d.Take(null, body);
            Ok("a hand turned about itself points elsewhere", Math.Abs(body.WristLRot - 90) > 20, $"{body.WristLRot}");

            // fingers: four of them bent a right angle is a fist, and the thumb is not asked
            d = new VmcDecoder(); body = new Body(); Skeleton(d, Still);
            foreach (var n in new[] { "LeftIndexIntermediate", "LeftMiddleIntermediate", "LeftRingIntermediate", "LeftLittleIntermediate" }) Feed(d, HeadTurn(n, Turn('x', 90)));
            d.Take(null, body);
            Near("four fingers at a right angle is a fist", body.GripL, 1, 0.02f);
            Near("and the other hand stays open", body.GripR, 0, 1e-6f);
            d = new VmcDecoder(); body = new Body(); Skeleton(d, Still);
            Feed(d, HeadTurn("LeftIndexIntermediate", Turn('x', 45)));
            foreach (var n in new[] { "LeftMiddleIntermediate", "LeftRingIntermediate", "LeftLittleIntermediate" }) Feed(d, HeadTurn(n, Still));
            d.Take(null, body);
            Near("one of four half bent is an eighth of a fist", body.GripL, 0.125f, 0.02f);
            // a tracker that sends one finger alone lets it speak for the hand, rather than counting the three it never sent as open
            d = new VmcDecoder(); body = new Body(); Skeleton(d, Still); Feed(d, HeadTurn("LeftIndexIntermediate", Turn('x', 45))); d.Take(null, body);
            Near("one finger alone speaks for the hand", body.GripL, 0.5f, 0.02f);
            Near("and is that finger's own", body.FingersL[Body.Index], 0.5f, 0.02f); Near("while the others it never sent are straight", body.FingersL[Body.Middle], 0, 1e-6f);

            // each finger on its own: a V of index and middle up, the rest curled, and the thumb across the palm over its two joints
            d = new VmcDecoder(); body = new Body(); Skeleton(d, Still);
            foreach (var n in new[] { "LeftIndexIntermediate", "LeftMiddleIntermediate" }) Feed(d, HeadTurn(n, Still));
            foreach (var n in new[] { "LeftRingIntermediate", "LeftLittleIntermediate" }) Feed(d, HeadTurn(n, Turn('x', 90)));
            Feed(d, HeadTurn("LeftThumbIntermediate", Turn('z', 50))); Feed(d, HeadTurn("LeftThumbDistal", Turn('z', 70))); d.Take(null, body);
            Near("a V: the index is straight", body.FingersL[Body.Index], 0, 0.01f); Near("and the middle finger", body.FingersL[Body.Middle], 0, 0.01f);
            Near("the ring finger is curled", body.FingersL[Body.Ring], 1, 0.02f); Near("and the little one", body.FingersL[Body.Pinky], 1, 0.02f);
            Near("the thumb is read over both its joints", body.FingersL[Body.Thumb], 1, 0.02f);
            Near("the grip is still the four fingers, half curled", body.GripL, 0.5f, 0.02f);
            Ok("and the other hand is straight", body.FingersR.All(x => x == 0));
            d = new VmcDecoder(); body = new Body(); Skeleton(d, Still); Feed(d, HeadTurn("RightThumbDistal", Turn('z', 60))); d.Take(null, body);
            Near("half of a thumb folded is half of it", body.FingersR[Body.Thumb], 0.5f, 0.02f);

            // a tracker that leaves bones out still gives an arm: without UpperChest the shoulder hangs off the chest
            d = new VmcDecoder(); body = new Body(); Skeleton(d, Still, upperChest: false); d.Take(null, body);
            Ok("an arm without UpperChest", body.X(Body.WristL) > body.X(Body.ShoulderL) && body.Arm(true) > 0.4f, $"{body.Arm(true)}");
            Near("and the shoulders are still level", body.Y(Body.ShoulderL), body.Y(Body.ShoulderR), 1e-5f);

            // a face alone is no body, and the OK message takes the body away with the face
            d = new VmcDecoder(); var only = new Face(); body = new Body(); Feed(d, HeadTurn("Head", Turn('y', 10)));
            d.Take(only, body); Ok("a head alone is no body", only.Seen && !body.Seen);
            d = new VmcDecoder(); body = new Body(); Skeleton(d, Still); d.Take(null, body);
            Feed(d, OscBuild.Msg("/VMC/Ext/OK", "i", 0)); d.Take(null, body); Ok("loaded 0 takes the body away too", !body.Seen);
        }

        static partial void TrackerTests()
        {
            VmcBody();
            // parser: every argument type is read with the right size, so the message after it still lands on its own bytes
            var probe = new Osc(); var pr = new OscProbe();
            var all = OscBuild.Msg("/t/types", "ifsbTFNIhdtcrm[if]", 7, 1.5f, "hello", new byte[] { 1, 2, 3 }, 1L << 40, 0.25, new byte[8], 65, new byte[4], new byte[4], 3, 4.5f);
            var typed = OscBuild.Bundle(all, OscBuild.Msg("/t/after", "i", 42));
            probe.Read(typed, typed.Length, pr);
            Ok("types: two messages", pr.Addr.Count == 2 && pr.Addr[0] == "/t/types" && pr.Addr[1] == "/t/after", string.Join(",", pr.Addr));
            var a = pr.Args[0];
            Ok("types: 16 arguments, the array markers not counted", a.Length == 16, $"{a.Length}");
            Near("types: int", (float)a[0].Num, 7, 0); Near("types: float", (float)a[1].Num, 1.5f, 0); Ok("types: string tag", a[2].Tag == 's' && a[2].Len == 5);
            Ok("types: blob length", a[3].Tag == 'b' && a[3].Len == 3); Near("types: T is 1", (float)a[4].Num, 1, 0); Near("types: F is 0", (float)a[5].Num, 0, 0);
            Near("types: h", (float)(a[8].Num / (1L << 40)), 1, 0); Near("types: d", (float)a[9].Num, 0.25f, 0); Near("types: c", (float)a[11].Num, 65, 0);
            Ok("types: after the arrays and r m", pr.Args[1].Length == 1 && pr.Args[1][0].Num == 42, "the message after the odd arguments is misread");

            // bundles: nested up to Osc.MaxDepth, deeper ones are dropped
            var nest = OscBuild.Msg("/n", "i", 1);
            for (int d = 1; d <= Osc.MaxDepth; d++) nest = OscBuild.Bundle(nest);
            pr = new OscProbe(); probe.Read(nest, nest.Length, pr); Ok("bundles: MaxDepth nested is read", pr.Addr.Count == 1);
            var deep = OscBuild.Msg("/n", "i", 1);
            for (int d = 0; d <= Osc.MaxDepth; d++) deep = OscBuild.Bundle(deep);
            pr = new OscProbe(); probe.Read(deep, deep.Length, pr); Ok("bundles: one level too deep is dropped", pr.Addr.Count == 0);

            // broken lengths and types: nothing is read, nothing throws
            var m = OscBuild.Msg("/x", "i", 1);
            var badCases = new Dictionary<string, byte[]>
            {
                ["string with no end"] = OscBuild.Cat(new[] { OscBuild.Str("/x"), OscBuild.Str(",s"), Encoding.ASCII.GetBytes("abcd") }),
                ["blob size -1"] = OscBuild.Cat(new[] { OscBuild.Str("/x"), OscBuild.Str(",b"), OscBuild.Int(-1) }),
                ["blob size too long"] = OscBuild.Cat(new[] { OscBuild.Str("/x"), OscBuild.Str(",b"), OscBuild.Int(1000000), new byte[8] }),
                ["blob size int.MinValue"] = OscBuild.Cat(new[] { OscBuild.Str("/x"), OscBuild.Str(",b"), OscBuild.Int(int.MinValue) }),
                ["int cut short"] = OscBuild.Cat(new[] { OscBuild.Str("/x"), OscBuild.Str(",ii"), OscBuild.Int(1) }),
                ["unknown tag"] = OscBuild.Msg("/x", "iZi", 1, 2, 3),
                ["too many arguments"] = OscBuild.Msg("/x", new string('i', 17), Enumerable.Repeat<object>(1, 17).ToArray()),
                ["address without slash"] = Encoding.ASCII.GetBytes("xyz\0"),
                ["address without end"] = Encoding.ASCII.GetBytes("/abc"),
                ["bundle header cut short"] = Encoding.ASCII.GetBytes("#bundle\0abc"),
                ["bundle size -4"] = OscBuild.Cat(new[] { Encoding.ASCII.GetBytes("#bundle\0"), new byte[8], OscBuild.Int(-4), m }),
                ["bundle size too long"] = OscBuild.Cat(new[] { Encoding.ASCII.GetBytes("#bundle\0"), new byte[8], OscBuild.Int(int.MaxValue), m }),
                ["bundle size cut short"] = OscBuild.Cat(new[] { Encoding.ASCII.GetBytes("#bundle\0"), new byte[8], OscBuild.Int(3), Encoding.ASCII.GetBytes("/xy"), m }),
            };
            foreach (var kv in badCases) { pr = new OscProbe(); bool threw = Throws(() => probe.Read(kv.Value, kv.Value.Length, pr)); Ok("broken: " + kv.Key, !threw && pr.Addr.Count == 0, $"{pr.Addr.Count} read"); }
            // a length larger than the buffer is clamped, and an empty packet does nothing
            pr = new OscProbe(); probe.Read(m, 1000000, pr); Ok("length beyond the buffer is clamped", pr.Addr.Count == 1);
            pr = new OscProbe(); probe.Read(m, 0, pr); Ok("empty packet", pr.Addr.Count == 0);
            pr = new OscProbe(); probe.Read(m, -5, pr); Ok("negative length", pr.Addr.Count == 0);

            // every cut of a long packet: no throw, and the whole packet reads
            var long1 = OscBuild.Bundle(all, OscBuild.Bundle(VBlend("jawOpen", 0.5f), ApplyMsg), OscBuild.Msg("/x", "b", new byte[37]));
            int cutThrows = 0;
            for (int len = 0; len <= long1.Length; len++) { var cut = new OscProbe(); if (Throws(() => probe.Read(long1, len, cut))) cutThrows++; }
            Ok("every truncation length is safe", cutThrows == 0, $"{cutThrows} threw");
            pr = new OscProbe(); probe.Read(long1, long1.Length, pr); Ok("the whole packet reads", pr.Addr.Count == 4, $"{pr.Addr.Count} messages");

            // random and damaged packets, fixed seed: none may throw
            var rnd = new Random(20240601);
            var valid = new[] { long1, OscBuild.Bundle(VBlend("A", 1), ApplyMsg), OscBuild.Msg("/VMC/Ext/Bone/Pos", "sfffffff", "Head", 0f, 0f, 0f, 0f, 0f, 0f, 1f) };
            int thrown = 0; string firstBad = "";
            for (int i = 0; i < 4000; i++)
            {
                byte[] p;
                if (i % 2 == 0) { p = new byte[rnd.Next(0, 300)]; rnd.NextBytes(p); }
                else
                {
                    p = (byte[])valid[rnd.Next(valid.Length)].Clone();
                    int damage = rnd.Next(1, 12);
                    for (int d = 0; d < damage && p.Length > 0; d++) p[rnd.Next(p.Length)] = (byte)(rnd.Next(4) == 0 ? 0xFF : rnd.Next(256));
                    if (rnd.Next(3) == 0) Array.Resize(ref p, rnd.Next(p.Length + 1));
                }
                var dec = new VmcDecoder();
                if (Throws(() => Feed(dec, p)) && thrown++ == 0) firstBad = BitConverter.ToString(p, 0, Math.Min(p.Length, 40));
            }
            Ok("4000 random and damaged packets do not throw", thrown == 0, $"{thrown} threw; first {firstBad}");

            // VMC: a shape by its ARKit name, any capitals
            var dv = new VmcDecoder(); var face = new Face();
            Feed(dv, VBlend("JAWOPEN", 0.4f)); Feed(dv, VBlend("eyeBlinkLeft", 2f)); Feed(dv, ApplyMsg);
            Ok("Apply returns true", dv.Take(face));
            Near("ARKit name, any capitals", Shape(face, "jawOpen"), 0.4f, 1e-6f); Near("value is clamped to 1", Shape(face, "eyeBlinkLeft"), 1, 0);
            Ok("a value stays until it changes", dv.Take(face) == false && Math.Abs(Shape(face, "jawOpen") - 0.4f) < 1e-6f);

            // VRM names when no ARKit names come: the eyes, the mouth shapes, the smile
            dv = new VmcDecoder(); face = new Face();
            Feed(dv, VBlend("Blink_L", 1f)); Feed(dv, VBlend("Blink_R", 0.5f)); Feed(dv, VBlend("A", 0.8f)); Feed(dv, VBlend("I", 1f)); Feed(dv, VBlend("U", 0f)); Feed(dv, VBlend("Joy", 0.6f)); Feed(dv, ApplyMsg);
            Ok("VRM: set returned", dv.Take(face));
            Near("VRM Blink_L", Shape(face, "eyeBlinkLeft"), 1, 1e-6f); Near("VRM Blink_R", Shape(face, "eyeBlinkRight"), 0.5f, 1e-6f);
            Near("VRM A opens the jaw, a zero U does not close it", Shape(face, "jawOpen"), 0.8f, 1e-6f);
            Near("VRM I stretches the mouth", Shape(face, "mouthStretchLeft"), 1, 1e-6f); Near("VRM I stretches the right too", Shape(face, "mouthStretchRight"), 1, 1e-6f);
            Near("VRM U puckers", Shape(face, "mouthPucker"), 0, 1e-6f); Near("VRM Joy smiles left", Shape(face, "mouthSmileLeft"), 0.6f, 1e-6f); Near("VRM Joy smiles right", Shape(face, "mouthSmileRight"), 0.6f, 1e-6f);
            dv = new VmcDecoder(); face = new Face(); Feed(dv, VBlend("Blink", 1f)); Feed(dv, ApplyMsg); dv.Take(face);
            Near("VRM Blink closes both", Shape(face, "eyeBlinkRight"), 1, 1e-6f);
            dv = new VmcDecoder(); face = new Face(); Feed(dv, VBlend("Fun", 0.9f)); Feed(dv, VBlend("ee", 1f)); Feed(dv, VBlend("oh", 1f)); Feed(dv, ApplyMsg); dv.Take(face);
            Near("VRM ee and oh both share the jaw: the largest, 0.25", Shape(face, "jawOpen"), 0.25f, 1e-6f);

            // rotations: one turn about each axis, with its sign (yaw = -rotation about y, pitch = about x, roll = about z)
            foreach (var axis in new[] { 'x', 'y', 'z' })
                foreach (double deg in new[] { 30, -20, 75 })
                {
                    dv = new VmcDecoder(); face = new Face(); Feed(dv, HeadTurn("Head", Turn(axis, deg))); dv.Take(face);
                    double want = axis == 'y' ? -deg : deg; // yaw is minus the turn about y; pitch and roll are the turns about x and z
                    float gotAngle = axis == 'x' ? face.Pitch : axis == 'y' ? face.Yaw : face.Roll;
                    Near($"one turn about {axis} {deg}", gotAngle, (float)want, 0.01f);
                    float others = Math.Abs(face.Yaw) + Math.Abs(face.Pitch) + Math.Abs(face.Roll) - Math.Abs(gotAngle);
                    Near($"only {axis} moves for a turn about {axis}", others, 0, 0.01f);
                }
            // a turn about y to the right of the picture is positive yaw: a quarter turn of the model's +z is a 90 turn and negative rotation about y
            dv = new VmcDecoder(); face = new Face(); Feed(dv, HeadTurn("Head", Turn('y', 90))); dv.Take(face); Near("yaw 90 when the rotation about y is +90", face.Yaw, -90, 0.01f);
            // a turn combined: Unity applies Ry, then Rx, then Rz (q = qy * qx * qz)
            dv = new VmcDecoder(); face = new Face(); Feed(dv, HeadTurn("Head", Mul(Mul(Turn('y', 30), Turn('x', 20)), Turn('z', 15)))); dv.Take(face);
            Near("combined yaw", face.Yaw, -30, 0.01f); Near("combined pitch", face.Pitch, 20, 0.01f); Near("combined roll", face.Roll, 15, 0.01f);
            // the neck is added to the head
            dv = new VmcDecoder(); face = new Face(); Feed(dv, HeadTurn("Neck", Turn('y', 10))); Feed(dv, HeadTurn("Head", Turn('y', 30))); dv.Take(face); Near("neck adds to head", face.Yaw, -40, 0.01f);
            // a broken quaternion is ignored
            dv = new VmcDecoder(); face = new Face(); Feed(dv, HeadTurn("Head", new[] { float.NaN, 0f, 0f, 1f })); Feed(dv, HeadTurn("Head", new[] { 0f, 0f, 0f, 0f })); Ok("broken quaternion is no head", !dv.Take(face));

            // OK: loaded 0 means the face is not seen
            dv = new VmcDecoder(); face = new Face(); Feed(dv, OscBuild.Msg("/VMC/Ext/OK", "i", 0)); Ok("OK loaded 0 gives no change", !dv.Take(face) && face.Seen == false);
            Feed(dv, HeadTurn("Head", Turn('y', 5))); Ok("a head turn again sees the face", dv.Take(face) && face.Seen);

            // the parser and decoder skip an odd Head-free message, and keep going
            dv = new VmcDecoder(); face = new Face(); Feed(dv, OscBuild.Msg("/VMC/Ext/Bone/Pos", "sfff", "Head", 0f, 0f, 0f)); Ok("Bone/Pos too short", !dv.Take(face));

            // the socket: a free port, a round trip over loopback with a retry, dispose twice, poll after dispose
            int port = FreePort();
            using (var tracker = new VmcTracker(port))
            {
                var got = new Face(); bool any = false;
                for (int tries = 0; tries < 100 && !any; tries++)
                {
                    using (var udp = new UdpClient()) { var pkt = OscBuild.Bundle(VBlend("jawOpen", 0.7f), ApplyMsg); udp.Send(pkt, pkt.Length, new IPEndPoint(IPAddress.Loopback, port)); }
                    Thread.Sleep(20);
                    any = tracker.Poll(got);
                }
                Ok("loopback round trip", any);
                Near("loopback value", Shape(got, "jawOpen"), 0.7f, 1e-6f);
                Ok("nothing waiting: false", !tracker.Poll(got));
                using (var udp = new UdpClient()) { var junk = new byte[500]; new Random(7).NextBytes(junk); udp.Send(junk, junk.Length, new IPEndPoint(IPAddress.Loopback, port)); }
                Thread.Sleep(20); Ok("junk packet does not throw", !tracker.Poll(got));
                bool clash = Throws(() => { using (new VmcTracker(port)) { } });
                Ok("a taken port throws", clash);
            }
            var closed = new VmcTracker(FreePort()); closed.Dispose(); closed.Dispose();
            Ok("poll after dispose is false", !closed.Poll(new Face()));
            using (var t2 = new VmcTracker(FreePort())) Ok("null face is false", !t2.Poll(null));
        }

        static int FreePort()
        {
            using (var probe = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
            {
                probe.Bind(new IPEndPoint(IPAddress.Loopback, 0));
                return ((IPEndPoint)probe.LocalEndPoint).Port;
            }
        }
    }
}
