// Whether a top is inside the trousers or over them. What was put on later goes over what was there, as on a person, unless the game says otherwise.
using System;
using System.Collections.Generic;

namespace Woora
{
    public sealed partial class Skel
    {
        int[] when; int dressed;        // by group, when it was last changed: 1, 2, ... 0: as the figure started
        bool?[] tuckSaid;                   // by group, what Tuck() was tuckSaid
        sbyte[] tucks;                  // by Rig.Tucks, 0: not worn together, 1: in, -1: over
        bool[] gathered;                // by Rig.Tucks, the shape of the top follows this waist
        readonly Dictionary<int[], int[]> tuckedOrders = new Dictionary<int[], int[]>(); // by the order that a clip or the rig wants, the one with the clothes as they are worn

        void StartTucks()
        {
            int n = Rig.SkinGroups.Count; when = new int[n]; tuckSaid = new bool?[n]; tucks = new sbyte[Rig.Tucks.Count]; gathered = new bool[tucks.Length]; FitTucks();
        }

        /// <summary>Works out who is inside whom. True if that has changed.</summary>
        bool FitTucks()
        {
            bool any = false;
            foreach (var t in Rig.Tucks)
            {
                sbyte now = 0;
                if (worn[t.Group] == t.Option && worn[t.Into] == t.IntoOption)
                    now = (tuckSaid[t.Group] ?? (when[t.Group] != when[t.Into] ? when[t.Group] < when[t.Into] : t.Top.Layers[0] < t.Waist.Layers[0])) ? (sbyte)1 : (sbyte)-1; // neither was put on: as the layers lie
                any |= tucks[t.Index] != now; tucks[t.Index] = now;
            }
            if (!any) return false; tuckedOrders.Clear();
            foreach (var t in Rig.Tucks) // of several waists the one put on last has the top, as it is the outermost
            {
                gathered[t.Index] = tucks[t.Index] > 0;
                foreach (var o in Rig.Tucks) if (o.Group == t.Group && o != t && tucks[o.Index] > 0 && (when[o.Into] > when[t.Into] || when[o.Into] == when[t.Into] && o.Index < t.Index)) gathered[t.Index] = false;
            }
            return true;
        }

        /// <summary>After a change of clothes: the place of the layers and their shape change at once, as the layers themselves do.</summary>
        void TuckAgain()
        {
            if (!FitTucks()) return; Follow(); changed = true; PickOrder(); for (int i = 0; i < dirty.Length; i++) dirty[i] = true;
        }

        /// <summary>Say whether the top of a group goes into what is worn at the waist, whichever was put on first. null leaves it to that again: what is put on later goes over.</summary>
        public void Tuck(string group, bool? into)
        {
            int g = Group(group); if (!Rig.Tucks.Exists(t => t.Group == g)) throw new ArgumentException($"nothing in \"{group}\" can be tucked in: no option has \"tuck\", or no other group has a \"waist\"");
            tuckSaid[g] = into; TuckAgain();
        }
        /// <summary>Whether the top of a group is inside something now.</summary>
        public bool Tucked(string group) { int g = Group(group); foreach (var t in Rig.Tucks) if (t.Group == g && tucks[t.Index] > 0) return true; return false; }

        int[] WithTucks(int[] order)
        {
            if (Rig.Tucks.Count == 0) return order; if (tuckedOrders.TryGetValue(order, out var done)) return done;
            var o = order; foreach (var t in Rig.Tucks) if (tucks[t.Index] != 0) o = Rig.Tucked(o, t, tucks[t.Index] > 0); return tuckedOrders[order] = o;
        }

        void CarryTucks(Skel old)
        {
            dressed = old.dressed;
            for (int i = 0; i < when.Length; i++) { int g = old.Rig.SkinGroups.FindIndex(x => x.Name == Rig.SkinGroups[i].Name); if (g >= 0) { when[i] = old.when[g]; tuckSaid[i] = old.tuckSaid[g]; } }
            FitTucks();
        }
    }
}
