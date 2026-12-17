// The order layers are drawn in now.
using System.Collections.Generic;
using System.Linq;

namespace Skel2D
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
            // an order cannot be blended, so one clip decides: in the highest lane that has one, the clip that makes up half of the lane or more
            Voice top = null; foreach (var v in voices) if (v.Clip.Order != null && v.Weight >= 0.5f && (top == null || v.Lane > top.Lane)) top = v;
            var now = top?.Clip.OrderAt(top.Time + carry) ?? plain; if (now == order) return;
            bool same = true; for (int i = 0; i < now.Length; i++) same &= now[i] == order[i];
            order = now; if (!same) OrderVersion++;
        }
    }
}
