// Taking hold of a layer while it plays. Chains bend so that the place stays under the hand, whatever else there is gives way like rubber, and both go back when they are let go, or stay as they are.
using System;
using System.Collections.Generic;

namespace Woora
{
    public sealed partial class Skel
    {
        /// <summary>A hand on the figure.</summary>
        sealed class Hand
        {
            public int Id; public float X, Y, OffX, OffY, Sx, Sy; /* where it is, and a little behind it, where the chains think it is */ public readonly List<Grip> Grips = new List<Grip>(); public Dent Dent;
            public string Front; public int Layer; public float Most; public int A, B, C; public float Wa, Wb, Wc; // the triangle that it holds, in the layer Front, and how far the layer may give way
        }
        /// <summary>A chain that a hand holds at a link. Places are seen from the root of the chain, turned as its parent is.</summary>
        sealed class Grip { public string Chain; public int First, Link; public float Qx, Qy; /* in the picture */ public float FromX, FromY, HandX, HandY, Share; public float[] Drawn, Turn, Now, Wish; /* each link as it was when it was taken, how much more it turns than the one above, its angle now, and where it would go by itself */ public Hand Hand; }
        /// <summary>A part of some layers that is pushed aside, most in the middle. In pixels of the picture, as it is before bones move it.</summary>
        sealed class Dent { public string[] Layers; public int[] At; /* their numbers, where they are there */ public float X, Y, R; public Wave Dx, Dy; public float StayX, StayY; public bool Held; }
        /// <summary>What one grab has left behind.</summary>
        sealed class Kept { public Dent Dent; public readonly List<(string bone, float by)> Turns = new List<(string, float)>(); }

        const int MostBends = 64; const float MostPulled = 0.12f, MostTurned = 1.5f;
        static readonly Osc Rubber = new Osc(3.5f, 0.3f); static readonly Dent[] None = new Dent[0];
        readonly List<Hand> hands = new List<Hand>(); readonly List<Dent> dents = new List<Dent>(); readonly List<Kept> kept = new List<Kept>(); int lastHand;
        /// <summary>Goes up when another layer is pushed aside, or one is not any more.</summary>
        internal int BendVersion { get; private set; }
        Grip[] gripOf = new Grip[0]; float[] pulled = new float[0], keptTurn = new float[0]; Dent[][] dentOf = new Dent[0][]; bool pulling;

