// Welding: a layer, or a piece that has come off, stays on another layer where the two meet now, however both move and bend from then on.
using System;
using System.Collections.Generic;

namespace Woora
{
    public sealed partial class Skel
    {
        /// <summary>A place in a mesh: the corners of a triangle with a share for each.</summary>
        struct Spot { public int A, B, C; public float Wa, Wb, Wc; public float In(float[] p, int o) => Wa * p[2 * A + o] + Wb * p[2 * B + o] + Wc * p[2 * C + o]; }
        sealed class Anchor
        {
            public float Ax, Ay, Bx, By; /* where it is in both pictures */ public float OffX, OffY, TurnA, Turned; /* what lay between them, and how the layer below was turned, when they were welded */
            public Spot A, B; public bool There; public float PosX, PosY, ToX, ToY, Dx, Dy;
        }
        sealed class Weld1 { public string Layer, Onto; public Fall Piece; public float Fade, Reach, Share = 1; public bool Ending; public int OntoAt; public List<Anchor> At = new List<Anchor>(); }
        /// <summary>All that holds one layer, or one piece.</summary>
        sealed class Joint
        {
            public readonly List<(Weld1 weld, Anchor at)> At = new List<(Weld1, Anchor)>(); public Layer Layer; public Fall Piece; public int Seen; public bool Busy; public float Carry, Sin, Cos, Tx, Ty; public float[] Own;
            public readonly Dictionary<Layer, float[]> Pull = new Dictionary<Layer, float[]>();
        }
        /// <summary>A hand that has picked up a piece.</summary>
        sealed class Holding { public int Id; public Fall Piece; public float Qx, Qy, X, Y, OffX, OffY, Turn; }

        const int MostAnchors = 24;
        readonly List<Weld1> welds = new List<Weld1>(); readonly List<Joint> joints = new List<Joint>(); readonly List<Holding> holdings = new List<Holding>(); Joint[] jointOf = new Joint[0]; int welded;

        /// <summary>Welds a layer onto another where the two lie on one another now, or nearly touch. From then on the first goes where the second goes, with all that is clipped into it, and bends with it at the weld; what moves it by itself goes on as well.
        /// With a fade, only what lies that many canvas pixels from the weld follows, and the rest stays with its own bones: for two parts that meet at a seam. False when the two do not meet.</summary>
        public bool Weld(string layer, string onto, float fade = 0) => Weld(layer, onto, fade, null);
        /// <summary>Welds only along a seam: x, y pairs in canvas pixels, through the figure as it is now. The places nearest to it are joined.</summary>
        public bool Weld(string layer, string onto, float fade, float[] seam)
        {
            int b = LayerAt(layer), a = LayerAt(onto); if (!(fade >= 0 && fade < 1e6f)) throw new ArgumentException("a fade is a finite number, 0 or more");
            if (seam != null) { if (seam.Length < 2 || seam.Length % 2 != 0) throw new ArgumentException("a seam is made of places: x, y, x, y"); foreach (float f in seam) if (float.IsNaN(f) || float.IsInfinity(f)) throw new ArgumentException("a seam is made of finite numbers"); }
            if (Hangs(a, b, 0)) throw new ArgumentException($"\"{onto}\" itself follows \"{layer}\", so \"{layer}\" cannot be welded onto it");
            var w = new Weld1 { Layer = layer, Onto = onto, Fade = fade, Reach = fade > 0 ? fade : Math.Max(Rig.Width, Rig.Height) / 8f }; return Join(w, b, a, seam);
        }
        /// <summary>Welds the piece that a hand holds, see Pick, onto the layer that it covers most of; onto none of the named ones, False. Without names onto the layer that it was cut from. The hand is empty then.</summary>
        public bool Weld(int hand, params string[] onto)
        {
            var h = holdings.Find(x => x.Id == hand); if (h == null) return false; int b = LayerOf(h.Piece); if (b < 0) return false;
            var which = new List<int>(); if (onto == null || onto.Length == 0) which.Add(b); else foreach (var n in onto) which.Add(LayerAt(n));
            int best = -1, most = 0; foreach (int i in which) { int n = Meet(b, h.Piece.Slot, i).Count; if (n > most || best < 0) { most = n; best = i; } }
            var w = new Weld1 { Layer = Rig.Layers[b].Name, Onto = Rig.Layers[best].Name, Piece = h.Piece, Reach = Math.Max(Rig.Width, Rig.Height) / 8f }; if (!Join(w, b, best, null)) return false;
            holdings.Remove(h); return true;
        }

