// Command line side of the draw order.
using System;
using System.Linq;

namespace Woora.Cli
{
    static partial class Program
    {
        /// <summary>When the order changes, or null.</summary>
        static object InfoOrder(Clip c) => c.Order?.Select(k => k.Time);

        static void CheckOrder(Action<string, string, string> add) => CheckOrder(rig, add);
        internal static void CheckOrder(Rig rig, Action<string, string, string> add)
        {
            foreach (var c in rig.Clips.Values.Where(c => c.Order != null))
                for (int k = 0; k < c.Order.Length; k++)
                {
                    var o = c.Order[k].Layers; string at = $"clips.{c.Name}.order[{k}]";
                    if (k > 0 && o.SequenceEqual(c.Order[k - 1].Layers)) { add(at, "the key changes nothing: the order is the same as from the key before it", "each key starts again from the rig's order"); continue; }
                    foreach (var l in rig.Layers)
                        if (l.Clip >= 0 && !l.Outside && l.Index > l.Clip && Array.IndexOf(o, l.Index) < Array.IndexOf(o, l.Clip)) // in the rig it is in front. Outside of it, nothing is covered
                            add(at, $"layer \"{l.Name}\" is now behind \"{rig.Layers[l.Clip].Name}\", which it clips to, and is covered by it", "move the two together");
                }
        }
    }
}
