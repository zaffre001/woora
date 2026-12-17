// Meshes written in the rig vertex by vertex, as other programs make them, instead of the grid that is made from the alpha.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Woora
{
    public sealed partial class Rig
    {
        public const int MaxMeshPoints = 20000;

        sealed class Mesh { public float[] Points, Uv; public int[] Tris; public int[] BoneIx; public float[] Weight; }

        /// <summary>A flat list of finite numbers, or null when missing or wrong.</summary>
        static float[] Flat(Node n, string what)
        {
            if (!(n.V is List<object> a)) { if (n.Exists) n.Error($"expected {what}"); return null; }
            var r = new float[a.Count];
            for (int i = 0; i < r.Length; i++) { if (!(a[i] is double d) || !(Math.Abs(d) <= 1e9)) { n.Error($"expected {what}, and number {i + 1} is not one"); return null; } r[i] = (float)d; }
            return r;
        }

        /// <summary>{ points, uv, triangles, bones, weights }. Null when something is wrong with it.</summary>
        Mesh ReadMesh(Node n, bool bound)
        {
            int errors = Issues.Count(i => i.Level == "error"); var m = new Mesh();
            foreach (var k in new[] { "points", "triangles" }) if (!n[k].Exists) n[k].Error($"{k} is required", k == "points" ? "[x, y, x, y, ...]: where each vertex is in the canvas" : "[a, b, c, ...]: three numbers of vertices for each triangle, counted from 0");
            m.Points = Flat(n["points"], "a list of numbers [x, y, x, y, ...]") ?? new float[0]; m.Uv = Flat(n["uv"], "a list of numbers [x, y, x, y, ...]"); var t = Flat(n["triangles"], "a list of vertex numbers") ?? new float[0];
            int count = m.Points.Length / 2;
            if (m.Points.Length % 2 != 0) n["points"].Error($"expected pairs of x and y, got {m.Points.Length} numbers");
            if (count > MaxMeshPoints) n["points"].Error($"{count} vertices are too many", $"a layer has up to {MaxMeshPoints}");
            if (m.Uv != null && m.Uv.Length != m.Points.Length) n["uv"].Error($"expected one place of the picture for each vertex, {m.Points.Length} numbers, got {m.Uv.Length}");
            if (t.Length % 3 != 0) n["triangles"].Error($"expected three numbers for each triangle, got {t.Length}");
            foreach (float v in t) if (v != MathF.Floor(v) || v < 0 || v >= count) { n["triangles"].Error($"there is no vertex {v}", $"vertices are counted from 0 to {count - 1}"); break; }
            m.Tris = t.Select(v => (int)v).ToArray();

            var bones = n["bones"]; var weights = n["weights"];
            if (bones.Exists != weights.Exists) (bones.Exists ? weights : bones).Error("bones and weights go together", "\"bones\": [\"hip\", \"leg\"], \"weights\": [[0, 1], [0, 0.4, 1, 0.6], ...]");
            else if (bones.Exists)
            {
                if (bound) weights.Error("weights say what carries the layer, so it cannot have a bind too", "leave out one of them");
                var ix = bones.Items().Select(b => { string s = b.Str(); int i = Bones.FindIndex(x => x.Name == s); if (i < 0) b.Error(s == null ? "a bone name is required" : $"no bone named \"{s}\"", s == null ? null : Names.Hint(s, Bones.Select(x => x.Name))); return Math.Max(0, i); }).ToArray();
                var items = weights.Items(); m.BoneIx = new int[4 * count]; m.Weight = new float[4 * count];
                if (items.Count != count && weights.IsArr) weights.Error($"expected one list for each vertex, {count}, got {items.Count}");
                for (int i = 0; i < Math.Min(count, items.Count); i++)
                {
                    var w = Flat(items[i], "[number of the bone in bones, share, ...]"); if (w == null) { if (!items[i].Exists) items[i].Error("[number of the bone in bones, share, ...] is required"); continue; }
                    if (w.Length == 0 || w.Length > 8 || w.Length % 2 != 0) { items[i].Error("expected one to four pairs [number of the bone in bones, share, ...]"); continue; }
                    float sum = 0; bool bad = false;
                    for (int k = 0; k < w.Length; k += 2) { if (w[k] != MathF.Floor(w[k]) || w[k] < 0 || w[k] >= ix.Length) { items[i].Error($"there is no bone {w[k]}", $"bones has {ix.Length}, counted from 0"); bad = true; break; } if (w[k + 1] < 0) { items[i].Error("a share cannot be negative"); bad = true; break; } sum += w[k + 1]; }
                    if (bad) continue; if (!(sum > 1e-6f)) { items[i].Error("the shares add up to 0"); continue; }
                    int o = 4 * i; foreach (int k in Enumerable.Range(0, w.Length / 2).Where(k => w[2 * k + 1] > 0).OrderByDescending(k => w[2 * k + 1])) { m.BoneIx[o] = ix[(int)w[2 * k]]; m.Weight[o++] = w[2 * k + 1] / sum; }
                }
            }
            n.Done(); return Issues.Count(i => i.Level == "error") > errors ? null : m;
        }

        /// <summary>A form whose looks are written vertex by vertex: { at, vertices: { layer: [dx, dy, ...] }, set: { "layer.alpha": -1 } }.</summary>
        void ReadTable(Node n, Form form, int wide, int errors)
        {
            foreach (var k in new[] { "layers", "points", "bones", "radius", "mirror" }) if (n[k].Exists) n[k].Error($"{k} does not go together with keys that have vertices or set", "write them in a form of their own, forms add up");
            var keys = new List<FormKey>(); var layers = new List<Layer>(); var channels = new List<int>();
            foreach (var k in n["keys"].Items())
            {
                var at = k["at"]; var a = ReadAt(at, form, wide); var key = new FormKey { At = k, Table = new Dictionary<Layer, float[]>(), Set = new Dictionary<int, float>() };
                if (!k["vertices"].Exists && !k["set"].Exists) k.Error("vertices or set is required", "{ \"at\": 1, \"vertices\": { \"face\": [dx, dy, ...] } }, with { } for a look in which nothing moves");
                foreach (var f in k["vertices"].Fields())
                {
                    var l = ShapeLayer(f.Key, f.Value); var d = Flat(f.Value, "how far each vertex goes [dx, dy, dx, dy, ...]"); if (!f.Value.Exists) f.Value.Error("how far each vertex goes [dx, dy, dx, dy, ...] is required"); if (l == null || d == null || l.Filled == null) continue;
                    if (!l.Written) { f.Value.Error($"the mesh of layer \"{l.Name}\" is made from its picture, so its vertices have no fixed order", "give the layer a written mesh, or use points and move"); continue; }
                    if (d.Length != 2 * l.Count) { f.Value.Error($"layer \"{l.Name}\" has {l.Count} vertices, which takes {2 * l.Count} numbers, got {d.Length}"); continue; }
                    key.Table[l] = d; if (!layers.Contains(l)) layers.Add(l);
                }
                k["vertices"].Done();
                foreach (var f in k["set"].Fields())
                {
                    int c = ColorTarget(f.Key); if (c >= 0) { var v = ColorValues(f.Value.Str(), f.Key.EndsWith(".glow")); if (v == null) f.Value.Error("expected a colour", ColorHint); else for (int i = 0; i < 3; i++) Put(c + i, v[i]); continue; }
                    int t = Target(f.Key, f.Value); float x = f.Value.Num(0); if (t < 0) continue;
                    if (!Layers.Any(l => l.AlphaChannel == t || t >= l.MoveChannel && t < l.MoveChannel + MoveChannels.Length || t >= l.ColorChannel && t < l.ColorChannel + ColorChannels.Length)) f.Value.Error($"a form sets channels of layers only, and \"{f.Key}\" is not one", "use a control to drive it"); else Put(t, x);
                }
                void Put(int c, float v) { key.Set[c] = v; if (!channels.Contains(c)) channels.Add(c); }
                k["set"].Done(); k.Done(); if (a == null) continue; key.A = a[0]; key.B = wide == 2 ? a[1] : 0;
                if (key.A == 0 && key.B == 0) { at.Error("at 0 is the picture as drawn", "change the mesh, or give a value other than 0"); continue; }
                var twin = keys.Find(o => o.A == key.A && o.B == key.B); if (twin != null) { at.Error($"{twin.At.Path} is for the same values"); continue; } keys.Add(key); InRange(at, a, form, wide);
            }
            n.Done(); float[] Stops(Func<FormKey, float> of) => keys.Select(of).Append(0).Distinct().OrderBy(v => v).ToArray();
            form.Stops = new[] { Stops(k => k.A), Stops(k => k.B) }; int nodes = form.Stops[0].Length * form.Stops[1].Length;
            if (nodes > MaxFormNodes) n["keys"].Error($"{form.Stops[0].Length} x {form.Stops[1].Length} looks are too many", $"a form has up to {MaxFormNodes}, counting those that are put together from a row and a column");
            if (Issues.Count(i => i.Level == "error") > errors || keys.Count == 0) return;

            form.Nodes = new FormNode[nodes]; form.PointNames = new string[0]; form.Points = new float[0][]; form.PointMoves = new float[nodes][]; form.Index = Forms.Count; Forms.Add(form);
            foreach (var l in layers)
            {
                var none = new float[2 * l.Count]; var all = Fill(form, keys, k => k.Table.TryGetValue(l, out var d) ? d : none, none.Length);
                var at = Enumerable.Range(0, l.Count).Where(i => all.Any(m => m != null && Math.Abs(m[2 * i]) + Math.Abs(m[2 * i + 1]) > 1e-4f)).ToArray(); if (at.Length == 0) continue;
                l.Forms.Add(new FormUse { Form = form, At = at, Move = all.Select(m => m == null ? null : at.SelectMany(i => new[] { m[2 * i], m[2 * i + 1] }).ToArray()).ToArray() });
            }
            form.Sets = channels.ToArray(); if (form.Sets.Length > 0 || layers.Count == 0) form.SetTo = Fill(form, keys, k => form.Sets.Select(c => k.Set.TryGetValue(c, out float v) ? v : 0).ToArray(), form.Sets.Length);
        }

        /// <summary>Takes a written mesh for the layer instead of making one from the alpha.</summary>
        void UseMesh(Layer l, Mesh m, Bind held)
        {
            l.Written = true; l.GridX = l.GridY = 1; l.Filled = new[] { true }; l.Count = m.Points.Length / 2; l.Rest = m.Points; l.Tris = m.Tris; l.Uv = m.Uv;
            if (l.Uv == null) { l.Uv = new float[l.Rest.Length]; for (int i = 0; i < l.Count; i++) { l.Uv[2 * i] = l.Rest[2 * i] - l.X; l.Uv[2 * i + 1] = l.Rest[2 * i + 1] - l.Y; } }
            if (m.BoneIx == null) { BuildWeights(l.Rest, l.Depth, held, out l.BoneIx, out l.Weight, out l.Z); return; }
            l.BoneIx = m.BoneIx; l.Weight = m.Weight; l.Z = new float[4 * l.Count];
            for (int i = 0; i < l.Z.Length; i++) { var vol = l.Weight[i] > 0 ? Bones[l.BoneIx[i]].Volume : null; if (vol != null) l.Z[i] = l.Depth.At(vol, l.Rest[i / 4 * 2], l.Rest[i / 4 * 2 + 1]); }
        }
        /// <summary>The middle of a written mesh, for what a layer turns around.</summary>
        static void Middle(float[] p, out float x, out float y)
        {
            float x0 = float.MaxValue, y0 = x0, x1 = float.MinValue, y1 = x1; for (int i = 0; i < p.Length; i += 2) { x0 = Math.Min(x0, p[i]); x1 = Math.Max(x1, p[i]); y0 = Math.Min(y0, p[i + 1]); y1 = Math.Max(y1, p[i + 1]); }
            x = (x0 + x1) / 2; y = (y0 + y1) / 2;
        }
        /// <summary>How wide the cells of a written mesh are, about: as squares of the same number and area.</summary>
        static float Spacing(Layer l)
        {
            float area = 0; for (int t = 0; t < l.Tris.Length; t += 3) { int a = 2 * l.Tris[t], b = 2 * l.Tris[t + 1], c = 2 * l.Tris[t + 2]; area += Math.Abs((l.Rest[b] - l.Rest[a]) * (l.Rest[c + 1] - l.Rest[a + 1]) - (l.Rest[b + 1] - l.Rest[a + 1]) * (l.Rest[c] - l.Rest[a])); }
            return Math.Max(1, MathF.Sqrt(area / Math.Max(1, l.Tris.Length / 3)));
        }
    }
}