        /// <summary>Undoes the last weld, or all of them. A layer goes back to its place, and a piece falls. False when there is none.</summary>
        public bool Unweld(bool all = false)
        {
            bool any = false; for (int i = welds.Count - 1; i >= 0 && (all || !any); i--) if (!welds[i].Ending) { Part(welds[i]); any = true; } if (any) Rebind(); return any;
        }
        /// <summary>Undoes every weld that holds this layer, or pieces of it.</summary>
        public bool Unweld(string layer) { LayerAt(layer); bool any = false; for (int i = welds.Count - 1; i >= 0; i--) if (welds[i].Layer == layer && !welds[i].Ending) { Part(welds[i]); any = true; } if (any) Rebind(); return any; }
        /// <summary>How many welds hold.</summary>
        public int Welds { get { int n = 0; foreach (var w in welds) if (!w.Ending) n++; return n; } }

        void Part(Weld1 w) { w.Ending = true; if (w.Piece == null) return; welds.Remove(w); LetFall(w.Piece); }
        /// <summary>A piece falls on from where it is.</summary>
        void LetFall(Fall f)
        {
            var m = f.Now; f.Angle = MathF.Atan2(m.B, m.A); f.X = m.X(f.Px, f.Py) - f.Px; f.Y = m.Y(f.Px, f.Py) - f.Py; f.Vy = 0; f.Down = f.Still = f.Held = false;
        }
        /// <summary>Whether one layer goes where another goes.</summary>
        bool Hangs(int l, int on, int deep)
        {
            if (l == on) return true; if (deep > welds.Count + 1) return false; int clip = Rig.Layers[l].Outside ? -1 : Rig.Layers[l].Clip; if (clip >= 0 && Hangs(clip, on, deep + 1)) return true;
            foreach (var w in welds) if (w.Piece == null && !w.Ending && w.Layer == Rig.Layers[l].Name) { int i = Rig.Layers.FindIndex(x => x.Name == w.Onto); if (i >= 0 && Hangs(i, on, deep + 1)) return true; } return false;
        }
        int LayerOf(Fall f) { foreach (var l in Rig.Layers) for (int i = l.Count - l.Loose; i < l.Count; i++) if (l.BoneIx[4 * i] == f.Slot) return l.Index; return -1; }

        // ---- pieces in the hand ----