        /// <summary>Takes hold of a layer at a place of the canvas, as the figure is now. Gives a number for Drag and Drop, or 0 when the layer is not there. Null for whatever is in front there.
        /// Chains that carry the layer bend along their whole length. What no chain carries gives way within radius, and only so far that it does not fold; 0 for an eighth of the canvas.
        /// Several hands may hold several things.</summary>
        public int Grab(string layer, float x, float y, float radius = 0) => Grab(layer == null ? null : new[] { layer }, x, y, radius);
        /// <summary>Takes hold of several layers at once, such as a cheek and the blush on it. They give way together.</summary>
        public int Grab(IReadOnlyList<string> layers, float x, float y, float radius = 0)
        {
            if (!(Math.Abs(x) < 1e6f && Math.Abs(y) < 1e6f && radius >= 0 && radius < 1e6f)) throw new ArgumentException("a place and a radius are finite numbers");
            var which = new List<int>(); if (layers == null) foreach (var l in Rig.Layers) which.Add(l.Index); else foreach (var name in layers) { int i = LayerAt(name); if (!which.Contains(i)) which.Add(i); }
            var h = new Hand { X = x, Y = y, Sx = x, Sy = y }; Layer front = null; float px = 0, py = 0;
            float reach = 0.015f * Math.Max(Rig.Width, Rig.Height); for (int t = 0; t <= 24 && front == null; t++) // a finger is wider than a lock of hair: where nothing is, the nearest place around it
            {
                if (t > 0) { float far = reach * ((t - 1) / 8 + 1) / 3, a = (t - 1) % 8 * MathF.PI / 4; h.OffX = far * MathF.Cos(a); h.OffY = far * MathF.Sin(a); }
                for (int k = order.Length - 1; k >= 0 && front == null; k--)
                {
                    var l = Rig.Layers[order[k]]; if (!which.Contains(l.Index) || Alpha(l) <= 0) continue; var v = Vertices(l);
                    if (Triangle(l, v, x + h.OffX, y + h.OffY, h, out _)) { float u = Share(h, l.Uv, 0), w = Share(h, l.Uv, 1); if (Woora.Rig.Solid(l, u, w)) { front = l; px = Share(h, l.Rest, 0); py = Share(h, l.Rest, 1); } }
                }
            }
            h.X = h.Sx = x += h.OffX; h.Y = h.Sy = y += h.OffY;
            if (front == null) return 0; if (layers == null) { which.Clear(); which.Add(front.Index); }
            for (int k = 0; k < which.Count; k++) foreach (var o in Rig.Layers) if (o.Clip == which[k] && !o.Outside && !which.Contains(o.Index)) which.Add(o.Index);
            if (radius == 0) radius = Math.Max(Rig.Width, Rig.Height) / 8f; h.Id = ++lastHand; h.Front = front.Name; h.Most = 0.45f * radius;
            var names = new string[which.Count]; for (int i = 0; i < names.Length; i++) names[i] = Rig.Layers[which[i]].Name; h.Dent = new Dent { Layers = names, X = px, Y = py, R = radius, Held = true };
            foreach (var d in dents) if (Array.IndexOf(d.Layers, h.Front) >= 0) h.Most -= MathF.Sqrt(d.StayX * d.StayX + d.StayY * d.StayY) * Fall01(d, px, py); // what was pushed aside before cannot be pushed as far again
            h.Most = Math.Max(0, h.Most); TakeChains(h, which, front, px, py); hands.Add(h); dents.Add(h.Dent); Rebind(); return h.Id;
        }

        /// <summary>Moves a hand to a place of the canvas. False when it holds nothing any more, such as after its layer has gone with an outfit.</summary>
        public bool Drag(int hand, float x, float y)
        {
            var h = HandOf(hand); var piece = h == null ? HoldingOf(hand) : null; if (h == null && piece == null) return false; if (!(Math.Abs(x) < 1e6f && Math.Abs(y) < 1e6f)) throw new ArgumentException("a place is made of finite numbers"); if (piece != null) { piece.X = x + piece.OffX; piece.Y = y + piece.OffY; return true; } h.X = x + h.OffX; h.Y = y + h.OffY; return true;
        }

        /// <summary>Lets go: what was held swings back. With keep it stays bent as it is now, and goes on swinging from there. Unbend takes that back.</summary>
        public bool Drop(int hand, bool keep = false)
        {
            var h = HandOf(hand); if (h == null) { var p = HoldingOf(hand); if (p == null) return false; holdings.Remove(p); LetFall(p.Piece); return true; } hands.Remove(h); var d = h.Dent; d.Held = false; d.Dx.Speed = d.Dy.Speed = 0;
            if (keep)
            {
                var to = new Kept { Dent = d }; d.StayX = d.Dx.At; d.StayY = d.Dy.At;
                foreach (var g in h.Grips)
                {
                    if (g.Wish[0] != g.Wish[0]) continue; float before = 0; // no step was taken
                    for (int k = 0; k <= g.Link; k++)
                    {
                        int i = g.First + k; var b = Rig.Bones[i]; float by = angle[i] - g.Wish[k];
                        if (b.Chain.Mass != null) { float all = by; by -= before; before = all; } // in a mass a link takes those below it along by itself
                        else { Way(angle[i], (b.TipX - b.X) / b.Length, (b.TipY - b.Y) / b.Length, out _, out float ty); by -= b.GravityRad * Channels[Rig.GravityChannel] * ty; } // weight will pull at it again
                        by = Math.Min(MostTurned, Math.Max(-MostTurned, keptTurn[i] + by)) - keptTurn[i]; to.Turns.Add((b.Name, by));
                    }
                }
                kept.Add(to); if (kept.Count > MostBends) Forget(0);
            }
            Loosen(h.Grips); Rebind(); return true;
        }

