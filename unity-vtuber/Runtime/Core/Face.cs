// What a tracker sees of a face, whichever tracker it is. Nothing in this folder uses UnityEngine, and nothing outside of the vtuber module knows this folder.
using System;
using System.Collections.Generic;

namespace Woora.Vtuber
{
    /// <summary>One picture of a face in numbers. Left and right are the person's own. Degrees: yaw to the right of the camera's picture, pitch down and roll clockwise are positive. X and Y in centimetres, to the right and down.</summary>
    public sealed class Face
    {
        /// <summary>False when the tracker sees nobody. The rest then means nothing.</summary>
        public bool Seen = true;
        public float Yaw, Pitch, Roll, X, Y;
        /// <summary>The 52 shapes of ARKit, 0..1, in the order of Names. What a tracker does not send stays 0.</summary>
        public readonly float[] Shapes = new float[Names.Length];

        public static readonly string[] Names =
        {
            "browDownLeft", "browDownRight", "browInnerUp", "browOuterUpLeft", "browOuterUpRight", "cheekPuff", "cheekSquintLeft", "cheekSquintRight",
            "eyeBlinkLeft", "eyeBlinkRight", "eyeLookDownLeft", "eyeLookDownRight", "eyeLookInLeft", "eyeLookInRight", "eyeLookOutLeft", "eyeLookOutRight",
            "eyeLookUpLeft", "eyeLookUpRight", "eyeSquintLeft", "eyeSquintRight", "eyeWideLeft", "eyeWideRight", "jawForward", "jawLeft", "jawOpen", "jawRight",
            "mouthClose", "mouthDimpleLeft", "mouthDimpleRight", "mouthFrownLeft", "mouthFrownRight", "mouthFunnel", "mouthLeft", "mouthLowerDownLeft", "mouthLowerDownRight",
            "mouthPressLeft", "mouthPressRight", "mouthPucker", "mouthRight", "mouthRollLower", "mouthRollUpper", "mouthShrugLower", "mouthShrugUpper",
            "mouthSmileLeft", "mouthSmileRight", "mouthStretchLeft", "mouthStretchRight", "mouthUpperUpLeft", "mouthUpperUpRight", "noseSneerLeft", "noseSneerRight", "tongueOut"
        };
        static readonly Dictionary<string, int> places = Places();
        static Dictionary<string, int> Places() { var d = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase); for (int i = 0; i < Names.Length; i++) d[Names[i]] = i; return d; }
        /// <summary>The place of a shape in Shapes, or -1. Capitals do not matter.</summary>
        public static int Find(string name) => places.TryGetValue(name, out int i) ? i : -1;

        /// <summary>A shape by name, or one of yaw, pitch, roll, x and y. Other names are passed over, so a tracker can hand on all it has. Gives whether the name is known.</summary>
        public bool Set(string name, float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) value = 0;
            switch (name) { case "yaw": Yaw = value; return true; case "pitch": Pitch = value; return true; case "roll": Roll = value; return true; case "x": X = value; return true; case "y": Y = value; return true; }
            int i = Find(name); if (i < 0) return false; Shapes[i] = value; return true;
        }
        public float Get(string name)
        {
            switch (name) { case "yaw": return Yaw; case "pitch": return Pitch; case "roll": return Roll; case "x": return X; case "y": return Y; }
            int i = Find(name); return i < 0 ? 0 : Shapes[i];
        }
    }
}
