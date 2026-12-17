// Layers that change places while a clip plays.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Skel2D
{
    /// <summary>From Time on, the layers are drawn in this order: indices, back to front.</summary>
    public sealed class OrderKey { public float Time; public int[] Layers; }

    public sealed partial class Clip
    {
        /// <summary>Keys of the draw order, or null when the clip has none.</summary>
        public OrderKey[] Order;

        /// <summary>The draw order at a time. Null where the rig's own order counts: without keys, and before the first key of a clip that does not loop.</summary>
        public int[] OrderAt(float t)
        {
            if (Order == null) return null;
            t += Early; // like events and step keys, so that what is written for one moment happens in one frame
            t = Loop ? t - Length * MathF.Floor(t / Length) : Math.Min(Length, Math.Max(0, t));
            int i = Order.Length - 1; while (i >= 0 && Order[i].Time > t) i--;
            return i >= 0 ? Order[i].Layers : Loop ? Order[Order.Length - 1].Layers : null;
        }
    }

    public sealed partial class Rig
    {
        void ReadOrder(Clip c, Node clip)
        {
            var n = clip["order"]; if (!n.Exists) return;
            var keys = new List<OrderKey>(); Node last = default;
            foreach (var k in n.Items())
            {
                var p = k.IsArr ? k.Items() : null;
                if (p == null || p.Count != 2 || !p[0].Exists || !p[1].Exists) { k.Error("expected a key [time, { layer: { \"behind\" or \"front\": layer } }]", "{} is the rig's own order"); continue; }
                var key = new OrderKey { Time = p[0].Num(0, 0, c.Length), Layers = Move(p[1]) }; if (!p[0].IsNum) continue;
                if (keys.Count > 0 && key.Time <= keys[keys.Count - 1].Time) { k.Error("key times must increase"); continue; }
                keys.Add(key); last = k;
            }
            if (keys.Count == 0) { if (n.IsArr && n.Items().Count == 0) n.Error("order is empty", "leave it out to keep the rig's own order"); return; }
            if (c.Loop && keys.Count > 1 && keys[0].Time == 0 && keys[keys.Count - 1].Time == c.Length)
            {
                // without a key at 0 the last one is of use: it holds until the first
                if (!keys[0].Layers.SequenceEqual(keys[keys.Count - 1].Layers)) last.Error("this key is never used: at this moment the loop is back at the key at 0", "leave out the last key; the clip returns to the first key by itself");
                keys.RemoveAt(keys.Count - 1);
            }
            c.Order = keys.ToArray();
            // keys of {} alone are of use: on an upper lane they bring the rig's own order back
            if (keys.TrueForAll(k => k.Layers.SequenceEqual(Enumerable.Range(0, Layers.Count))) && n.Items().Exists(k => k.IsArr && k.Items()[1].V is JObj o && o.Keys.Count > 0))
                n.Warn("the order changes nothing: every layer is moved to where it already is", "layers are listed from back to front");
        }

        /// <summary>The whole order that one key stands for: the rig's, with the moves applied as they are written.</summary>
        int[] Move(Node moves)
        {
            var order = Enumerable.Range(0, Layers.Count).ToList();
            foreach (var f in moves.Fields())
            {
                var m = f.Value; int from = LayerNamed(f.Key, m); if (!m.IsObj) { m.Error("expected { \"behind\": layer } or { \"front\": layer }"); continue; }
                var behind = m["behind"]; var front = m["front"]; m.Done(); var to = behind.Exists ? behind : front;
                if (!to.Exists) { m.Error("behind or front is required: the layer to put this one next to"); continue; }
                if (behind.Exists && front.Exists) { m.Error("a layer goes behind or in front of one other layer, not both"); continue; }
                string name = to.Str(); if (name == null) continue; int by = LayerNamed(name, to); if (from < 0 || by < 0) continue;
                if (by == from) { to.Error("a layer cannot be moved next to itself"); continue; }
                order.Remove(from); order.Insert(order.IndexOf(by) + (front.Exists ? 1 : 0), from);
            }
            moves.Done(); return order.ToArray(); // every name was read, so Done only finds one that is there twice
        }

        int LayerNamed(string name, Node at)
        {
            int i = Layers.FindIndex(x => x.Name == name);
            if (i < 0) at.Error($"no layer named \"{name}\"", Names.Hint(name, Layers.Select(x => x.Name))); return i;
        }
    }
}
