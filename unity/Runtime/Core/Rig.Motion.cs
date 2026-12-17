// What a key can change in a layer by itself, without a bone: where its picture is, how large, how it is turned and slanted, and its colours.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Woora
{
    public sealed partial class Rig
    {
        /// <summary>In the order of the channels, from Layer.MoveChannel on.</summary>
        public static readonly string[] MoveChannels = { "moveX", "moveY", "spin", "scaleX", "scaleY", "skew" };
        /// <summary>In the order of the channels, from Layer.ColorChannel on.</summary>
        public static readonly string[] ColorChannels = { "r", "g", "b", "glowR", "glowG", "glowB" };

        int LayerTargets(int at)
        {
            foreach (var l in Layers)
            {
                l.MoveChannel = at; foreach (var c in MoveChannels) Targets[l.Name + "." + c] = at++;
                l.ColorChannel = at; foreach (var c in ColorChannels) Targets[l.Name + "." + c] = at++;
            }
            return at;
        }

        /// <summary>"name.color" and "name.glow" stand for three channels each. Returns the first of them, or -1 for any other name.</summary>
        internal int ColorTarget(string name)
        {
            int dot = name.LastIndexOf('.'); if (dot < 0 || Targets.ContainsKey(name)) return -1; string what = name.Substring(dot + 1); if (what != "color" && what != "glow") return -1;
            var l = Layers.Find(x => x.Name == name.Substring(0, dot)); return l == null ? -1 : l.ColorChannel + (what == "glow" ? 3 : 0);
        }
        /// <summary>The values of the three channels from first on that give a colour "#rrggbb", or null when it is not one. A picture as drawn is white in color and black in glow.</summary>
        internal static float[] ColorValues(string s, bool glow)
        {
            if (s == null || s.Length != 7 || s[0] != '#' || !int.TryParse(s.Substring(1), System.Globalization.NumberStyles.AllowHexSpecifier, System.Globalization.CultureInfo.InvariantCulture, out int rgb)) return null;
            return new[] { rgb >> 16, rgb >> 8 & 255, rgb & 255 }.Select(v => v / 255f - (glow ? 0 : 1)).ToArray();
        }
        const string ColorHint = "a colour is \"#rrggbb\": \"#ffffff\" is as drawn for color, \"#000000\" for glow";

        /// <summary>One part of a track of colours: the same track with a number in the place of every colour. Problems are told with the first part only.</summary>
        Node ColorTrack(Node n, bool glow, int part)
        {
            var told = part == 0 ? Issues : new List<Issue>();
            object Value(object v, Node at) { var c = ColorValues(v as string, glow); if (c != null) return (double)c[part]; new Node(v, at.Path, told).Error("expected a colour", ColorHint); return 0.0; }
            object Pairs(Node list) { if (!list.IsArr) return list.V; return ((List<object>)list.V).Select((k, i) => { if (!(k is List<object> p) || p.Count < 2) return k; var o = new List<object>(p); o[1] = Value(p[1], new Node(k, $"{list.Path}[{i}]", told)); return (object)o; }).ToList(); }
            if (!n.IsObj) return new Node(Value(n.V, n), n.Path, told);
            var from = (JObj)n.V; var to = new JObj { Duplicate = from.Duplicate };
            foreach (string k in from.Keys)
            {
                var v = n[k]; object o = v.V; if (k == "base") o = Value(v.V, v); else if (k == "keys") o = Pairs(v);
                else if (k == "pulse" && v.IsObj) { var p = (JObj)v.V; var q = new JObj { Duplicate = p.Duplicate }; foreach (string i in p.Keys) { q.Keys.Add(i); q.Map[i] = i == "shape" ? Pairs(v[i]) : p.Map[i]; } o = q; }
                else if (k == "wave" || k == "noise") new Node(o, v.Path, told).Error($"{k} needs a number to swing around", "use it on one channel: " + string.Join(", ", ColorChannels.Skip(glow ? 3 : 0).Take(3)));
                to.Keys.Add(k); to.Map[k] = o;
            }
            return new Node(to, n.Path, told);
        }
    }

    public sealed partial class Skel
    {
        /// <summary>Hold the colour of a layer: Set("cheeks.color", "#ff9090") multiplies it, Set("body.glow", "#ffffff") adds to it. null releases it.</summary>
        public void Set(string name, string color)
        {
            int at = Rig.ColorTarget(name); if (at < 0) throw new ArgumentException($"\"{name}\" is not a colour: name a layer, as in \"{Rig.Layers[0].Name}.color\" or \"{Rig.Layers[0].Name}.glow\"");
            var v = color == null ? new float[3] : Rig.ColorValues(color, name.EndsWith(".glow")) ?? throw new ArgumentException($"\"{color}\" is not a colour: write \"#rrggbb\""); for (int i = 0; i < 3; i++) manual[at + i] = v[i];
        }

        /// <summary>What the colours of a layer are multiplied with, and what is added to them then. All from 0 to 1; 1, 1, 1 and 0, 0, 0 leave it as drawn.</summary>
        public void Colors(Layer l, out float r, out float g, out float b, out float glowR, out float glowG, out float glowB)
        {
            int c = l.ColorChannel; r = Part(1 + Channels[c]); g = Part(1 + Channels[c + 1]); b = Part(1 + Channels[c + 2]); glowR = Part(Channels[c + 3]); glowG = Part(Channels[c + 4]); glowB = Part(Channels[c + 5]);
        }
        static float Part(float v) => Math.Min(1, Math.Max(0, v));

        /// <summary>The layer's own movement in the picture, before lattices and bones. False when it has none now.</summary>
        public bool Motion(Layer l, out Mat m)
        {
            m = default; int c = l.MoveChannel; float x = Channels[c], y = Channels[c + 1], spin = Channels[c + 2], sx = Channels[c + 3], sy = Channels[c + 4], skew = Channels[c + 5];
            if (x == 0 && y == 0 && spin == 0 && sx == 0 && sy == 0 && skew == 0) { m.A = m.D = 1; return false; }
            const float Rad = MathF.PI / 180; float s = MathF.Sin(spin * Rad), k = MathF.Cos(spin * Rad), lean = -MathF.Tan(Math.Min(80, Math.Max(-80, skew)) * Rad); sx++; sy++; // scaled, then slanted, then turned
            m.A = k * sx; m.B = s * sx; m.C = (k * lean - s) * sy; m.D = (s * lean + k) * sy; m.Tx = l.PivotX + x - m.A * l.PivotX - m.C * l.PivotY; m.Ty = l.PivotY + y - m.B * l.PivotX - m.D * l.PivotY; return true;
        }
    }
}