        /// <summary>Picks up a piece that has come off, at a place of the canvas or very near it. Gives a number for Drag, Turn, Drop and Weld, or 0 when no piece is there. In the hand it turns back to how it was when it was cut.</summary>
        public int Pick(float x, float y)
        {
            if (!(Math.Abs(x) < 1e6f && Math.Abs(y) < 1e6f)) throw new ArgumentException("a place is made of finite numbers"); float reach = 0.025f * Math.Max(Rig.Width, Rig.Height);
            for (int t = 0; t <= 24; t++)
            {
                float far = t == 0 ? 0 : reach * ((t - 1) / 8 + 1) / 3, a = (t - 1) % 8 * MathF.PI / 4, ox = far * MathF.Cos(a), oy = far * MathF.Sin(a);
                for (int k = order.Length - 1; k >= 0; k--)
                {
                    var l = Rig.Layers[order[k]]; if (l.Loose == 0 || Alpha(l) <= 0) continue; var p = Vertices(l);
                    foreach (var f in falls)
                    {
                        if (f.Held || !Find(l, p, x + ox, y + oy, f.Slot, out var s) || !Woora.Rig.Solid(l, s.In(l.Uv, 0), s.In(l.Uv, 1))) continue;
                        var h = new Holding { Id = ++lastHand, Piece = f, Qx = s.In(l.Rest, 0), Qy = s.In(l.Rest, 1), X = x + ox, Y = y + oy, OffX = ox, OffY = oy }; LetFall(f); f.Held = true; holdings.Add(h); return h.Id;
                    }
                }
            }
            return 0;
        }
        /// <summary>Turns a piece in the hand: to so many degrees clockwise from how it was when it was cut. It gets there in a moment.</summary>
        public bool Turn(int hand, float degrees) { var h = holdings.Find(x => x.Id == hand); if (h == null) return false; if (!(Math.Abs(degrees) < 1e6f)) throw new ArgumentException("an angle is a finite number"); h.Turn = degrees * (MathF.PI / 180); return true; }
        void StepHoldings(float dt)
        {
            foreach (var h in holdings)
            {
                var f = h.Piece; f.Angle += Wrapped(h.Turn - f.Angle) * Math.Min(1, 10 * dt); float s = MathF.Sin(f.Angle), c = MathF.Cos(f.Angle), x = h.Qx - f.Px, y = h.Qy - f.Py;
                f.X = h.X - (c * x - s * y) - f.Px; f.Y = h.Y - (s * x + c * y) - f.Py; Place(f);
            }
        }

        // ---- where two layers meet ----

        /// <summary>The triangle of a layer that a place lies in: of what holds on (slot -1), or of the piece in that slot.</summary>
        static bool Find(Layer l, float[] p, float x, float y, int slot, out Spot s)
        {
            s = default; int end = l.Count - l.Loose;
            for (int t = l.Tris.Length - 3; t >= 0; t -= 3)
            {
                int a = l.Tris[t], b = l.Tris[t + 1], c = l.Tris[t + 2]; if (a >= end != slot >= 0 || slot >= 0 && l.BoneIx[4 * a] != slot) continue;
                double ax = p[2 * a], ay = p[2 * a + 1], bx = p[2 * b] - ax, by = p[2 * b + 1] - ay, cx = p[2 * c] - ax, cy = p[2 * c + 1] - ay, d = bx * cy - by * cx; if (Math.Abs(d) < 1e-9) continue;
                double v = ((x - ax) * cy - (y - ay) * cx) / d, w = (bx * (y - ay) - by * (x - ax)) / d; if (v < -1e-4 || w < -1e-4 || v + w > 1.0001) continue;
                s = new Spot { A = a, B = b, C = c, Wa = (float)(1 - v - w), Wb = (float)v, Wc = (float)w }; return true;
            }
            return false;
        }
        /// <summary>Places of a layer where there is picture: corners and middles of its triangles.</summary>
        List<(float x, float y)> Places(Layer l, int slot)
        {
            var r = new List<(float, float)>(); var seen = new HashSet<int>(); var p = Vertices(l); int end = l.Count - l.Loose;
            for (int t = 0; t < l.Tris.Length; t += 3)
            {
                int a = l.Tris[t], b = l.Tris[t + 1], c = l.Tris[t + 2]; if (a >= end != slot >= 0 || slot >= 0 && l.BoneIx[4 * a] != slot) continue; const float T = 1 / 3f;
                Try(new Spot { A = a, B = b, C = c, Wa = T, Wb = T, Wc = T }); if (seen.Add(a)) Try(new Spot { A = a, Wa = 1 }); if (seen.Add(b)) Try(new Spot { A = b, Wa = 1 }); if (seen.Add(c)) Try(new Spot { A = c, Wa = 1 });
            }
            return r; void Try(Spot s) { if (Woora.Rig.Solid(l, s.In(l.Uv, 0), s.In(l.Uv, 1))) r.Add((s.In(p, 0), s.In(p, 1))); }
        }
        bool Covers(Layer l, int slot, (float x, float y) q) => Find(l, Vertices(l), q.x, q.y, slot, out var s) && Woora.Rig.Solid(l, s.In(l.Uv, 0), s.In(l.Uv, 1));
        /// <summary>Places that lie on both layers.</summary>
        List<(float x, float y)> Meet(int b, int slot, int a)
        {
            var lb = Rig.Layers[b]; var la = Rig.Layers[a]; var r = new List<(float x, float y)>(); foreach (var q in Places(lb, slot)) if (Covers(la, -1, q)) r.Add(q); foreach (var q in Places(la, -1)) if (Covers(lb, slot, q)) r.Add(q); return r;
        }

