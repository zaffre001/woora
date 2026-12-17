// What the figure is wearing. Only decides which layers are drawn: bones and springs always run, so a change of clothes never shows in the motion.
using System;
using System.Linq;

namespace Skel2D
{
    public sealed partial class Skel
    {
        int[] worn;                     // option of each group, -1 is nothing
        bool[] onlyWorn;                // layers that some option shows: hidden unless such an option is worn
        bool[] visible, spare;

        /// <summary>Goes up each time the set of visible layers changes.</summary>
        public int LookVersion { get; private set; }

        void StartSkins()
        {
            int n = Rig.Layers.Count; onlyWorn = new bool[n]; visible = new bool[n]; spare = new bool[n]; worn = new int[Rig.SkinGroups.Count];
            for (int g = 0; g < worn.Length; g++)
            {
                worn[g] = Rig.SkinGroups[g].Default;
                foreach (var o in Rig.SkinGroups[g].Options) foreach (int i in o.Show) onlyWorn[i] = true;
            }
            Look(visible);
        }

        void Look(bool[] v)
        {
            for (int i = 0; i < v.Length; i++) v[i] = !onlyWorn[i];
            for (int g = 0; g < worn.Length; g++) if (worn[g] >= 0) foreach (int i in Rig.SkinGroups[g].Options[worn[g]].Show) v[i] = true;
            for (int g = 0; g < worn.Length; g++) if (worn[g] >= 0) foreach (int i in Rig.SkinGroups[g].Options[worn[g]].Hide) v[i] = false; // last: hide beats show
        }

        /// <summary>Change one group. null or "none" takes it off.</summary>
        public void Wear(string group, string option)
        {
            int g = Group(group), o = -1; var all = Rig.SkinGroups[g].Options;
            if (option != null && option != "none")
            {
                for (int i = 0; i < all.Count; i++) if (all[i].Name == option) o = i;
                if (o < 0) throw new ArgumentException($"\"{group}\" has no option named \"{option}\". {Suggest(option, all.Select(x => x.Name).Append("none").ToArray(), "options")}");
            }
            if (worn[g] == o) return;
            worn[g] = o; Look(spare);
            for (int i = 0; i < spare.Length; i++) if (spare[i] != visible[i]) { (visible, spare) = (spare, visible); LookVersion++; return; }
        }

        /// <summary>The option a group is wearing, or null.</summary>
        public string Worn(string group) { int g = Group(group); return worn[g] < 0 ? null : Rig.SkinGroups[g].Options[worn[g]].Name; }

        /// <summary>Whether the current outfit shows this layer. Its alpha channel is separate.</summary>
        public bool Visible(Layer l) => visible[l.Index];

        int Group(string name)
        {
            for (int g = 0; g < worn.Length; g++) if (Rig.SkinGroups[g].Name == name) return g;
            throw new ArgumentException($"no skin group named \"{name}\". {(worn.Length == 0 ? "this rig has no skins" : Suggest(name ?? "", Rig.SkinGroups.Select(x => x.Name).ToArray(), "groups"))}");
        }
        static string Suggest(string name, string[] known, string what) => Names.Hint(name, known) ?? $"{what}: {string.Join(", ", known)}";
    }
}
