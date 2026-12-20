// Outfits: named sets of layers, and the bones and constraints they bring along, of which each group wears one at a time.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Woora
{
    public class Skin
    {
        public string Name; public int[] Show = new int[0], Hide = new int[0]; // layer indices
        /// <summary>What moves only while such an option is worn. With: bones, helpers, and chains by their first link. Limbs: places in Rig.Iks. Paths: places in Rig.Paths.</summary>
        public int[] With = new int[0], Limbs = new int[0], Paths = new int[0];
        /// <summary>The waist that tops can go into, and what of this option can go into one. Null when it has none.</summary>
        public Waist Waist; public TuckIn Tuck;
    }
    public class SkinGroup { public string Name; public int Default = -1; public List<Skin> Options = new List<Skin>(); } // Default -1: nothing

    public sealed partial class Rig
    {
        public readonly List<SkinGroup> SkinGroups = new List<SkinGroup>();

        void ReadSkins(Node n)
        {
            foreach (var f in n.Fields())
            {
                var m = f.Value; var options = m["options"]; if (!SkinName(f.Key, m)) continue;
                var g = new SkinGroup { Name = f.Key }; SkinGroups.Add(g);
                if (!options.Exists) options.Error("options is required: { name: [layer, ...] }");
                else if (options.V is JObj o && o.Keys.Count == 0) options.Error("options is empty", "a group needs at least one option");
                foreach (var p in options.Fields()) if (SkinName(p.Key, p.Value)) g.Options.Add(ReadSkin(p.Key, p.Value));
                options.Done();
                g.Default = 0;
                if (m.V is JObj given && given.Map.ContainsKey("default")) // null is not the same as leaving it out
                {
                    var d = m["default"]; string want = d.Str(); if (want == "none") want = null;
                    g.Default = g.Options.FindIndex(x => x.Name == want);
                    if (want != null && g.Default < 0) d.Error($"no option named \"{want}\"", Names.Hint(want, g.Options.Select(x => x.Name)));
                }
                m.Done();
            }
            n.Done(); // every name was read, so this only finds one that is there twice
            PairTucks();
        }

        static bool SkinName(string name, Node at)
        {
            if (name.Length == 0 || name.Contains(".")) at.Error($"name \"{name}\" must not be empty or contain a dot");
            else if (name == "none") at.Error("the name \"none\" is taken: it means wearing nothing", "no option is needed for that; a group starts empty with \"default\": null");
            else return true;
            return false;
        }

        Skin ReadSkin(string name, Node n)
        {
            var s = new Skin { Name = name };
            if (n.IsArr) { s.Show = LayerSet(n); return s; }
            if (!n.IsObj) { n.Error("expected the layers to show: [layer, ...] or { show: [...], hide: [...], with: [...], tuck: [...], waist: [...] }"); return s; }
            s.Show = LayerSet(n["show"]); s.Hide = LayerSet(n["hide"]); Bring(s, n["with"]); s.Tuck = ReadTuck(n["tuck"], s); s.Waist = ReadWaist(n["waist"], s); n.Done();
            foreach (int i in s.Hide) if (s.Show.Contains(i)) n["hide"].Error($"layer \"{Layers[i].Name}\" is both shown and hidden by this option", "hide wins, so take it out of one of the two lists");
            return s;
        }

        /// <summary>Bones, helpers, chains and limbs share one set of names, so one list is enough for all of them.</summary>
        void Bring(Skin o, Node list)
        {
            var bones = new List<int>(); var limbs = new List<int>(); var paths = new List<int>(); void Add(List<int> to, int i) { if (!to.Contains(i)) to.Add(i); }
            foreach (var item in list.Items())
            {
                string s = item.Str(); if (s == null) { if (!item.Exists) item.Error("a name is required: a bone, helper, chain, IK limb or path"); continue; }
                int i = Bones.FindIndex(x => x.Name == s), k = Iks.FindIndex(x => x.Name == s), way = Paths.FindIndex(x => x.Name == s); var ch = Chains.Find(x => x.Name == s);
                if (ch != null) Add(bones, ch.First);
                else if (k >= 0) Add(limbs, k);
                else if (way >= 0) Add(paths, way);
                else if (i >= 0 && Bones[i].Chain != null) item.Error($"\"{s}\" is one link of the chain \"{Bones[i].Chain.Name}\"", $"name the whole chain: \"{Bones[i].Chain.Name}\"");
                else if (i >= 0) Add(bones, i);
                else if (names.TryGetValue(s, out var at) && at.Exists) continue; // a chain that is broken and has said so itself
                else item.Error($"no bone, helper, chain, IK limb or path named \"{s}\"", Layers.Exists(x => x.Name == s) ? "it is a layer: list it under show"
                    : Names.Hint(s, Bones.Where(x => x.Chain == null).Select(x => x.Name).Concat(Chains.Select(x => x.Name)).Concat(Iks.Select(x => x.Name)).Concat(Paths.Select(x => x.Name))));
            }
            o.With = bones.ToArray(); o.Limbs = limbs.ToArray(); o.Paths = paths.ToArray();
        }

        int[] LayerSet(Node list)
        {
            var r = new List<int>();
            foreach (var item in list.Items())
            {
                string s = item.Str(); var l = Layers.Find(x => x.Name == s);
                if (l != null) { if (!r.Contains(l.Index)) r.Add(l.Index); }
                else if (s != null) item.Error($"no layer named \"{s}\"", Names.Hint(s, Layers.Select(x => x.Name)));
                else if (!item.Exists) item.Error("a layer name is required");
            }
            return r.ToArray();
        }
    }
}