        /// <summary>Takes back the last bend that was kept, or all of them: the layers swing back to how they were. False when there is none.</summary>
        public bool Unbend(bool all = false)
        {
            if (kept.Count == 0) return false; do Forget(kept.Count - 1); while (all && kept.Count > 0); Rebind(); return true;
        }
        /// <summary>How many bends are kept, at most 64. After that the oldest goes back.</summary>
        public int Bends => kept.Count;
        /// <summary>How many hands hold something.</summary>
        public int Hands => hands.Count + holdings.Count;
        /// <summary>Whether a layer is pushed aside somewhere or welded, so that it does not move with its bones alone.</summary>
        internal bool Dented(Layer l) => dentOf[l.Index].Length > 0 || jointOf[l.Index] != null;

        Holding HoldingOf(int id) { foreach (var h in holdings) if (h.Id == id) return h; return null; }
        Hand HandOf(int id) { foreach (var h in hands) if (h.Id == id) return h; return null; }
        void Forget(int i)
        {
            var k = kept[i]; kept.RemoveAt(i); k.Dent.StayX = k.Dent.StayY = 0; foreach (var (bone, _) in k.Turns) { int b = Rig.Bones.FindIndex(x => x.Name == bone); if (b >= 0) Loosen(Rig.Bones[b].Chain); }
        }
        void Loosen(List<Grip> grips) { foreach (var g in grips) if (g.First >= 0) Loosen(Rig.Bones[g.First].Chain); }
        /// <summary>The place of rest is elsewhere now, and the links find their way to it without a jump.</summary>
        void Loosen(Chain c) { if (c == null) return; if (c.Mass != null) slack[masses[c.Mass.Index].Slot] = Fresh; else for (int i = c.First; i < c.First + c.Count; i++) slack[i] = Fresh; }

        /// <summary>After Start, and whenever layers, bones or what is bent have changed: finds everything again by its name.</summary>
        void Rebind()
        {
            int n = Rig.Bones.Count; if (gripOf.Length != n) { gripOf = new Grip[n]; pulled = new float[n]; keptTurn = new float[n]; } else { Array.Clear(gripOf, 0, n); Array.Clear(keptTurn, 0, n); }
            for (int k = hands.Count - 1; k >= 0; k--)
            {
                var h = hands[k]; var l = Rig.Layers.Find(x => x.Name == h.Front); if (l == null || !Triangle(l, l.Rest, h.Dent.X, h.Dent.Y, h, out _)) { hands.RemoveAt(k); h.Dent.Held = false; continue; } // gone, or cut off
                h.Layer = l.Index;
                foreach (var g in h.Grips) { var c = Rig.Chains.Find(x => x.Name == g.Chain); g.First = c == null || c.Count <= g.Link ? -1 : c.First; if (g.First >= 0) gripOf[g.First] = g; }
            }
            foreach (var d in dents) { var at = new List<int>(); foreach (var name in d.Layers) { int i = Rig.Layers.FindIndex(x => x.Name == name); if (i >= 0) at.Add(i); } d.At = at.ToArray(); }
            foreach (var k in kept) foreach (var (bone, by) in k.Turns) { int i = Rig.Bones.FindIndex(b => b.Name == bone); if (i >= 0) keptTurn[i] += by; }
            if (dentOf.Length != Rig.Layers.Count) dentOf = new Dent[Rig.Layers.Count][]; for (int i = 0; i < dentOf.Length; i++) { string name = Rig.Layers[i].Name; dentOf[i] = dents.Count == 0 ? None : dents.FindAll(d => Array.IndexOf(d.Layers, name) >= 0).ToArray(); if (dentOf[i].Length > 0) dirty[i] = true; }
            BindWelds(); BendVersion++;
        }
        /// <summary>The new rig has other numbers.</summary>
        void CarryBends(Skel old)
        {
            var was = pulled; gripOf = new Grip[0]; dentOf = new Dent[0][]; Rebind(); foreach (var b in old.Rig.Bones) if (b.Index < was.Length && was[b.Index] != 0) { int i = Rig.Bones.FindIndex(x => x.Name == b.Name); if (i >= 0) pulled[i] = was[b.Index]; }
        }

