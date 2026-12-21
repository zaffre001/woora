// What a tracker sees of a body and its hands, whichever tracker it is. Nothing in this folder uses UnityEngine, and nothing outside of the vtuber module knows this folder.
using System;
using System.Collections.Generic;

namespace Woora.Vtuber
{
    /// <summary>
    /// One picture of a body in numbers, beside the Face of the same moment. Left and right are the person's own, as in Face.
    /// A spot is where a joint is in the camera's picture: X and Y are a share of its width, 0 at the left and at the top, and Z is the same measure toward the camera, negative away from it.
    /// A tracker that has no depth leaves Z at 0; then how far the body is turned is read from how narrow the shoulders have become, and which way from the face.
    /// </summary>
    public sealed class Body
    {
        /// <summary>False when the tracker sees no body. The rest then means nothing. A body may be seen while a face is not, and the other way round.</summary>
        public bool Seen = true;
        /// <summary>Whether each hand is in the picture. An arm whose hand is gone is let go of on its own, so the other one goes on following.</summary>
        public bool HandL, HandR;
        /// <summary>Which way each hand points in the picture, in degrees: 0 with the fingers up, 90 pointing to the right of the picture, so clockwise is positive, as roll is for a head.
        /// And how far its fingers are curled, 0 an open hand to 1 a fist: the four that curl, with the thumb left out. Both mean nothing while that hand is not seen.</summary>
        public float WristLRot, WristRRot, GripL, GripR;
        /// <summary>How far each finger of a hand is curled, in the order of FingerNames, thumb first: 0 straight to 1 curled into the palm. A tracker that sees no fingers leaves them at 0.</summary>
        public readonly float[] FingersL = new float[Fingers], FingersR = new float[Fingers];

        public const int ShoulderL = 0, ShoulderR = 1, ElbowL = 2, ElbowR = 3, WristL = 4, WristR = 5, Spots = 6;
        public static readonly string[] SpotNames = { "shoulderL", "shoulderR", "elbowL", "elbowR", "wristL", "wristR" };
        public const int Thumb = 0, Index = 1, Middle = 2, Ring = 3, Pinky = 4, Fingers = 5;
        public static readonly string[] FingerNames = { "thumb", "index", "middle", "ring", "pinky" };
        readonly float[] p = new float[3 * Spots];

        public float X(int spot) => p[3 * spot];
        public float Y(int spot) => p[3 * spot + 1];
        public float Z(int spot) => p[3 * spot + 2];
        /// <summary>Puts a joint where the tracker saw it.</summary>
        public void Put(int spot, float x, float y, float z = 0) { int i = 3 * spot; p[i] = Fine(x); p[i + 1] = Fine(y); p[i + 2] = Fine(z); }
        static float Fine(float v) => float.IsNaN(v) || float.IsInfinity(v) ? 0 : v;

        /// <summary>Every number of a body, in the order a take writes them.</summary>
        public static readonly string[] Names = Written();
        static string[] Written()
        {
            var a = new List<string>();
            foreach (var s in SpotNames) { a.Add(s + "X"); a.Add(s + "Y"); a.Add(s + "Z"); }
            a.Add("wristLRot"); a.Add("wristRRot"); a.Add("gripL"); a.Add("gripR"); a.Add("handLSeen"); a.Add("handRSeen");
            foreach (var f in FingerNames) a.Add(f + "L"); foreach (var f in FingerNames) a.Add(f + "R");   // last, so that a take written before them still reads
            return a.ToArray();
        }
        static readonly Dictionary<string, int> places = Places();
        static Dictionary<string, int> Places() { var d = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase); for (int i = 0; i < Names.Length; i++) d[Names[i]] = i; return d; }
        /// <summary>Whether a name is one of a body's. Capitals do not matter.</summary>
        public static bool Knows(string name) => name != null && places.ContainsKey(name);

        /// <summary>One number by name. Other names are passed over, so a tracker can hand on all it has. Gives whether the name is known.</summary>
        public bool Set(string name, float value)
        {
            if (!places.TryGetValue(name, out int i)) return false;
            value = Fine(value);
            if (i < 3 * Spots) { p[i] = value; return true; }
            switch (i - 3 * Spots)
            {
                case 0: WristLRot = value; return true;
                case 1: WristRRot = value; return true;
                case 2: GripL = value; return true;
                case 3: GripR = value; return true;
                case 4: HandL = value != 0; return true;
                case 5: HandR = value != 0; return true;
                default: int k = i - 3 * Spots - 6; (k < Fingers ? FingersL : FingersR)[k % Fingers] = value; return true;
            }
        }
        public float Get(string name)
        {
            if (!places.TryGetValue(name, out int i)) return 0;
            if (i < 3 * Spots) return p[i];
            switch (i - 3 * Spots)
            {
                case 0: return WristLRot;
                case 1: return WristRRot;
                case 2: return GripL;
                case 3: return GripR;
                case 4: return HandL ? 1 : 0;
                case 5: return HandR ? 1 : 0;
                default: int k = i - 3 * Spots - 6; return (k < Fingers ? FingersL : FingersR)[k % Fingers];
            }
        }

        /// <summary>How long the arm is in the picture, shoulder to elbow to wrist, so that a hand can be told in arm lengths however near the person sits. 0 when the arm is not there.</summary>
        public float Arm(bool left)
        {
            int s = left ? ShoulderL : ShoulderR, e = left ? ElbowL : ElbowR, w = left ? WristL : WristR;
            return Between(s, e) + Between(e, w);
        }
        float Between(int a, int b) { float dx = X(a) - X(b), dy = Y(a) - Y(b); return (float)Math.Sqrt(dx * dx + dy * dy); }
    }
}
