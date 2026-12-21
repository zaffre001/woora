// VMC: a tracking app sends OSC over UDP (protocol.vmc.info). Blend/Val names a shape, Bone/Pos gives a bone's rotation as a quaternion.
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Woora.Vtuber
{
    /// <summary>Hears a tracking app that sends the VMC protocol (OSC over UDP).</summary>
    public sealed class VmcTracker : IDisposable
    {
        public const int UsualPort = 39539;
        /// <summary>Packets read by one Poll at most, so a flood cannot hold up the frame.</summary>
        const int MaxPackets = 1000, BufferSize = 65536;
        readonly Socket sock;
        readonly byte[] buf = new byte[BufferSize];
        readonly VmcDecoder decoder = new VmcDecoder();
        bool disposed;

        /// <summary>Opens the port, on this computer alone unless anyone is true. Throws a SocketException when another program has it.</summary>
        public VmcTracker(int port = UsualPort, bool anyone = false)
        {
            sock = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            try { sock.Bind(new IPEndPoint(anyone ? IPAddress.Any : IPAddress.Loopback, port)); sock.Blocking = false; }
            catch { sock.Close(); throw; } // the socket must not leak when the port is taken
        }

        /// <summary>The newest face since the last call goes into the one given. False if nothing new has come. Never waits.</summary>
        public bool Poll(Face into) => Poll(into, null);

        /// <summary>The newest face and body since the last call go into the ones given; either may be null. True when a new face came, or a new body where no face is asked for. Never waits.</summary>
        public bool Poll(Face into, Body body)
        {
            if (disposed || (into == null && body == null)) return false;
            for (int i = 0; i < MaxPackets; i++)
            {
                int n = sock.Receive(buf, 0, buf.Length, SocketFlags.None, out SocketError err);
                if (err == SocketError.WouldBlock) break; // nothing waiting
                // On Windows an ICMP port-unreachable from an earlier send shows up as ConnectionReset on the next receive: that one packet is lost, the rest still come.
                if (err == SocketError.Success) decoder.Read(buf, n);
            }
            return decoder.Take(into, body);
        }

        public void Dispose() { if (disposed) return; disposed = true; sock.Close(); }
    }

    /// <summary>Turns VMC messages into the newest face. Kept apart from the socket so that tests can feed it packets.</summary>
    internal sealed class VmcDecoder : IOscSink
    {
        static readonly byte[] blendVal = Ascii("/VMC/Ext/Blend/Val"), blendApply = Ascii("/VMC/Ext/Blend/Apply"), bonePos = Ascii("/VMC/Ext/Bone/Pos"), okAddr = Ascii("/VMC/Ext/OK");
        static readonly byte[] headName = Ascii("Head"), neckName = Ascii("Neck");
        const double Deg = 180 / Math.PI;

        /// <summary>A name a VRM model or an older tracker uses for shapes that ARKit calls something else. Each key gives shapes with a share of the value.</summary>
        sealed class Alias { public byte[] Key; public int[] To; public float[] By; }
        static readonly Alias[] aliases = Aliases();

        readonly Osc osc = new Osc();
        readonly Face last = new Face();
        readonly double[] head = new double[3], neck = new double[3]; // rotation about y, x and z, in degrees
        readonly float[] level = new float[aliases.Length];           // what each alias was last told
        bool changed, okSeen, nobody, arkit; // arkit: the sender knows the names of ARKit

        internal void Read(byte[] bytes, int len) => osc.Read(bytes, len, this);

        void IOscSink.Message(OscMessage m)
        {
            if (Osc.Same(m.Buf, m.Addr, m.AddrLen, blendVal)) Val(m);
            else if (Osc.Same(m.Buf, m.Addr, m.AddrLen, blendApply)) changed = true; // the set is complete
            else if (Osc.Same(m.Buf, m.Addr, m.AddrLen, bonePos)) Pose(m);
            else if (Osc.Same(m.Buf, m.Addr, m.AddrLen, okAddr)) { okSeen = true; nobody = m.Count >= 1 && IsNum(m.Args[0]) && m.Args[0].Num == 0; } // loaded 0: no model in view
        }

        /// <summary>Gives the newest state to the face, when a set or a head came, or when the OK message said anything. Returns true only for a set or a head.</summary>
        internal bool Take(Face into) => Take(into, null);

        /// <summary>The newest state of whichever of the two is asked for. True when a face is wanted and one is fresh, or when only a body is wanted and that is fresh.</summary>
        internal bool Take(Face into, Body body)
        {
            bool fresh = changed, freshBody = boned;
            if (!fresh && !freshBody && !okSeen) return false;
            changed = false; okSeen = false; boned = false;
            if (fresh || freshBody) nobody = false; // a moving head or arm is somebody in view
            if (into != null)
            {
                into.Yaw = last.Yaw; into.Pitch = last.Pitch; into.Roll = last.Roll;
                into.X = last.X; into.Y = last.Y; // VMC sends no position in centimetres we use, so these stay 0
                Array.Copy(last.Shapes, into.Shapes, last.Shapes.Length);
                into.Seen = !nobody;
            }
            if (body != null) Fill(body, !nobody && arms);
            return into != null ? fresh : freshBody;
        }

        void Val(OscMessage m)
        {
            if (m.Count < 2 || m.Args[0].Tag != 's' || !IsNum(m.Args[1])) return;
            int ai = FindAlias(m.Buf, m.Args[0].Pos, m.Args[0].Len); if (ai < 0) return;
            if (ai < Face.Names.Length) { if (!arkit) { arkit = true; Array.Clear(level, 0, level.Length); Array.Clear(last.Shapes, 0, last.Shapes.Length); } } else if (arkit) return; // many apps send both kinds of names. The ones of ARKit say more, and mixed they would count twice
            float v = Clamp01((float)m.Args[1].Num);
            var a = aliases[ai];
            level[ai] = v;
            // A shape can be the share of several names at once (jawOpen for A and I and U): it takes the largest share, so a zero for U does not undo A.
            for (int k = 0; k < a.To.Length; k++)
            {
                float best = 0;
                for (int j = 0; j < aliases.Length; j++)
                    for (int kk = 0; kk < aliases[j].To.Length; kk++)
                        if (aliases[j].To[kk] == a.To[k]) best = Math.Max(best, level[j] * aliases[j].By[kk]);
                last.Shapes[a.To[k]] = best;
            }
        }

        void Pose(OscMessage m)
        {
            if (m.Count < 8 || m.Args[0].Tag != 's') return;
            for (int i = 1; i < 8; i++) if (!IsNum(m.Args[i])) return;
            bool isHead = Osc.Same(m.Buf, m.Args[0].Pos, m.Args[0].Len, headName);
            bool isNeck = Osc.Same(m.Buf, m.Args[0].Pos, m.Args[0].Len, neckName);
            if (!isHead && !isNeck) { Limb(m); return; }
            double[] r = isHead ? head : neck;
            if (!Axes(m.Args[4].Num, m.Args[5].Num, m.Args[6].Num, m.Args[7].Num, r)) return;
            if (isHead) changed = true;
            last.Yaw = (float)-(head[0] + neck[0]); // the sum of the two is a fair guess for small turns
            last.Pitch = (float)(head[1] + neck[1]);
            last.Roll = (float)(head[2] + neck[2]);
        }

        // The bones from the hips out to each hand, parents before children, as a VRM humanoid names them. A bone that never comes stays as it was drawn, so a tracker
        // that sends fewer of them still gives an arm: without UpperChest, for one, the shoulder hangs off the chest.
        const int Hips = 0, SpineB = 1, ChestB = 2, UpperChestB = 3, ShoulderL = 4, UpperArmL = 5, LowerArmL = 6, HandBL = 7, ShoulderR = 8, UpperArmR = 9, LowerArmR = 10, HandBR = 11,
            CurlL = 12, CurlR = 16, ThumbL = 20, ThumbR = 22, Bones = 24;   // then four fingers of each hand and the two outer joints of each thumb, whose bend alone is read
        static readonly string[] BoneNames =
        {
            "Hips", "Spine", "Chest", "UpperChest", "LeftShoulder", "LeftUpperArm", "LeftLowerArm", "LeftHand", "RightShoulder", "RightUpperArm", "RightLowerArm", "RightHand",
            "LeftIndexIntermediate", "LeftMiddleIntermediate", "LeftRingIntermediate", "LeftLittleIntermediate",
            "RightIndexIntermediate", "RightMiddleIntermediate", "RightRingIntermediate", "RightLittleIntermediate",
            "LeftThumbIntermediate", "LeftThumbDistal", "RightThumbIntermediate", "RightThumbDistal"
        };
        static readonly int[] Parent = { -1, Hips, SpineB, ChestB, UpperChestB, ShoulderL, UpperArmL, LowerArmL, UpperChestB, ShoulderR, UpperArmR, LowerArmR, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1 };
        static readonly byte[][] boneKeys = Keys();
        static byte[][] Keys() { var k = new byte[BoneNames.Length][]; for (int i = 0; i < BoneNames.Length; i++) k[i] = Ascii(BoneNames[i]); return k; }

        readonly double[] local = new double[7 * Bones];   // x, y, z, then the quaternion x, y, z, w of each bone as it came
        readonly double[] world = new double[7 * Bones];
        readonly bool[] came = new bool[Bones];
        bool boned, arms;                                   // a bone of the body came since the last Take, and an arm has come at all

        /// <summary>A bone of the body: its place and turn from its parent, kept to be put together when a body is asked for.</summary>
        void Limb(OscMessage m)
        {
            int b = -1;
            for (int i = 0; i < boneKeys.Length; i++) if (Osc.Same(m.Buf, m.Args[0].Pos, m.Args[0].Len, boneKeys[i])) { b = i; break; }
            if (b < 0) return;
            double qx = m.Args[4].Num, qy = m.Args[5].Num, qz = m.Args[6].Num, qw = m.Args[7].Num;
            double n2 = qx * qx + qy * qy + qz * qz + qw * qw; if (!(n2 > 1e-12) || double.IsInfinity(n2)) return;
            double n = Math.Sqrt(n2); int p = 7 * b;
            local[p] = m.Args[1].Num; local[p + 1] = m.Args[2].Num; local[p + 2] = m.Args[3].Num;
            local[p + 3] = qx / n; local[p + 4] = qy / n; local[p + 5] = qz / n; local[p + 6] = qw / n;
            came[b] = true; boned = true; if (b >= ShoulderL && b <= HandBR) arms = true;
        }

        /// <summary>Puts the body together from the bones that have come and writes it where a Follower can read it. VMC gives each bone where it sits and how it is turned from its parent, so the whole arm follows from the chain; the scale is the model's own, which costs nothing, since a body is read in shoulder widths and arm lengths.</summary>
        void Fill(Body body, bool seen)
        {
            body.Seen = seen;
            for (int b = 0; b < Bones; b++)
            {
                int p = 7 * b, up = Parent[b] < 0 ? -1 : 7 * Parent[b];
                double x = came[b] ? local[p] : 0, y = came[b] ? local[p + 1] : 0, z = came[b] ? local[p + 2] : 0;
                double qx = came[b] ? local[p + 3] : 0, qy = came[b] ? local[p + 4] : 0, qz = came[b] ? local[p + 5] : 0, qw = came[b] ? local[p + 6] : 1;
                if (up < 0) { world[p] = x; world[p + 1] = y; world[p + 2] = z; world[p + 3] = qx; world[p + 4] = qy; world[p + 5] = qz; world[p + 6] = qw; continue; }
                Spin(world[up + 3], world[up + 4], world[up + 5], world[up + 6], x, y, z, out double rx, out double ry, out double rz);
                world[p] = world[up] + rx; world[p + 1] = world[up + 1] + ry; world[p + 2] = world[up + 2] + rz;
                Times(world[up + 3], world[up + 4], world[up + 5], world[up + 6], qx, qy, qz, qw, world, p + 3);
            }
            // the camera sees the model's front, so its own right is on the left of the picture and up is a smaller y; depth toward the camera keeps its sign
            void Spot(int to, int bone) { int p = 7 * bone; body.Put(to, (float)-world[p], (float)-world[p + 1], (float)world[p + 2]); }
            Spot(Body.ShoulderL, UpperArmL); Spot(Body.ElbowL, LowerArmL); Spot(Body.WristL, HandBL);
            Spot(Body.ShoulderR, UpperArmR); Spot(Body.ElbowR, LowerArmR); Spot(Body.WristR, HandBR);
            body.HandL = seen && came[HandBL]; body.HandR = seen && came[HandBR];
            body.WristLRot = Points(HandBL, -1); body.WristRRot = Points(HandBR, 1);
            body.GripL = Curl(CurlL); body.GripR = Curl(CurlR);
            body.FingersL[Body.Thumb] = Thumb(ThumbL); body.FingersR[Body.Thumb] = Thumb(ThumbR);
            for (int k = 0; k < 4; k++) { body.FingersL[Body.Index + k] = Bend(CurlL + k, 90); body.FingersR[Body.Index + k] = Bend(CurlR + k, 90); }
        }
        /// <summary>How far one bone is bent from where it was drawn, 0 to 1 where full degrees is 1. 0 for a bone that never came.</summary>
        float Bend(int bone, double full)
        {
            if (!came[bone]) return 0;
            double w = Math.Abs(local[7 * bone + 6]); if (w > 1) w = 1;
            return Clamp01((float)(2 * Math.Acos(w) * Deg / full));
        }
        /// <summary>A thumb folds at two joints, each less than a finger does, so the two together are read, and 120 degrees between them is curled into the palm.</summary>
        float Thumb(int first) => Clamp01(Bend(first, 120) + Bend(first + 1, 120));
        /// <summary>Which way a hand points in the picture: the fingers lie along the arm, so the hand's own x axis turned by the whole chain and laid flat on the picture. Away: -1 for the left hand, whose fingers point along -x in a T pose, 1 for the right.</summary>
        float Points(int bone, double away)
        {
            if (!came[bone]) return 0;
            int p = 7 * bone;
            Spin(world[p + 3], world[p + 4], world[p + 5], world[p + 6], away, 0, 0, out double x, out double y, out _);
            return (float)(Math.Atan2(-x, y) * Deg);   // the picture turns x and y both about, so up is a smaller y and clockwise is positive
        }
        /// <summary>How far the fingers are curled, 0 an open hand to 1 a fist: the average bend of the four that curl, where a right angle is a fist. The thumb is left out, as it bends another way.</summary>
        float Curl(int first)
        {
            double sum = 0; int n = 0;
            for (int i = first; i < first + 4; i++)
            {
                if (!came[i]) continue; int p = 7 * i;
                double w = Math.Abs(local[p + 6]); if (w > 1) w = 1;
                sum += 2 * Math.Acos(w) * Deg / 90; n++;
            }
            return n == 0 ? 0 : Clamp01((float)(sum / n));
        }
        /// <summary>A vector turned by a quaternion: v + 2w(q x v) + 2(q x (q x v)).</summary>
        static void Spin(double qx, double qy, double qz, double qw, double x, double y, double z, out double ox, out double oy, out double oz)
        {
            double tx = 2 * (qy * z - qz * y), ty = 2 * (qz * x - qx * z), tz = 2 * (qx * y - qy * x);
            ox = x + qw * tx + (qy * tz - qz * ty); oy = y + qw * ty + (qz * tx - qx * tz); oz = z + qw * tz + (qx * ty - qy * tx);
        }
        /// <summary>One turn after another, written into o at i as x, y, z, w.</summary>
        static void Times(double ax, double ay, double az, double aw, double bx, double by, double bz, double bw, double[] o, int i)
        {
            o[i] = aw * bx + ax * bw + ay * bz - az * by;
            o[i + 1] = aw * by - ax * bz + ay * bw + az * bx;
            o[i + 2] = aw * bz + ax * by - ay * bx + az * bw;
            o[i + 3] = aw * bw - ax * bx - ay * by - az * bz;
        }

        /// <summary>
        /// Quaternion (x, y, z, w), local, Unity's left-handed y-up frame, to three angles in degrees. Unity composes a rotation as Ry(b) Rx(a) Rz(c),
        /// so the matrix has m12 = -sin a, m02 = sin b cos a, m22 = cos b cos a, m10 = cos a sin c, m11 = cos a cos c.
        /// That gives a = asin(-m12), b = atan2(m02, m22), c = atan2(m10, m11). Asin is clamped against rounding. A single turn about one axis gives exactly that angle.
        /// The face wants yaw positive to the picture's right, which is the person's own left, so yaw = -b (the model looks along +z, the picture is not mirrored).
        /// Pitch = a (positive down), roll = c (clockwise in the picture). Returns false for a zero or broken quaternion.
        /// </summary>
        internal static bool Axes(double x, double y, double z, double w, double[] r)
        {
            double n2 = x * x + y * y + z * z + w * w;
            if (!(n2 > 1e-12) || double.IsInfinity(n2)) return false; // also catches NaN
            double n = Math.Sqrt(n2); x /= n; y /= n; z /= n; w /= n;
            r[1] = Math.Asin(Math.Max(-1, Math.Min(1, -2 * (y * z - w * x)))) * Deg;
            r[0] = Math.Atan2(2 * (x * z + w * y), 1 - 2 * (x * x + y * y)) * Deg;
            r[2] = Math.Atan2(2 * (x * y + w * z), 1 - 2 * (x * x + z * z)) * Deg;
            return true;
        }

        int FindAlias(byte[] b, int p, int len)
        {
            for (int i = 0; i < aliases.Length; i++)
            {
                var key = aliases[i].Key;
                if (key.Length != len) continue;
                int j = 0;
                while (j < len && key[j] == Fold(b[p + j])) j++;
                if (j == len) return i;
            }
            return -1;
        }

        static byte Fold(byte c) => c >= 'A' && c <= 'Z' ? (byte)(c + 32) : c;
        static bool IsNum(OscArg a) => a.Tag != 's' && a.Tag != 'b';
        static float Clamp01(float v) => !(v > 0) ? 0 : v > 1 ? 1 : v; // NaN gives 0
        static byte[] Ascii(string s) => Encoding.ASCII.GetBytes(s);

        static Alias[] Aliases()
        {
            var list = new List<Alias>();
            foreach (var n in Face.Names) Add(list, n.ToLowerInvariant(), new[] { n }, new[] { 1f }); // ARKit names, which need no alias
            Add(list, "blink_l blinkleft", new[] { "eyeBlinkLeft" }, new[] { 1f });
            Add(list, "blink_r blinkright", new[] { "eyeBlinkRight" }, new[] { 1f });
            Add(list, "blink", new[] { "eyeBlinkLeft", "eyeBlinkRight" }, new[] { 1f, 1f });
            Add(list, "a aa", new[] { "jawOpen" }, new[] { 1f });
            Add(list, "i ih e ee", new[] { "mouthStretchLeft", "mouthStretchRight", "jawOpen" }, new[] { 1f, 1f, 0.25f });
            Add(list, "u ou o oh", new[] { "mouthPucker", "jawOpen" }, new[] { 1f, 0.25f });
            Add(list, "joy fun happy", new[] { "mouthSmileLeft", "mouthSmileRight" }, new[] { 1f, 1f });
            return list.ToArray();
        }

        static void Add(List<Alias> list, string keys, string[] shapes, float[] by)
        {
            foreach (var k in keys.Split(' ')) list.Add(new Alias { Key = Ascii(k), To = Places(shapes), By = by });
        }

        static int[] Places(string[] shapes)
        {
            var to = new int[shapes.Length];
            for (int i = 0; i < shapes.Length; i++) to[i] = Face.Find(shapes[i]);
            return to;
        }
    }
}
