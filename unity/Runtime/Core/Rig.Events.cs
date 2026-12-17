// Moments of a clip that the game is told about.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Skel2D
{
    /// <summary>A moment of a clip. Number or Text is what was written next to the time, and Plain says that nothing was.</summary>
    public sealed class ClipEvent { public string Name, Text; public float Time, Number; public bool Plain; }

    public sealed partial class Clip
    {
        /// <summary>In the order of time.</summary>
        public ClipEvent[] Events = new ClipEvent[0];
    }

    public sealed partial class Rig
    {
        static void ReadEvents(Clip c, Node clip)
        {
            var all = new List<ClipEvent>(); var events = clip["events"];
            foreach (var f in events.Fields())
            {
                var n = f.Value; float last = -1;
                if (f.Key.Length == 0 || f.Key.Contains(".")) { n.Error($"event name \"{f.Key}\" must not be empty or contain a dot"); continue; }
                if (!n.IsArr) { n.Error("expected a list of times", "write [0.4], or [[0.4, 12]] with a number or text to pass along"); continue; }
                var items = n.Items(); if (items.Count == 0) n.Error("the list has no times");
                foreach (var i in items)
                {
                    var pair = i.IsArr ? i.Items() : new List<Node> { i, default }; var at = pair.Count == 2 ? pair[0] : default;
                    if (!at.IsNum) { i.Error("expected a time, or [time, number or text]", "a value goes with its time: [[0.4, 12], [0.9, \"heavy\"]]"); continue; }
                    var e = new ClipEvent { Name = f.Key, Time = at.Num(0, 0, c.Length), Plain = !i.IsArr };
                    if (pair[1].IsStr) e.Text = pair[1].Str(); else if (pair[1].IsNum) e.Number = pair[1].Num(0); else if (!e.Plain) { pair[1].Error("an event can pass along a number or a text"); continue; }
                    if ((double)at.V > c.Length) { last = e.Time; continue; } // Num has said so
                    if (c.Loop && e.Time == c.Length) { at.Error("the end of a looping clip is the same moment as its start", "write 0"); continue; }
                    if (e.Time <= last) { i.Error("event times must increase"); continue; }
                    last = e.Time; all.Add(e);
                }
            }
            events.Done();
            if (all.Count > 0 && c.Loop && c.Length < Skel.Step) events.Error($"a looping clip of {c.Length}s is too short for events", "make it at least 1/120 s long");
            c.Events = all.OrderBy(e => e.Time).ToArray(); // of one moment, in the order they are written
        }
    }
}
