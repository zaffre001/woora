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
        public bool Poll(Face into)
        {
            if (disposed || into == null) return false;
            for (int i = 0; i < MaxPackets; i++)
            {
                int n = sock.Receive(buf, 0, buf.Length, SocketFlags.None, out SocketError err);
                if (err == SocketError.WouldBlock) break; // nothing waiting
                // On Windows an ICMP port-unreachable from an earlier send shows up as ConnectionReset on the next receive: that one packet is lost, the rest still come.
                if (err == SocketError.Success) decoder.Read(buf, n);
            }
            return decoder.Take(into);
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
        internal bool Take(Face into)
        {
            bool fresh = changed;
            if (!fresh && !okSeen) return false;
            changed = false; okSeen = false;
            if (fresh) nobody = false; // a moving head is a face in view
            into.Yaw = last.Yaw; into.Pitch = last.Pitch; into.Roll = last.Roll;
            into.X = last.X; into.Y = last.Y; // VMC sends no position in centimetres we use, so these stay 0
            Array.Copy(last.Shapes, into.Shapes, last.Shapes.Length);
            into.Seen = !nobody;
            return fresh;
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
            if (!isHead && !isNeck) return;
            double[] r = isHead ? head : neck;
            if (!Axes(m.Args[4].Num, m.Args[5].Num, m.Args[6].Num, m.Args[7].Num, r)) return;
            if (isHead) changed = true;
            last.Yaw = (float)-(head[0] + neck[0]); // the sum of the two is a fair guess for small turns
            last.Pitch = (float)(head[1] + neck[1]);
            last.Roll = (float)(head[2] + neck[2]);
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