        bool Join(Weld1 w, int b, int a, float[] seam)
        {
            var lb = Rig.Layers[b]; var la = Rig.Layers[a]; int slot = w.Piece == null ? -1 : w.Piece.Slot; var pairs = new List<((float x, float y) a, (float x, float y) b)>();
            float Far((float x, float y) p, (float x, float y) q) => (p.x - q.x) * (p.x - q.x) + (p.y - q.y) * (p.y - q.y);
            if (seam != null)
            {
                float reach = 0.05f * Math.Max(Rig.Width, Rig.Height), all = 0; for (int i = 2; i < seam.Length; i += 2) all += MathF.Sqrt(Far((seam[i], seam[i + 1]), (seam[i - 2], seam[i - 1]))); var pa = Places(la, -1); var pb = Places(lb, slot); int n = all < 1 ? 1 : MostAnchors;
                for (int i = 0; i < n; i++)
                {
                    float left = n == 1 ? 0 : all * i / (n - 1); (float x, float y) q = (seam[0], seam[1]); for (int k = 2; k < seam.Length; k += 2) { float d = MathF.Sqrt(Far((seam[k], seam[k + 1]), (seam[k - 2], seam[k - 1]))); float u = d == 0 ? 0 : Math.Min(1, left / d); q = (seam[k - 2] + u * (seam[k] - seam[k - 2]), seam[k - 1] + u * (seam[k + 1] - seam[k - 1])); if (left <= d) break; left -= d; }
                    if (Close(la, -1, pa, q, out var x) && Close(lb, slot, pb, q, out var y)) pairs.Add((x, y));
                }
                bool Close(Layer l, int s, List<(float x, float y)> places, (float x, float y) q, out (float x, float y) at) { at = q; if (Covers(l, s, q)) return true; float best = reach * reach; bool any = false; foreach (var p in places) if (Far(p, q) < best) { best = Far(p, q); at = p; any = true; } return any; }
            }
            else
            {
                foreach (var q in Meet(b, slot, a)) pairs.Add((q, q));
                if (pairs.Count == 0) // they do not lie on one another, but may nearly touch
                {
                    float reach = 0.015f * Math.Max(Rig.Width, Rig.Height), best = reach * reach; var pa = Places(la, -1); var close = new List<((float x, float y) a, (float x, float y) b)>();
                    foreach (var q in Places(lb, slot)) { float d = reach * reach; (float x, float y) at = default; foreach (var p in pa) { float e = Far(p, q); if (e < d) { d = e; at = p; } } if (d < reach * reach) { close.Add((at, q)); best = Math.Min(best, d); } }
                    foreach (var p in close) if (Far(p.a, p.b) <= 4 * best + 1) pairs.Add(p);
                }
            }
            if (pairs.Count == 0) return false;
            // as far apart as can be, so that a few say how the weld bends
            var pick = new List<int>(); var gap = new float[pairs.Count]; for (int i = 0; i < gap.Length; i++) gap[i] = float.MaxValue; float mx = 0, my = 0; foreach (var p in pairs) { mx += p.b.x / pairs.Count; my += p.b.y / pairs.Count; }
            int next = 0; for (int i = 1; i < gap.Length; i++) if (Far(pairs[i].b, (mx, my)) > Far(pairs[next].b, (mx, my))) next = i;
            while (pick.Count < MostAnchors && gap[next] > 1) { pick.Add(next); for (int i = 0; i < gap.Length; i++) gap[i] = Math.Min(gap[i], Far(pairs[i].b, pairs[next].b)); for (int i = 0; i < gap.Length; i++) if (gap[i] > gap[next]) next = i; }
            float[] va = Vertices(la), vb = Vertices(lb);
            foreach (int i in pick)
            {
                var (p, q) = pairs[i]; if (!Find(la, va, p.x, p.y, -1, out var sa) || !Find(lb, vb, q.x, q.y, slot, out var sb)) continue;
                w.At.Add(new Anchor { Ax = sa.In(la.Rest, 0), Ay = sa.In(la.Rest, 1), Bx = sb.In(lb.Rest, 0), By = sb.In(lb.Rest, 1), OffX = q.x - p.x, OffY = q.y - p.y, TurnA = Turning(la.Rest, va, sa), Turned = Turning(la.Rest, va, sa) - (w.Piece == null ? Turning(lb.Rest, vb, sb) : w.Piece.Angle) });
            }
            if (w.At.Count == 0) return false;
            var was = jointOf.Length > b && w.Piece == null ? jointOf[b] : null; // more than one weld: what the others do to the layer is there already, and this one is told of the layer as it is by itself
            welds.Add(w); Rebind(); if (was != null) Settled(w, b); Refresh(); return true;
        }
        /// <summary>Takes the turn that other welds give a layer out of what a new one remembers.</summary>
        void Settled(Weld1 w, int b)
        {
            var j = jointOf[b]; if (j == null) return; Own(j); var l = j.Layer; foreach (var a in w.At) if (a.There) a.Turned = a.TurnA - Turning(l.Rest, Now3(l, j.Own, a.B), new Spot { A = 0, B = 1, C = 2 }, a.B);
        }

