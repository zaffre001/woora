// Command line side of lanes and events.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Skel2D.Cli
{
    static partial class Program
    {
        static object InfoEvents(Clip c) => null;
        /// <summary>Starts the clips of --over on the lanes above the main clip.</summary>
        static void PlayOver(Skel s) { if (List("over") != null) throw new Fail("--over is not available yet"); }
        static void CheckPlay(Action<string, string, string> add) { }
    }
}
