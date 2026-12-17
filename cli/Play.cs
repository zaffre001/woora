// Command line side of lanes and events.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Skel2D.Cli
{
    static partial class Program
    {
        static object InfoEvents(Clip c) => c.Events.Length == 0 ? null : c.Events.Select(e => e.Plain ? new { name = e.Name, time = e.Time } : (object)new { name = e.Name, time = e.Time, value = Value(e) }).ToList();
        static object Value(ClipEvent e) => e.Plain ? null : e.Text ?? (object)e.Number;

        /// <summary>Starts the clips of --over on the lanes above the main clip, all of them at time t.</summary>
        static void PlayOver(Skel s, float t)
        {
            var over = List("over"); if (over == null) return; int lane = 0;
            if (over.Length == 0 || over.Length >= Skel.Lanes) throw new Fail($"--over takes 1..{Skel.Lanes - 1} clips, such as wave,nod:add");
            foreach (var o in over)
            {
                int colon = rig.Clips.ContainsKey(o) ? -1 : o.LastIndexOf(':'); string name = colon < 0 ? o : o.Substring(0, colon);
                if (colon >= 0 && o.Substring(colon) != ":add") throw new Fail($"--over expects clip or clip:add, got \"{o}\"");
                if (!rig.Clips.ContainsKey(name)) throw new Fail($"--over: no clip named \"{name}\". clips: {string.Join(", ", rig.Clips.Keys)}");
                s.Play(name, 0, ++lane, colon >= 0); s.Seek(lane, t);
            }
        }

        /// <summary>Fills up as s plays: every event of one pass of the main clip, with the moment it comes at, counted from the start of the pass.</summary>
        internal static List<object> Hear(Skel s, Clip main)
        {
            var all = new List<object>(); var times = new Dictionary<(int, string, float), int>();
            s.Event += e =>
            {
                var c = s.Rig.Clips[e.Clip]; var k = (e.Lane, e.Name, e.Time); times.TryGetValue(k, out int n); times[k] = n + 1;
                float at = e.Time + n * c.Length; if (main.Loop && at > main.Length - 5e-5f) return; // the next pass has begun
                all.Add(new { name = e.Name, time = at, value = Value(c.Events.First(x => x.Name == e.Name && x.Time == e.Time)), clip = e.Clip });
            };
            return all;
        }

        static void CheckPlay(Action<string, string, string> add) { } // what can be wrong with an event is an error already
    }
}
