// Outfit files: clothes that come from a file of their own while the game runs. The rig and its outfits are put together into one document and read
// as a rig again, so the result is the rig that it would be had all of it been written into one file. No rig is ever changed: each time there is a new one.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Woora
{
    /// <summary>A value that comes from another file, and its place there.</summary>
    sealed class Placed { public object V; public string Path; }

    public sealed partial class Rig
    {
        /// <summary>What outfits can bring beside layers, skins and faces. layers and bones: the keys under which one entry names what it acts on, as lists or as the names of fields.
        /// An outfit acts only on what it has brought itself, so the figure moves and looks the same with and without it.</summary>
        static readonly (string name, string layers, string bones)[] Sections =
        {
            ("bones", "", ""), ("helpers", "", ""), ("chains", "", ""), ("ik", "", "bones"), ("paths", "", "bones"), ("hair", "", "chains"),
            ("warps", "follow squash", ""), ("shapes", "layers vertices", ""), ("forms", "layers", "bones"), ("openings", "upper lower fill inside", ""), ("lattices", "layers", "bones"),
            ("controls", "", ""), ("areas", "", ""), ("points", "", ""), ("clips", "", "")
        };

        sealed class Part { public string Name, Json; public Func<string, string, AlphaImage> Images; public bool Cut; }

        string text; Part[] parts = new Part[0];
        // Only in a rig that was put together. known: the layers of the rig it was made from, whose pictures need not be read again. bringer: by layer, the outfit it comes from
        Dictionary<string, Layer> known; Dictionary<string, Part> bringer;
        /// <summary>Where something stands, such as "chains.hem" or "skins.outfit.options.gown", and the outfit that has brought it.</summary>
        internal readonly Dictionary<string, string> Origins = new Dictionary<string, string>();

        /// <summary>The names of the outfits that were added, the first one first.</summary>
        public IReadOnlyList<string> Outfits => parts.Select(p => p.Name).ToArray();

        /// <summary>A new rig: this one and an outfit file. images gives the pictures of the outfit, as for Load. The problems of the outfit are in Issues, with the name of the outfit before their place.
        /// This only reads the rig, so another thread can do it while the figure is moving. Skel.Swap then goes on with the new rig.</summary>
        public Rig With(string outfit, Func<string, AlphaImage> images, bool cut = false) => With(outfit, (image, _) => images(image), cut);
        internal Rig With(string outfit, Func<string, string, AlphaImage> images, bool cut) => Joined(parts.Append(new Part { Json = outfit, Images = images, Cut = cut }));

        /// <summary>A new rig: this one without an outfit that was added. It has errors if another outfit needs something from that one.</summary>
        public Rig Without(string outfit)
        {
            if (!parts.Any(p => p.Name == outfit)) throw new ArgumentException($"no outfit named \"{outfit}\" is loaded. {(parts.Length == 0 ? "there is none" : Names.Hint(outfit ?? "", Outfits) ?? "loaded: " + string.Join(", ", Outfits))}");
            return Joined(parts.Where(p => p.Name != outfit));
        }

        Rig Joined(IEnumerable<Part> all)
        {
            if (!Ok) throw new InvalidOperationException("the rig has errors:\n" + string.Join("\n", Issues));
            var r = new Rig { text = text, cut = cut, known = Layers.ToDictionary(l => l.Name), bringer = new Dictionary<string, Part>() };
            var doc = (JObj)Json.Parse(text); r.fine = Gathered(doc); bool whole = true; foreach (var p in all) whole &= r.Join(doc, p);
            if (whole) r.Read(new Node(doc, "", r.Issues), null); return r;
        }

        // ---- putting the documents together ----

        static JObj Section(JObj doc, string name)
        {
            if (doc.Map.TryGetValue(name, out var v) && v is JObj o) return o;
            if (!doc.Map.ContainsKey(name)) doc.Keys.Add(name); o = new JObj(); doc.Map[name] = o; return o;
        }
        static JObj Inside(JObj o, string key) { o.Map.TryGetValue(key, out var v); return (v is Placed p ? p.V : v) as JObj; }

        /// <summary>The names of the layers, or bones, that a value names: a list of them, or an object with a field for each.</summary>
        static IEnumerable<(string name, Node at)> Named(Node n)
        {
            if (n.IsStr) return new[] { ((string)n.V, n) };
            return n.IsArr ? n.Items().Where(i => i.IsStr).Select(i => ((string)i.V, i)) : n.IsObj ? n.Fields().Select(f => (f.Key, f.Value)) : new (string, Node)[0];
        }
        static Node Shown(Node option) => option.IsArr ? option : option["show"];
        static readonly string[] Movers = { "bones", "helpers", "chains", "ik", "paths" };

        /// <summary>Adds an outfit to the document. False when so little of it can be read that there is no use in going on.</summary>
        bool Join(JObj doc, Part p)
        {
            object v; const string Unnamed = "outfit";
            try { v = Json.Parse(p.Json ?? ""); } catch (FormatException e) { Issues.Add(new Issue { Level = "error", Path = Unnamed, Message = "not valid JSON: " + e.Message }); return false; }
            var mine = new List<Issue>(); var root = new Node(v, "", mine); bool whole = Add(doc, p, root);
            string front = p.Name ?? Unnamed; foreach (var i in mine) { i.Path = i.Path == "" ? front : front + ": " + i.Path; Issues.Add(i); }
            return whole;
        }

        bool Add(JObj doc, Part p, Node root)
        {
            if (!root.IsObj) { root.Error("an outfit file must be an object"); return false; }
            var version = root["wooraOutfit"]; if (!version.Exists) { version.Error("this is not an outfit file", root["woora"].Exists ? "it is a whole rig, which is loaded by itself" : "an outfit file starts with \"wooraOutfit\": 1"); return false; }
            if (version.Num(0) != 1) version.Error("format version must be 1");
            var at = root["name"]; string name = at.Str();
            if (name == null) { if (!at.Exists) at.Error("name is required", "the game takes the outfit off again by its name"); return false; }
            if (name.Length == 0 || name.IndexOfAny(new[] { '.', ':', '/', '\\' }) >= 0) { at.Error($"name \"{name}\" must not be empty or contain a dot, a colon or a slash"); return false; }
            p.Name = name; if (Array.Exists(parts, o => o.Name == name)) { at.Error($"an outfit named \"{name}\" is loaded already", "take it off before loading it again"); return false; }
            var gathered = Gathered(root.V); foreach (var l in root["layers"].IsArr ? root["layers"].Items() : new List<Node>()) if (l["name"].V is string cloth && gathered.Contains(cloth) && !known.ContainsKey(cloth)) fine.Add(cloth); // the mesh of what is there stays
            parts = parts.Append(p).ToArray(); string front = name + ": "; root["images"].Str(); root["notes"].Str();
            void Put(JObj to, string key, Node n, string place) { to.Keys.Add(key); to.Map[key] = new Placed { V = n.V, Path = front + n.Path }; Origins[place] = name; }

            // what is there, and what of it comes and goes with clothes or faces already
            var there = new Node(doc, "", new List<Issue>()); HashSet<string> Set(IEnumerable<string> s) => new HashSet<string>(s); IEnumerable<string> Keys(Node all, string section) => all[section].Fields().Select(f => f.Key);
            var options = new[] { "skins", "faces" }.SelectMany(s => there[s].Fields()).SelectMany(g => g.Value["options"].Fields()).Select(o => o.Value).ToList();
            var layers = Set(there["layers"].Items().Select(l => l["name"].Str())); var worn = Set(options.SelectMany(o => Named(Shown(o))).Select(n => n.name));
            var movers = Set(Movers.SelectMany(s => Keys(there, s))); var brought = Set(options.Where(o => o.IsObj).SelectMany(o => Named(o["with"])).Select(n => n.name));
            var ownLayers = Set(root["layers"].IsArr ? root["layers"].Items().Select(l => l["name"].V as string) : new string[0]); var ownMovers = Set(Movers.Where(s => root[s].IsObj).SelectMany(s => Keys(root, s)));
            void Only(Node n, HashSet<string> theirs, HashSet<string> own, string what) { foreach (var (s, i) in Named(n)) if (theirs.Contains(s) && !own.Contains(s)) i.Error($"\"{s}\" is not part of this outfit", $"an outfit changes only {what} of its own, so that the rest of the figure stays as it is"); }

            foreach (var (section, onLayers, onBones) in Sections)
            {
                foreach (var f in root[section].Fields())
                {
                    var to = Section(doc, section); if (to.Map.ContainsKey(f.Key)) { f.Value.Error($"\"{f.Key}\" is there already", "an outfit adds to a rig and cannot change what is in it. Choose another name"); continue; }
                    if (f.Value.IsObj) { foreach (var k in onLayers.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)) Only(f.Value[k], layers, ownLayers, "layers"); foreach (var k in onBones.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)) Only(f.Value[k], movers, ownMovers, "bones and chains"); }
                    Put(to, f.Key, f.Value, section + "." + f.Key);
                }
                root[section].Done();
            }

            var list = doc.Map.TryGetValue("layers", out var old) ? old as List<object> : null; if (list == null) { list = new List<object>(); if (!doc.Map.ContainsKey("layers")) doc.Keys.Add("layers"); doc.Map["layers"] = list; }
            foreach (var l in root["layers"].Items())
            {
                list.Add(new Placed { V = l.V, Path = front + l.Path }); _ = l["behind"]; _ = l["front"]; // PlaceLayers reads these two
                if (l["name"].V is string s && !layers.Contains(s) && !bringer.ContainsKey(s)) { bringer[s] = p; Origins["layers." + s] = name; }
            }

            foreach (var section in new[] { "skins", "faces" })
            {
                foreach (var g in root[section].Fields())
                {
                    var to = Section(doc, section); string place = section + "." + g.Key; var n = g.Value; var has = Inside(to, g.Key);
                    foreach (var o in n["options"].Fields())
                    {
                        foreach (var (s, i) in Named(Shown(o.Value))) if (layers.Contains(s) && !ownLayers.Contains(s) && !worn.Contains(s)) i.Error($"\"{s}\" is always visible in the rig", "named here, it would be hidden whenever something else is worn. Leave it out");
                        if (o.Value.IsObj) foreach (var (s, i) in Named(o.Value["with"])) if (movers.Contains(s) && !ownMovers.Contains(s) && !brought.Contains(s)) i.Error($"\"{s}\" always moves in the rig", "named here, it would stand still whenever something else is worn. Leave it out");
                    }
                    if (has == null) { Put(to, g.Key, n, place); continue; }

                    // more options for a group that is there. The file cannot know of a group from another outfit, so what it says about one of those gives way
                    if (!(to.Map[g.Key] is Placed)) foreach (var k in new[] { "default", "fade", "blink" }) if (n.V is JObj said && said.Map.ContainsKey(k)) n[k].Error($"\"{g.Key}\" is a group of the rig, which says this itself", "give only the options to add");
                    _ = n["default"].Str(); if (section == "faces") { n["fade"].Num(0); n["blink"].Str(); }
                    if (!n["options"].Exists) n["options"].Error("options is required: what to add to the group");
                    var into = Section(has, "options");
                    foreach (var o in n["options"].Fields())
                        if (into.Map.ContainsKey(o.Key)) o.Value.Error($"\"{g.Key}\" has an option \"{o.Key}\" already", "an outfit adds to a rig and cannot change what is in it. Choose another name");
                        else if (section == "faces" && o.Key == FaceGroup.Neutral) o.Value.Error("\"neutral\" is the picture as drawn in this group", "choose another name");
                        else Put(into, o.Key, o.Value, place + ".options." + o.Key);
                    n["options"].Done(); if (n.IsObj) n.Done();
                }
                root[section].Done();
            }
            foreach (var k in new[] { "woora", "canvas" }) if (((JObj)root.V).Map.ContainsKey(k)) root[k].Error($"{k} belongs to the rig", "leave it out: an outfit is drawn on the canvas of the rig");
            root.Done(); return true;
        }

        // ---- pictures ----

        AlphaImage Fetch(Layer l, Node n, Func<string, AlphaImage> images)
        {
            if (known == null) return Picture(l, n, images);
            bringer.TryGetValue(l.Name, out var p); l.Outfit = p?.Name;
            if (known.TryGetValue(l.Name, out var was))
            {
                Woora.Cell.Read(n, l.Image); l.Image = was.Image; l.File = was.File; l.Cell = was.Cell;
                return new AlphaImage { W = was.W, H = was.H, GridX = was.GridX, GridY = was.GridY, Filled = was.Filled, Solid = was.Solid };
            }
            bool own = cut; cut = p.Cut;
            try { return Picture(l, n, i => p.Images(i, l.Name)); }
            finally { cut = own; l.Image = InOutfit(p.Name, l.Image); l.File = InOutfit(p.Name, l.File); } // other outfits may have files of the same name
        }
        /// <summary>What a picture of an outfit is called in Layer.Image and Layer.File.</summary>
        public static string InOutfit(string outfit, string image) => outfit + ":" + image;

        /// <summary>A rig of nothing but the pictures in an outfit file, for Atlas.Pack, so that an outfit can be packed without the rig it is for.</summary>
        public static Rig Pictures(string outfit, Func<string, AlphaImage> images, bool cut = false)
        {
            var r = new Rig { cut = cut }; object v; try { v = Json.Parse(outfit); } catch (FormatException e) { r.Issues.Add(new Issue { Level = "error", Path = "", Message = "not valid JSON: " + e.Message }); return r; }
            var root = new Node(v, "", r.Issues); if (root["wooraOutfit"].Num(0) != 1) { root["wooraOutfit"].Error("this is not an outfit file", "an outfit file starts with \"wooraOutfit\": 1"); return r; }
            r.fine = Gathered(v); JObj Obj(params (string, object)[] all) { var o = new JObj(); foreach (var (k, x) in all) { o.Keys.Add(k); o.Map[k] = x; } return o; } object Point(double x, double y) => new List<object> { x, y };
            var names = root["layers"].Items().Select(l => l["name"].V as string).ToList(); var layers = new List<object>();
            foreach (var l in root["layers"].Items())
            {
                var o = Obj(("bind", "all"), ("at", Point(0, 0))); foreach (var k in new[] { "name", "image", "mesh", "grid", "cell", "cut" }) if (l[k].Exists) { o.Keys.Add(k); o.Map[k] = l[k].V; }
                if (Named(l["clip"].IsObj ? new Node(((JObj)l["clip"].V).Map.Values.FirstOrDefault(), "", r.Issues) : l["clip"]).Any(c => names.Contains(c.name))) { o.Keys.Add("clip"); o.Map["clip"] = l["clip"].V; } // the two go on one page
                layers.Add(o);
            }
            r.Read(new Node(Obj(("woora", 1.0), ("canvas", Point(1, 1)), ("images", root["images"].V), ("bones", Obj(("all", Obj(("at", Point(0, 0)))))), ("layers", layers)), "", r.Issues), images); return r;
        }

        // ---- the drawing order ----

        /// <summary>Each layer of an outfit next to the one that it names. They were read after those of the rig, so that the rig comes out as it is without them.</summary>
        void PlaceLayers()
        {
            if (bringer == null) return; var order = Layers.Where(l => !bringer.ContainsKey(l.Name)).ToList();
            foreach (var l in Layers.Where(l => bringer.ContainsKey(l.Name)))
            {
                var behind = l.Node["behind"]; var front = l.Node["front"]; var to = behind.Exists ? behind : front; Layer by = null;
                if (!to.Exists) l.Node.Error("behind or front is required: the layer of the rig to put this one next to", "\"front\": \"body\" is in front of the body");
                else if (behind.Exists && front.Exists) l.Node.Error("a layer goes behind or in front of one other layer, not both");
                else if (to.Str() is string name && (by = order.Find(x => x.Name == name)) == null)
                    to.Error(name == l.Name ? "a layer cannot be put next to itself" : Layers.Exists(x => x.Name == name) ? $"\"{name}\" comes further down in this file" : $"no layer named \"{name}\"", name != l.Name && Layers.Exists(x => x.Name == name) ? "write it before this one" : Names.Hint(name, order.Select(x => x.Name)));
                if (by == null) { order.Add(l); continue; }
                int at = order.IndexOf(by); if (front.Exists) for (at++; at < order.Count && Follows(order[at], by);) at++; // several at one place lie as they were written, from back to front
                l.Beside = by; order.Insert(at, l);
            }
            Layers.Clear(); Layers.AddRange(order); for (int i = 0; i < order.Count; i++) order[i].Index = i;
        }
        /// <summary>Whether a layer of an outfit was put next to this one, or next to one that was, and has not been moved by itself.</summary>
        static bool Follows(Layer l, Layer by, HashSet<int> moved = null) { for (; l != null; l = l.Beside) { if (l == by) return true; if (moved != null && moved.Contains(l.Index)) return false; } return false; }

        /// <summary>One move of an order key. Layers that outfits have put next to this one go along: the clip cannot know of them.</summary>
        void MoveLayer(List<int> order, int from, int by, bool front, HashSet<int> moved)
        {
            moved.Add(from); var l = Layers[from]; var to = Layers[by]; var own = Follows(to, l) ? new HashSet<int>(moved) { by } : moved; // put next to one of its own, it leaves that one where it is
            var group = order.Where(i => i == from || Follows(Layers[i], l, own)).ToList(); order.RemoveAll(group.Contains); int at = order.IndexOf(by);
            if (front) for (at++; at < order.Count && Follows(Layers[order[at]], to, moved);) at++;
            order.InsertRange(at, group);
        }
    }
}