        /// <summary>The triangle of a layer that a place lies in, the one drawn last, with a share for each corner.</summary>
        static bool Triangle(Layer l, float[] p, float x, float y, Hand h, out int at)
        {
            int end = l.Count - l.Loose;
            for (at = l.Tris.Length - 3; at >= 0; at -= 3)
            {
                int a = l.Tris[at], b = l.Tris[at + 1], c = l.Tris[at + 2]; if (a >= end) continue; // pieces that have come off cannot be held
                double ax = p[2 * a], ay = p[2 * a + 1], bx = p[2 * b] - ax, by = p[2 * b + 1] - ay, cx = p[2 * c] - ax, cy = p[2 * c + 1] - ay, d = bx * cy - by * cx; if (Math.Abs(d) < 1e-9) continue;
                double v = ((x - ax) * cy - (y - ay) * cx) / d, w = (bx * (y - ay) - by * (x - ax)) / d; if (v < -1e-4 || w < -1e-4 || v + w > 1.0001) continue;
                h.A = a; h.B = b; h.C = c; h.Wb = (float)v; h.Wc = (float)w; h.Wa = 1 - h.Wb - h.Wc; return true;
            }
            return false;
        }
        static float Share(Hand h, float[] p, int o) => h.Wa * p[2 * h.A + o] + h.Wb * p[2 * h.B + o] + h.Wc * p[2 * h.C + o];

        // ---- chains ----

        void TakeChains(Hand h, List<int> which, Layer front, float px, float py)
        {
            var found = new List<Chain>(); foreach (int i in which) { var l = Rig.Layers[i]; for (int k = 0; k < 4 * (l.Count - l.Loose); k++) if (l.Weight[k] > 0.05f) { var c = Rig.Bones[l.BoneIx[k]].Chain; if (c != null && !found.Contains(c)) found.Add(c); } }
            float held = 0, near = float.MaxValue; var here = new Dictionary<Chain, float>();
            foreach (var (v, share) in new[] { (h.A, h.Wa), (h.B, h.Wb), (h.C, h.Wc) }) for (int k = 4 * v; k < 4 * v + 4; k++) { var c = Rig.Bones[front.BoneIx[k]].Chain; float w = share * front.Weight[k]; if (c == null || w <= 0) continue; held += w; here.TryGetValue(c, out float s); here[c] = s + w; }
            if (held < 0.05f) return; foreach (var c in here) if (c.Value > 0.2f * held) { c.Key.Nearest(px, py, out _, out float away); near = Math.Min(near, away); }
            foreach (var c in found)
            {
                c.Nearest(px, py, out float along, out float away); float d = Math.Max(0, away - near) / h.Dent.R, share = Math.Min(1, held) * MathF.Exp(-d * d); if (share < 0.05f || !live[c.First] || gripOf[c.First] != null) continue; // what another hand holds is left to it
                int link = 0; float left = along; while (link < c.Count - 1 && left > Rig.Bones[c.First + link].Length) left -= Rig.Bones[c.First + link++].Length;
                var q = away <= near + 1 ? new[] { px, py } : c.PointAt(along); var root = Rig.Bones[c.First]; float up = root.Parent < 0 ? 0 : rot[root.Parent]; var m = World[c.First + link];
                Pivot(root, out float gx, out float gy); if (root.Parent >= 0) { var w = World[root.Parent]; float x = w.X(gx, gy); gy = w.Y(gx, gy); gx = x; }
                var g = new Grip { Chain = c.Name, First = c.First, Link = link, Qx = q[0], Qy = q[1], Share = share, Hand = h, Drawn = new float[link + 1], Turn = new float[link + 1], Now = new float[link + 1], Wish = new float[link + 1] }; g.Wish[0] = float.NaN;
                for (int i = 0; i <= link; i++) g.Drawn[i] = rot[c.First + i] - up; float s = MathF.Sin(-up), k = MathF.Cos(-up), ax = m.X(q[0], q[1]) - gx, ay = m.Y(q[0], q[1]) - gy, bx = h.X - gx, by = h.Y - gy;
                g.FromX = k * ax - s * ay; g.FromY = s * ax + k * ay; g.HandX = k * bx - s * by; g.HandY = s * bx + k * by; h.Grips.Add(g);
            }
        }