        /// <summary>How far a triangle has turned from how it was drawn.</summary>
        static float Turning(float[] rest, float[] p, Spot s) => Turning(rest, p, s, s);
        static float Turning(float[] rest, float[] p, Spot s, Spot r)
        {
            if (s.A == s.B) return 0; float ax = rest[2 * r.B] - rest[2 * r.A], ay = rest[2 * r.B + 1] - rest[2 * r.A + 1], bx = rest[2 * r.C] - rest[2 * r.A], by = rest[2 * r.C + 1] - rest[2 * r.A + 1], d = ax * by - ay * bx; if (Math.Abs(d) < 1e-6f) return 0;
            float ux = p[2 * s.B] - p[2 * s.A], uy = p[2 * s.B + 1] - p[2 * s.A + 1], vx = p[2 * s.C] - p[2 * s.A], vy = p[2 * s.C + 1] - p[2 * s.A + 1]; // as a matrix from the picture
            float A = (ux * by - vx * ay) / d, C = (vx * ax - ux * bx) / d, B = (uy * by - vy * ay) / d, D = (vy * ax - uy * bx) / d; return MathF.Atan2(B - C, A + D);
        }

        // ---- following ----

        /// <summary>Finds the welds again by the names of their layers, after anything has changed.</summary>
        void BindWelds()
        {
            for (int i = holdings.Count - 1; i >= 0; i--) if (!falls.Contains(holdings[i].Piece)) holdings.RemoveAt(i);
            joints.Clear(); if (jointOf.Length != Rig.Layers.Count) jointOf = new Joint[Rig.Layers.Count]; else Array.Clear(jointOf, 0, jointOf.Length); if (welds.Count == 0) return;
            for (int i = welds.Count - 1; i >= 0; i--)
            {
                var w = welds[i]; if (w.Piece != null && !falls.Contains(w.Piece)) { welds.RemoveAt(i); continue; }
                int b = Rig.Layers.FindIndex(l => l.Name == w.Layer), a = Rig.Layers.FindIndex(l => l.Name == w.Onto); bool any = false; w.OntoAt = a;
                foreach (var n in w.At) { n.There = a >= 0 && b >= 0 && Find(Rig.Layers[a], Rig.Layers[a].Rest, n.Ax, n.Ay, -1, out n.A) && (w.Piece != null || Find(Rig.Layers[b], Rig.Layers[b].Rest, n.Bx, n.By, -1, out n.B)); any |= n.There; }
                if (a < 0 || b < 0 || w.Piece != null && !any) { welds.RemoveAt(i); if (w.Piece != null) LetFall(w.Piece); } // the place was cut off, or went with its outfit
            }
            foreach (var w in welds)
            {
                if (!w.At.Exists(n => n.There)) continue; int b = Rig.Layers.FindIndex(l => l.Name == w.Layer); var j = w.Piece != null ? joints.Find(x => x.Piece == w.Piece) : jointOf[b];
                if (j == null) { j = new Joint { Layer = Rig.Layers[b], Piece = w.Piece, Seen = -1 }; joints.Add(j); if (w.Piece == null) jointOf[b] = j; else w.Piece.Held = true; }
                foreach (var n in w.At) if (n.There) j.At.Add((w, n));
            }
            foreach (var l in Rig.Layers) if (l.Clip >= 0 && !l.Outside && jointOf[l.Index] == null) jointOf[l.Index] = jointOf[l.Clip];
            foreach (var j in joints) if (j.Piece == null) j.Own = new float[2 * j.Layer.Count]; for (int i = 0; i < dirty.Length; i++) dirty[i] = true; welded++;
        }

