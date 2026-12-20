// The order layers are drawn in now.
using System.Collections.Generic;
using System.Linq;

namespace Woora
{
    public sealed partial class Skel
    {
        int[] order, plain;             // plain: the rig's own. order is that or the array of a clip's key, never a copy
        /// <summary>Layer indices, back to front, for the current pose.</summary>
        public IReadOnlyList<int> DrawOrder => order;
        /// <summary>Goes up each time DrawOrder changes.</summary>
        public int OrderVersion { get; private set; }

        void StartOrder() { order = plain = Enumerable.Range(0, Rig.Layers.Count).ToArray(); }

        /// <summary>Called at the end of every Refresh, when the voices have their shares.</summary>
        void PickOrder()
        {
            // an order cannot be blended, so one clip decides: the one with the largest share, in the highest lane that has an order and counts at least half
            Voice top = null;
            for (int i = 0; i < voices.Count;)
            {
                Voice most = null; int lane = voices[i].Lane; float sum = 0;
                for (; i < voices.Count && voices[i].Lane == lane; i++) { var v = voices[i]; if (v.Clip == Silence) continue; sum += v.Weight; if (most == null || v.Weight > most.Weight) most = v; }
                if (most?.Clip.Order != null && sum * strength[lane] >= 0.4999f) top = most;
            }
            var now = top?.Clip.OrderAt(top.Time + carry) ?? plain; now = WithTucks(now); if (now == order) return;
            bool same = true; for (int i = 0; i < now.Length; i++) same &= now[i] == order[i];
            order = now; if (!same) OrderVersion++;
        }
    }
}
