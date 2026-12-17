// Reads OSC 1.0 packets (messages and bundles) in place. The network is untrusted, so every read is checked against the end of the packet.
using System;
using System.Text;

namespace Woora.Vtuber
{
    /// <summary>One argument of an OSC message, read in place. Strings and blobs are a span of the packet (Pos, Len); numbers are in Num.</summary>
    internal struct OscArg { public char Tag; public int Pos, Len; public double Num; }

    /// <summary>The message handed to a sink. One object is reused for every message: read it inside the call and keep nothing.</summary>
    internal sealed class OscMessage
    {
        /// <summary>A message with more arguments than this is dropped. VMC sends at most 8.</summary>
        public const int MaxArgs = 16;
        public byte[] Buf;
        public int Addr, AddrLen, Count;
        public readonly OscArg[] Args = new OscArg[MaxArgs];
    }

    internal interface IOscSink { void Message(OscMessage m); }

    /// <summary>
    /// Reads OSC 1.0: messages and bundles, nested up to MaxDepth. Never throws on bad input and never reads past the given length.
    /// A message that does not fit, or has an argument type it cannot skip, is dropped; a bundle that breaks drops the rest of itself.
    /// Argument types: i f s b are read, T F N I [ ] take no bytes, h d t c r m are skipped (or read as numbers) with the right size.
    /// </summary>
    internal sealed class Osc
    {
        public const int MaxDepth = 4;
        static readonly byte[] bundleTag = Encoding.ASCII.GetBytes("#bundle\0");
        readonly OscMessage msg = new OscMessage();

        /// <summary>Reads buf[0..len) and calls sink for each message found. len may be anything; it is clamped to the buffer.</summary>
        public void Read(byte[] buf, int len, IOscSink sink)
        {
            if (buf == null || sink == null) return;
            Element(buf, 0, Math.Max(0, Math.Min(len, buf.Length)), 0, sink);
        }

        void Element(byte[] b, int p, int end, int depth, IOscSink sink)
        {
            if (p >= end) return;
            if (b[p] == '/') { Message(b, p, end, sink); return; }
            if (end - p >= 16 && Same(b, p, 8, bundleTag)) Bundle(b, p + 16, end, depth, sink); // 8 bytes of tag, then 8 of time, which we ignore
        }

        void Bundle(byte[] b, int p, int end, int depth, IOscSink sink)
        {
            if (depth >= MaxDepth) return;
            while (end - p >= 4)
            {
                int size = Be32(b, p); p += 4;
                if (size < 0 || size > end - p) return; // a length that runs past the bundle: the rest is not trustworthy
                Element(b, p, p + size, depth + 1, sink); // size 0 moves on too, so the loop always ends
                p += size;
            }
        }

        void Message(byte[] b, int p, int end, IOscSink sink)
        {
            int nul = Nul(b, p, end); if (nul < 0) return; // address never ends
            msg.Buf = b; msg.Addr = p; msg.AddrLen = nul - p; msg.Count = 0;
            int q = Pad(nul + 1, end);
            if (q < end && b[q] == ',')
            {
                int tagEnd = Nul(b, q, end); if (tagEnd < 0) return;
                int t = q + 1; q = Pad(tagEnd + 1, end);
                for (; t < tagEnd; t++) if (!Arg(b, ref q, end, (char)b[t])) return;
            }
            sink.Message(msg);
        }

        /// <summary>Reads one argument at q and moves q past it. False when it does not fit or cannot be skipped.</summary>
        bool Arg(byte[] b, ref int q, int end, char tag)
        {
            if (tag == '[' || tag == ']') return true; // array markers are not arguments of their own
            if (msg.Count == OscMessage.MaxArgs) return false;
            var a = new OscArg { Tag = tag, Pos = q };
            switch (tag)
            {
                case 'i': case 'c': case 'r': case 'm': if (!Fits(q, 4, end)) return false; a.Num = Be32(b, q); q += 4; break;
                case 'f': if (!Fits(q, 4, end)) return false; a.Num = BitConverter.Int32BitsToSingle(Be32(b, q)); q += 4; break;
                case 'd': if (!Fits(q, 8, end)) return false; a.Num = BitConverter.Int64BitsToDouble(Be64(b, q)); q += 8; break;
                case 'h': if (!Fits(q, 8, end)) return false; a.Num = Be64(b, q); q += 8; break;
                case 't': if (!Fits(q, 8, end)) return false; q += 8; break;
                case 'T': a.Num = 1; break;
                case 'F': case 'N': case 'I': break;
                case 's':
                {
                    int nul = Nul(b, q, end); if (nul < 0) return false;
                    a.Len = nul - q; q = Pad(nul + 1, end); break;
                }
                case 'b':
                {
                    if (!Fits(q, 4, end)) return false;
                    int size = Be32(b, q); q += 4;
                    if (size < 0 || size > end - q) return false;
                    a.Pos = q; a.Len = size; q = Pad(q + size, end); break;
                }
                default: return false; // unknown type: its size is unknown, so the rest of the message cannot be read
            }
            msg.Args[msg.Count++] = a;
            return true;
        }

        // Helpers. Pad clamps to the end, so q never goes past it; Fits checks before every fixed-size read.

        static bool Fits(int q, int n, int end) => q <= end && end - q >= n;
        static int Pad(int x, int end) { int p = (x + 3) & ~3; return p > end ? end : p; }
        static int Nul(byte[] b, int p, int end) { for (int i = p; i < end; i++) if (b[i] == 0) return i; return -1; }
        static int Be32(byte[] b, int p) => (b[p] << 24) | (b[p + 1] << 16) | (b[p + 2] << 8) | b[p + 3];
        static long Be64(byte[] b, int p) => ((long)Be32(b, p) << 32) | (uint)Be32(b, p + 4);

        /// <summary>True when b[p..p+len) is exactly want. Case matters, as in OSC.</summary>
        internal static bool Same(byte[] b, int p, int len, byte[] want)
        {
            if (len != want.Length) return false;
            for (int i = 0; i < len; i++) if (b[p + i] != want[i]) return false;
            return true;
        }
    }
}
