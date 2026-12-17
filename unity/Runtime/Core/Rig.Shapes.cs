// Named shapes that push parts of the picture: keys on single vertices, or on a few points with a soft surrounding.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Skel2D
{
    public sealed partial class Rig
    {
        public readonly List<string> Shapes = new List<string>();
        void NameShapes(Node rig) { } // before BuildTargets: the names in rig["shapes"], which become channels
        void ReadShapes(Node rig) { } // after it: what each one moves
    }
}