        void StepWelds()
        {
            bool gone = false; foreach (var w in welds) if (w.Ending) { w.Share -= Step / 0.3f; gone |= w.Share <= 0; } if (gone) { welds.RemoveAll(w => w.Share <= 0); Rebind(); }
        }

        /// <summary>The layer as it would be without its welds, where it is asked for: filled once for each pose.</summary>
        void Own(Joint j) { var p = BeforeWeld(j.Layer, j.Own); if (p != j.Own) Array.Copy(p, j.Own, j.Own.Length); }
        readonly float[] three = new float[6];
        float[] Now3(Layer l, float[] own, Spot s) { At(s.A, 0); At(s.B, 2); At(s.C, 4); return three; void At(int i, int o) => SkinOne(l, own, i, out three[o], out three[o + 1]); }

        /// <summary>Where a joint takes what it holds: first as one stiff body, and then each anchor for what is left.</summary>
        void Follow(Joint j)
        {
            if (j.Seen == welded) return; j.Seen = welded; if (j.Piece == null) Own(j); j.Carry = 0; float all = 0, bx = 0, by = 0, tx = 0, ty = 0;
            float own = 0.02f * Math.Max(Rig.Width, Rig.Height), cross = 0, dot = 0; own *= own;
            foreach (var (w, n) in j.At)
            {
                var a = Rig.Layers[w.OntoAt]; var p = Vertices(a); float turn = Turning(a.Rest, p, n.A), by0 = turn - n.TurnA, s = MathF.Sin(by0), c = MathF.Cos(by0), mine = 0; n.ToX = n.A.In(p, 0) + c * n.OffX - s * n.OffY; n.ToY = n.A.In(p, 1) + s * n.OffX + c * n.OffY;
                if (j.Piece != null) { n.PosX = n.Bx; n.PosY = n.By; } else { var q = Now3(j.Layer, j.Own, n.B); n.PosX = n.B.Wa * q[0] + n.B.Wb * q[2] + n.B.Wc * q[4]; n.PosY = n.B.Wa * q[1] + n.B.Wb * q[3] + n.B.Wc * q[5]; mine = Turning(j.Layer.Rest, q, new Spot { A = 0, B = 1, C = 2 }, n.B); }
                if (w.Fade > 0) continue; float share = w.Share * w.Share * (3 - 2 * w.Share); j.Carry = Math.Max(j.Carry, share); all += share; bx += share * n.PosX; by += share * n.PosY; tx += share * n.ToX; ty += share * n.ToY; turn -= mine + n.Turned; cross += share * own * MathF.Sin(turn); dot += share * own * MathF.Cos(turn);
            }
            if (all > 0)
            {
                bx /= all; by /= all; tx /= all; ty /= all;
                foreach (var (w, n) in j.At) { if (w.Fade > 0) continue; float share = w.Share * w.Share * (3 - 2 * w.Share), x = n.PosX - bx, y = n.PosY - by, u = n.ToX - tx, v = n.ToY - ty; cross += share * (x * v - y * u); dot += share * (x * u + y * v); }
                float far = MathF.Sqrt(cross * cross + dot * dot); j.Sin = far > 0 ? cross / far : 0; j.Cos = far > 0 ? dot / far : 1; j.Tx = tx - j.Cos * bx + j.Sin * by; j.Ty = ty - j.Sin * bx - j.Cos * by;
            }
            foreach (var (w, n) in j.At) { float share = w.Share * w.Share * (3 - 2 * w.Share), x = n.PosX, y = n.PosY; Carry(j, ref x, ref y); n.Dx = share * (n.ToX - x); n.Dy = share * (n.ToY - y); }
        }
        static void Carry(Joint j, ref float x, ref float y) { if (j.Carry == 0) return; float u = j.Cos * x - j.Sin * y + j.Tx, v = j.Sin * x + j.Cos * y + j.Ty; x += j.Carry * (u - x); y += j.Carry * (v - y); }

