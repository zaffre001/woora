// How a layer's colours mix with the picture below it.
using System;

namespace Woora
{
    /// <summary>With what is below D, the layer's colour C and its alpha a, over an opaque picture: Normal D(1-a) + Ca, Multiply D(1-a) + DCa, Add D + Ca up to white, Screen D + Ca - DCa.</summary>
    public enum Blend { Normal, Multiply, Add, Screen }

    public sealed partial class Rig
    {
        static readonly string[] Blends = { "normal", "multiply", "add", "screen" };
        static Blend ReadBlend(Node n)
        {
            string s = n.Str("normal"); int i = Array.IndexOf(Blends, s); if (i >= 0) return (Blend)i;
            n.Error($"unknown blend mode \"{s}\"", Names.Hint(s, Blends) ?? "use normal, multiply, add or screen"); return Blend.Normal;
        }
    }
}