        /// <summary>How little the links above a hand can bend to bring the place under it. It starts from how they were when they were taken, so that nothing jumps.</summary>
        void SolveGrip(Grip g, float gx, float gy, float up)
        {
            float s = MathF.Sin(up), c = MathF.Cos(up), x = c * g.FromX - s * g.FromY + g.Share * (g.Hand.Sx - gx - c * g.HandX + s * g.HandY), y = s * g.FromX + c * g.FromY + g.Share * (g.Hand.Sy - gy - s * g.HandX - c * g.HandY); // from the root
            int n = g.Link + 1; float reach = 0; for (int i = 0; i < n; i++) { To(i, out float dx, out float dy); reach += MathF.Sqrt(dx * dx + dy * dy); }
            float far = MathF.Sqrt(x * x + y * y), longer = Math.Min(MostPulled, Math.Max(0, far / Math.Max(1, reach) - 1)); if (far > 0.999f * reach) { x *= 0.999f * reach / far; y *= 0.999f * reach / far; }
            for (int i = 0; i < n; i++) pulled[g.First + i] += 0.2f * (longer - pulled[g.First + i]);
            Span<float> px = stackalloc float[n], py = stackalloc float[n];
            for (int round = 0; round < 8; round++)
            {
                float a = up, ex = 0, ey = 0; for (int i = 0; i < n; i++) { px[i] = ex; py[i] = ey; a += g.Turn[i]; To(i, out float dx, out float dy); float q = a + g.Drawn[i], sn = MathF.Sin(q), cs = MathF.Cos(q); ex += cs * dx - sn * dy; ey += sn * dx + cs * dy; }
                // the turns that bring it there with the least bending; the root is stiffer than the rest
                float xx = 1e-4f * reach * reach + 1e-3f, yy = xx, xy = 0, wx = x - ex, wy = y - ey;
                for (int i = 0; i < n; i++) { float jx = -(ey - py[i]), jy = ex - px[i], soft = i == 0 ? 0.5f : 1; xx += soft * jx * jx; yy += soft * jy * jy; xy += soft * jx * jy; wx += jx * g.Turn[i]; wy += jy * g.Turn[i]; }
                float det = xx * yy - xy * xy, u = (yy * wx - xy * wy) / det, v = (xx * wy - xy * wx) / det, most = 0;
                for (int i = 0; i < n; i++) { float t = (i == 0 ? 0.5f : 1) * (-(ey - py[i]) * u + (ex - px[i]) * v), by = Math.Min(0.3f, Math.Max(-0.3f, Math.Min(MostTurned, Math.Max(-MostTurned, t)) - g.Turn[i])); g.Turn[i] += by; most = Math.Max(most, Math.Abs(by)); }
                if (most < 1e-5f) break;
            }
            for (int i = 0; i < n; i++) { up += g.Turn[i]; g.Now[i] = up + g.Drawn[i]; }
            void To(int i, out float dx, out float dy) { var b = Rig.Bones[g.First + i]; if (i == g.Link) { dx = g.Qx - b.X; dy = g.Qy - b.Y; } else { var o = Rig.Bones[g.First + i + 1]; dx = o.X - b.X; dy = o.Y - b.Y; } }
        }

        /// <summary>A link of a chain that is held, after its spring has moved it.</summary>
        void HoldLink(Grip g, Bone b, int i, float gx, float gy, float up, float target)
        {
            var m = b.Chain.Mass; if (m != null) target = masses[m.Index].Wanted[b.Chain.After + b.Link];
            if (b.Link > g.Link) { if (m != null && live[i]) { int k = g.First + g.Link; float by = angle[k] - g.Wish[g.Link]; angle[i] = target + by; offset[i] = angle[i] - rigid[i]; } return; }
            if (!live[i]) return; if (b.Link == 0) SolveGrip(g, gx, gy, up); g.Wish[b.Link] = target;
            float a = g.Now[b.Link]; angle[i] = a; speed[i] = Math.Min(12, Math.Max(-12, (a - prevAngle[i]) / Step)); offset[i] = a - rigid[i]; if (m == null) { stretch[i] = stretchSpeed[i] = 0; slack[i] = Fresh; } if (!primed || resting) prevAngle[i] = a;
        }