        /// <summary>For each vertex, how much of each anchor it takes.</summary>
        float[] Pulls(Joint j, Layer l)
        {
            if (j.Pull.TryGetValue(l, out var r)) return r; int m = j.At.Count; r = new float[l.Count * m];
            for (int i = 0; i < l.Count; i++)
            {
                float x = l.Rest[2 * i], y = l.Rest[2 * i + 1], all = 0;
                for (int k = 0; k < m; k++) { var (w, n) = j.At[k]; float d = (x - n.Bx) * (x - n.Bx) + (y - n.By) * (y - n.By), least = d, near = 1 / (d + 0.01f); foreach (var o in w.At) if (o.There) least = Math.Min(least, (x - o.Bx) * (x - o.Bx) + (y - o.By) * (y - o.By)); float fall = 1 - least / (w.Reach * w.Reach); all += near; r[i * m + k] = fall <= 0 ? 0 : near * fall * fall; } // the whole seam holds alike
                for (int k = 0; k < m; k++) r[i * m + k] /= all;
            }
            if (Rig.Layers[l.Index] == l) j.Pull[l] = r; return r;
        }

        /// <summary>Moves what holds on of a welded layer. o is the picture before the bones move it, so every step is turned back through them.</summary>
        void AddWeld(Joint j, Layer l, float[] o, int n)
        {
            if (j.Busy) return; j.Busy = true; Follow(j); j.Busy = false; var pull = Pulls(j, l); int m = j.At.Count;
            for (int i = 0; i < n / 2; i++)
            {
                SkinOne(l, o, i, out float x, out float y); float u = x, v = y; Carry(j, ref u, ref v); for (int k = 0, at = i * m; k < m; k++, at++) { float f = pull[at]; if (f != 0) { var a = j.At[k].at; u += f * a.Dx; v += f * a.Dy; } }
                Back(l, i, u - x, v - y, ref o[2 * i], ref o[2 * i + 1]);
            }
        }
        /// <summary>The same for what lies off a layer: the matrix of the piece carries it, and the anchors bend it.</summary>
        void BendPieces(Layer l, float[] o)
        {
            foreach (var j in joints)
            {
                if (j.Piece == null) continue; int slot = j.Piece.Slot, m = j.At.Count; float[] pull = null;
                for (int i = l.Count - l.Loose; i < l.Count; i++)
                {
                    if (l.BoneIx[4 * i] != slot) continue; pull ??= Pulls(j, l); float u = 0, v = 0; for (int k = 0, at = i * m; k < m; k++, at++) { var a = j.At[k].at; u += pull[at] * a.Dx; v += pull[at] * a.Dy; }
                    o[2 * i] = l.Rest[2 * i] + j.Cos * u + j.Sin * v; o[2 * i + 1] = l.Rest[2 * i + 1] - j.Sin * u + j.Cos * v;
                }
            }
        }
        bool HoldsPieces(Layer l) { if (l.Loose == 0) return false; foreach (var j in joints) if (j.Piece != null) return true; return false; }

