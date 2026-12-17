// Outfits: named sets of layers, of which each group wears one at a time.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Skel2D
{
    public sealed class Skin { public string Name; public int[] Show = new int[0], Hide = new int[0]; } // layer indices
    public sealed class SkinGroup { public string Name; public int Default = -1; public List<Skin> Options = new List<Skin>(); } // Default -1: nothing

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
            if (!n.IsObj) { n.Error("expected the layers to show: [layer, ...] or { show: [...], hide: [...] }"); return s; }
            s.Show = LayerSet(n["show"]); s.Hide = LayerSet(n["hide"]); n.Done();
            foreach (int i in s.Hide) if (s.Show.Contains(i)) n["hide"].Error($"layer \"{Layers[i].Name}\" is both shown and hidden by this option", "hide wins, so take it out of one of the two lists");
            return s;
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
