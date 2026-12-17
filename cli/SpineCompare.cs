// Holds a finished rig, as a player reads it, against the Spine figure that it was made from.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Woora.Cli
{
    static partial class Spine
    {
        internal sealed partial class Maker
        {
            const int Looked = 60;                                           // moments of each clip, none of them one that keys were made from

            Map Compare(Rig rig)
            {
                double worst = 0, sum = 0, alpha = 0, tint = 0, worstRest = 0; long count = 0; string where = "", whereAlpha = "", whereTint = ""; var byClip = new Map(); var orders = new HashSet<string>(); var unseen = new HashSet<string>(); double byThis = 0; var layers = rig.Layers.ToDictionary(l => l.Name);
                foreach (var skin in d.Skins.Where(s => s.Name != "default").Select(s => s.Name).Prepend(null))
                {
                    var pose = new Pose(d, skin == null ? new string[0] : new[] { skin }); var s = new Skel(rig); foreach (var g in rig.SkinGroups) s.Wear(g.Name, null); if (skin != null) s.Wear(wear[skin].group, wear[skin].option); string on = skin == null ? "" : $", wearing {skin}";
                    byThis = 0; pose.Set(null, 0); s.Update(0); Look("the setup pose" + on); worstRest = Math.Max(worstRest, byThis);
                    foreach (var a in d.Anims)
                    {
                        s.Play(named[a]); byThis = 0; var (m, length, _) = times[a];
                        for (int i = 0; i < Looked; i++) { double t = length * (i + 0.37) / Looked; while (m.Jumps.Any(j => j >= t && j - t < 3 * Just || j < t && t - j < 2 * Just)) t += Just; if (t >= length) continue; pose.Set(a, t); s.Seek(0, (float)t); s.Update(0); Look($"{a.Name} at {t:0.###} s{on}"); }
                        int k = byClip.FindIndex(p => p.key == a.Name); if (k < 0) byClip.Put(a.Name, byThis); else byClip[k] = (a.Name, Math.Max(byThis, (double)byClip[k].value));
                    }
                    void Look(string at)
                    {
                        var want = new List<int>(); // slots that show something, from back to front
                        foreach (int slot in pose.Order ?? Enumerable.Range(0, d.Slots.Count).ToArray())
                        {
                            var att = pose.Find(slot, pose.Shown[slot]); var shade = att == null ? null : Shade(att, pose.Color[slot]); bool shows = att != null && shade[3] > Shown;
                            foreach (var p in parts.Where(p => p.A.Slot == slot))
                            {
                                if (p.Mask) { if (att == p.A) Far(p, layers[p.Looks[0].Layer]); else if (p.Opened != null && (skin == null || p.A.Skin == "default" || p.A.Skin == skin)) Covers(p, layers[p.Looks[0].Layer]); continue; } double has = 0;
                                foreach (var k in p.Looks)
                                {
                                    var l = layers[k.Layer]; double v = s.Alpha(l); has += v * k.Alpha; if (v <= Shown || p.A != att || !shows) continue; Far(p, l); s.Colors(l, out float r, out float g, out float b, out float gr, out float gg, out float gb); var scale = new[] { r, g, b }; var glow = new[] { gr, gg, gb };
                                    for (int i = 0; i < 3; i++) { double dark = scale[i] * k.Dark[i] + glow[i], light = scale[i] * k.Light[i] + glow[i], e = Math.Max(Math.Abs(dark - shade[4 + i]), Math.Abs(light - shade[i])); if (e > tint) { tint = e; whereTint = $"{at}, {k.Layer}"; } }
                                }
                                double miss = Math.Abs(has - (p.A == att ? shade[3] : 0)); if (miss > alpha) { alpha = miss; whereAlpha = $"{at}, {p.Looks[0].Layer}"; } if (p.A == att && shows) want.Add(slot);
                            }
                        }
                        var of = parts.Where(p => !p.Mask).SelectMany(p => p.Looks.Select(k => (k.Layer, p.A.Slot))).ToDictionary(q => q.Layer, q => q.Slot); var got = s.DrawOrder.Select(i => rig.Layers[i]).Where(l => of.ContainsKey(l.Name) && s.Alpha(l) > 0.02).Select(l => of[l.Name]).ToList(); if (!want.Where(got.Contains).SequenceEqual(got.Where(want.Contains).Distinct())) orders.Add(at);
                        void Far(Part p, Layer l)
                        {
                            var w = Canvas(pose.Points(p.A)); var v = s.Vertices(l);
                            for (int i = 0; i < v.Length; i += 2) { double e = Math.Sqrt(Sq(v[i] - w[i]) + Sq(v[i + 1] - w[i + 1])); sum += e; count++; byThis = Math.Max(byThis, e); if (e > worst) { worst = e; where = $"{at}, {l.Name}"; } }
                        }
                        // a mask that is off must leave the whole canvas free
                        void Covers(Part p, Layer l)
                        {
                            var v = s.Vertices(l); foreach (var (x, y) in new[] { (0, 0), (c.W, 0), (c.W, c.H), (0, c.H), (c.W / 2, c.H / 2) })
                            {
                                bool inside = false; for (int t = 0; t < l.Tris.Length && !inside; t += 3) { double S(int i, int j) { int a = 2 * l.Tris[t + i], b = 2 * l.Tris[t + j]; return ((double)v[b] - v[a]) * (y - v[a + 1]) - ((double)v[b + 1] - v[a + 1]) * (x - v[a]); } double e = S(0, 1), f = S(1, 2), g = S(2, 0); inside = e >= 0 && f >= 0 && g >= 0 || e <= 0 && f <= 0 && g <= 0; }
                                if (!inside) unseen.Add($"{at}, {l.Name}");
                            }
                        }
                    }
                }
                var r = new Map().Put("farthest", (float)worst).Put("where", where).Put("mean", (float)(sum / Math.Max(1, count))).Put("atRest", (float)worstRest).Put("alpha", (float)alpha); if (alpha > 0.01) r.Put("alphaAt", whereAlpha); r.Put("colour", (float)tint); if (tint > 0.01) r.Put("colourAt", whereTint);
                if (orders.Count > 0) r.Put("drawingOrderDiffers", orders.Take(5).ToArray()); if (unseen.Count > 0) r.Put("cutByAMaskThatIsOff", unseen.Take(5).ToArray()); r.Put("clips", byClip.OrderByDescending(p => (double)p.value).Take(12).Select(p => $"{p.key} {(double)p.value:0.###}").ToArray()); return r;
            }
        }
    }
}