        /// <summary>Once the pose is known: puts the pieces that are welded where they belong.</summary>
        void PlaceWelds()
        {
            welded++; for (int i = 0; i < dirty.Length; i++) if (jointOf[i] != null || Rig.Layers[i].Loose > 0) dirty[i] = true;
            foreach (var j in joints) if (j.Piece != null) { Follow(j); World[j.Piece.Slot] = j.Piece.Now = new Mat { A = j.Cos, B = j.Sin, C = -j.Sin, D = j.Cos, Tx = j.Tx, Ty = j.Ty }; }
            for (int i = 0; i < dirty.Length; i++) if (Rig.Layers[i].Loose > 0) dirty[i] = true; // it may have been asked for while its pieces were elsewhere
        }

        /// <summary>How a vertex moves in the canvas when its picture moves, with the turn and nod of volumes.</summary>
        void Slope(Layer l, int i, out float A, out float B, out float C, out float D)
        {
            A = B = C = D = 0; for (int k = 4 * i; k < 4 * i + 4; k++) { float w = l.Weight[k]; if (w == 0) continue; ref var m = ref World[l.BoneIx[k]]; ref var q = ref balls[l.BoneIx[k]]; float sx = 1, sy = 1, xy = 0; if (q.Turned) { sx = q.CosT; sy = q.CosN; xy = -q.SinT * q.SinN; } A += w * (m.A * sx + m.C * xy); B += w * (m.B * sx + m.D * xy); C += w * m.C * sy; D += w * m.D * sy; }
        }
        void Back(Layer l, int i, float dx, float dy, ref float x, ref float y)
        {
            if (dx == 0 && dy == 0) return; Slope(l, i, out float A, out float B, out float C, out float D); float det = A * D - B * C; if (Math.Abs(det) < 1e-3f) return; x += (D * dx - C * dy) / det; y += (A * dy - B * dx) / det;
        }
        /// <summary>What Skin does, for one vertex.</summary>
        void SkinOne(Layer l, float[] rest, int i, out float ox, out float oy)
        {
            float x = rest[2 * i], y = rest[2 * i + 1]; ox = oy = 0;
            for (int k = 4 * i; k < 4 * i + 4; k++)
            {
                float w = l.Weight[k]; if (w == 0) break; float qx = x, qy = y; ref var v = ref balls[l.BoneIx[k]];
                if (v.Turned) { float dx = x - v.Cx, dy = y - v.Cy, z = l.Z[k], nx = dx * v.CosT + z * v.SinT, nz = z * v.CosT - dx * v.SinT; qx = x + (nx - dx); qy = y + (dy * v.CosN + nz * v.SinN - dy); }
                ref var m = ref World[l.BoneIx[k]]; ox += w * (m.A * qx + m.C * qy + m.Tx); oy += w * (m.B * qx + m.D * qy + m.Ty);
            }
        }
    }
}