        // ---- what gives way ----

        /// <summary>1 in the middle, 0 at the rim, and never so steep that a push of 0.45 times the radius would fold anything.</summary>
        static float Fall01(Dent d, float x, float y) { x -= d.X; y -= d.Y; float q = 1 - (x * x + y * y) / (d.R * d.R); return q <= 0 ? 0 : q * q; }

        void AddDents(Layer l, float[] o, int n)
        {
            var rest = l.Rest; foreach (var d in dentOf[l.Index]) { float dx = d.Dx.At, dy = d.Dy.At; if (dx != 0 || dy != 0) for (int i = 0; i < n; i += 2) { float f = Fall01(d, rest[i], rest[i + 1]); if (f > 0) { o[i] += f * dx; o[i + 1] += f * dy; } } }
        }

        void StepBends()
        {
            foreach (var h in hands) { h.Sx += 0.35f * (h.X - h.Sx); h.Sy += 0.35f * (h.Y - h.Sy); }
            bool gone = false; foreach (var d in dents) if (!d.Held) { Rubber.Go(ref d.Dx, d.StayX, 0); Rubber.Go(ref d.Dy, d.StayY, 0); gone |= d.StayX == 0 && d.StayY == 0 && Quiet(d.Dx) && Quiet(d.Dy); }
            if (gone) { dents.RemoveAll(d => !d.Held && d.StayX == 0 && d.StayY == 0 && Quiet(d.Dx) && Quiet(d.Dy) && !kept.Exists(k => k.Dent == d)); Rebind(); }
            if (hands.Count > 0) pulling = true; else if (pulling) { pulling = false; for (int i = 0; i < pulled.Length; i++) { pulled[i] *= 0.94f; if (pulled[i] < 1e-4f) pulled[i] = 0; else pulling = true; } }
        }
        static bool Quiet(Wave w) => Math.Abs(w.At) < 0.02f && Math.Abs(w.Speed) < 1;

        /// <summary>The springs go straight to rest.</summary>
        void RestBends() { foreach (var d in dents) if (!d.Held) { d.Dx = new Wave { At = d.StayX }; d.Dy = new Wave { At = d.StayY }; } foreach (var h in hands) { h.Sx = h.X; h.Sy = h.Y; } if (hands.Count == 0) Array.Clear(pulled, 0, pulled.Length); }

        /// <summary>What the chains leave between the place and the hand, the picture makes up by giving way.</summary>
        void ReachHand(Hand h)
        {
            var l = Rig.Layers[h.Layer]; var d = h.Dent; d.Dx.At = d.Dy.At = 0; dirty[l.Index] = true; var p = Vertices(l); float wx = h.X - Share(h, p, 0), wy = h.Y - Share(h, p, 1), A = 0, B = 0, C = 0, D = 0;
            for (int v = 0; v < 3; v++)
            {
                int i = v == 0 ? h.A : v == 1 ? h.B : h.C; float share = (v == 0 ? h.Wa : v == 1 ? h.Wb : h.Wc) * Fall01(d, l.Rest[2 * i], l.Rest[2 * i + 1]);
                Slope(l, i, out float a, out float b, out float c, out float e); A += share * a; B += share * b; C += share * c; D += share * e;
            }
            float det = A * D - B * C; foreach (int i in d.At) dirty[i] = true; if (Math.Abs(det) < 1e-4f || h.Most <= 0) return;
            float x = (D * wx - C * wy) / det, y = (A * wy - B * wx) / det, far = MathF.Sqrt(x * x + y * y), half = 0.5f * h.Most; if (far > half) { float to = half + half * MathF.Tanh((far - half) / half); x *= to / far; y *= to / far; }
            d.Dx.At = x; d.Dy.At = y;
        }
    }
}
