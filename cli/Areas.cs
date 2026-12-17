// Command line side of areas and points.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Skel2D.Cli
{
    static partial class Program
    {
        static object InfoAreas() => null;
        static object InfoPoints() => null;
        static void CheckAreas(Action<string, string, string> add) { }
        static void OverlayAreas(Pen pen, Skel s, Func<float, float> X, Func<float, float> Y) { }
    }
}
