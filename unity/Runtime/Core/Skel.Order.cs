// The order layers are drawn in now.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Skel2D
{
    public sealed partial class Skel
    {
        int[] order;
        /// <summary>Layer indices, back to front, for the current pose.</summary>
        public IReadOnlyList<int> DrawOrder => order;
        /// <summary>Goes up each time DrawOrder changes.</summary>
        public int OrderVersion { get; private set; }

        void StartOrder() { order = new int[Rig.Layers.Count]; for (int i = 0; i < order.Length; i++) order[i] = i; }
        /// <summary>Called at the end of every Refresh, when the voices have their shares.</summary>
        void PickOrder() { }
    }
}
