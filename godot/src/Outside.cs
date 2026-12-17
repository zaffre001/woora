// Layers that are seen only outside of another: "clip": { "outside": "hat" }.
using System;
using System.Collections.Generic;

namespace Woora.Godot
{
    sealed unsafe partial class WooraPlayer
    {
        /// <summary>A convex piece of a layer: N corners of six numbers from At on, as in cut. In: it lies in the mesh of the hole and carries the coordinates of that picture. Cut: its triangle was cut.</summary>
        struct Face { public int At, N; public bool In, Cut; }
        readonly List<Face> faces = new List<Face>(); float[] corners = new float[1024]; int cornerCount;
        const float Near = 2e-3f; readonly Squares near = new Squares(), joints = new Squares(); int[] tried = Array.Empty<int>(); readonly List<(float t, int at)> found = new List<(float, int)>(); readonly List<int> hits = new List<int>();

        /// <summary>Numbers kept by place, in squares over a part of the canvas. What lies beyond it is in the squares at its edge.</summary>
        sealed class Squares
        {
            float left, top, inverse; int across, down; int[] heads = Array.Empty<int>(); readonly List<(int item, int next)> all = new List<(int, int)>();
            public void Clear(float x0, float y0, float x1, float y1, float size)
            {
                size = Math.Max(size, Math.Max(x1 - x0, y1 - y0) / 128); left = x0; top = y0; inverse = 1 / size; across = (int)((x1 - x0) * inverse) + 1; down = (int)((y1 - y0) * inverse) + 1; all.Clear();
                if (heads.Length < across * down) heads = new int[across * down]; Array.Fill(heads, -1, 0, across * down);
            }
            int Column(float x) => (int)Math.Clamp((x - left) * inverse, 0, across - 1); int Row(float y) => (int)Math.Clamp((y - top) * inverse, 0, down - 1);
            public void Add(int item, float x0, float y0, float x1, float y1) { for (int r = Row(y0); r <= Row(y1); r++) for (int c = Column(x0); c <= Column(x1); c++) { int h = r * across + c; all.Add((item, heads[h])); heads[h] = all.Count - 1; } }
            /// <summary>Adds what is in the squares that a box touches to list. Something large can be there more than once.</summary>
            public void Find(float x0, float y0, float x1, float y1, List<int> list) { for (int r = Row(y0); r <= Row(y1); r++) for (int c = Column(x0); c <= Column(x1); c++) for (int k = heads[r * across + c]; k >= 0; k = all[k].next) list.Add(all[k].item); }
        }

        /// <summary>Like Cut, but keeps what lies outside the mesh of m too, without a clip. The shader turns the alpha of the rest around.
        /// Where the mesh of m lies over itself, the first of its triangles counts.</summary>
        void CutOut(Layer l, Layer m)
        {
            if (ends.Length < skel.Rig.Layers.Count) ends = new int[skel.Rig.Layers.Count];
            float[] p = skel.Vertices(l), q = skel.Vertices(m); var e = sheet.Images[l.Image]; var f = sheet.Images[m.Image]; var ep = sheet.Pages[e.Page]; var fp = sheet.Pages[f.Page]; faces.Clear(); cornerCount = 0; bool any = false;
            float left = float.MaxValue, top = left, right = float.MinValue, bottom = right; for (int i = 0; i < m.Count; i++) { left = Math.Min(left, q[2 * i]); right = Math.Max(right, q[2 * i]); top = Math.Min(top, q[2 * i + 1]); bottom = Math.Max(bottom, q[2 * i + 1]); }
            near.Clear(left, top, right, bottom, 16); if (tried.Length < m.Tris.Length) tried = new int[m.Tris.Length]; Array.Fill(tried, -1, 0, m.Tris.Length);
            for (int j = 0; j < m.Tris.Length; j += 3)
            {
                int a = 2 * m.Tris[j], b = 2 * m.Tris[j + 1], c = 2 * m.Tris[j + 2]; near.Add(j, Math.Min(q[a], Math.Min(q[b], q[c])), Math.Min(q[a + 1], Math.Min(q[b + 1], q[c + 1])), Math.Max(q[a], Math.Max(q[b], q[c])), Math.Max(q[a + 1], Math.Max(q[b + 1], q[c + 1])));
            }
            for (int i = 0; i < l.Tris.Length; i += 3)
            {
                int first = faces.Count, at = Room(3); float x0 = float.MaxValue, y0 = x0, x1 = float.MinValue, y1 = x1;
                for (int k = 0; k < 3; k++)
                {
                    int v = l.Tris[i + k], o = at + 6 * k; float x = p[2 * v], y = p[2 * v + 1]; x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y);
                    corners[o] = x; corners[o + 1] = y; corners[o + 2] = (e.X + l.Uv[2 * v]) / ep.W; corners[o + 3] = (e.Y + l.Uv[2 * v + 1]) / ep.H; corners[o + 4] = -1; corners[o + 5] = 0;
                }
                faces.Add(new Face { At = at, N = 3 });
                if (x0 > right || x1 < left || y0 > bottom || y1 < top) continue; hits.Clear(); near.Find(x0, y0, x1, y1, hits);
                foreach (int j in hits)
                {
                    if (tried[j] == i) continue; tried[j] = i; int a = m.Tris[j], b = m.Tris[j + 1], c = m.Tris[j + 2]; float ax = q[2 * a], ay = q[2 * a + 1], bx = q[2 * b], by = q[2 * b + 1], dx = q[2 * c], dy = q[2 * c + 1];
                    if (ax < x0 && bx < x0 && dx < x0 || ax > x1 && bx > x1 && dx > x1 || ay < y0 && by < y0 && dy < y0 || ay > y1 && by > y1 && dy > y1) continue;
                    float area = (bx - ax) * (dy - ay) - (by - ay) * (dx - ax); if (area == 0) continue; if (area < 0) { (b, c) = (c, b); (bx, dx) = (dx, bx); (by, dy) = (dy, by); area = -area; }
                    for (int g = faces.Count - 1; g >= first; g--)
                    {
                        if (faces[g].In) continue; int keep = cornerCount, count = faces.Count; var inner = faces[g]; inner.In = true;
                        if (!Split(ref inner, ax, ay, bx, by) || !Split(ref inner, bx, by, dx, dy) || !Split(ref inner, dx, dy, ax, ay) || Size(inner) < 1e-6f) { cornerCount = keep; faces.RemoveRange(count, faces.Count - count); continue; } // they only touch
                        inner.At = Copy(inner); // it may still share its corners with a piece that was not cut
                        for (int k = 0; k < inner.N; k++)
                        {
                            int o = inner.At + 6 * k; float x = corners[o], y = corners[o + 1], wb = ((x - ax) * (dy - ay) - (y - ay) * (dx - ax)) / area, wc = ((bx - ax) * (y - ay) - (by - ay) * (x - ax)) / area, wa = 1 - wb - wc;
                            corners[o + 4] = (f.X + wa * m.Uv[2 * a] + wb * m.Uv[2 * b] + wc * m.Uv[2 * c]) / fp.W; corners[o + 5] = (f.Y + wa * m.Uv[2 * a + 1] + wb * m.Uv[2 * b + 1] + wc * m.Uv[2 * c + 1]) / fp.H;
                        }
                        faces[g] = inner; any = true; for (int k = first; k < faces.Count; k++) { var part = faces[k]; part.Cut = true; faces[k] = part; }
                    }
                }
            }
            if (any) Gather(left, top, right, bottom); foreach (var face in faces) Fan(face, any); ends[l.Index] = cutCount;
        }

        /// <summary>Makes room for n corners and gives the place of the first.</summary>
        int Room(int n) { int at = cornerCount; cornerCount += 6 * n; if (cornerCount > corners.Length) Array.Resize(ref corners, 2 * cornerCount); return at; }
        int Copy(in Face f) { int at = Room(f.N); Array.Copy(corners, f.At, corners, at, 6 * f.N); return at; }
        float Size(in Face f) { float s = 0; for (int i = 2; i < f.N; i++) { int a = f.At, b = a + 6 * (i - 1), c = a + 6 * i; s += (corners[b] - corners[a]) * (corners[c + 1] - corners[a + 1]) - (corners[b + 1] - corners[a + 1]) * (corners[c] - corners[a]); } return Math.Abs(s) / 2; }

        /// <summary>Cuts f along a line, keeps its inner side in f and adds the outer one to faces. False if nothing is inside.</summary>
        bool Split(ref Face f, float ax, float ay, float bx, float by)
        {
            float ex = bx - ax, ey = by - ay, near = 1e-3f * MathF.Sqrt(ex * ex + ey * ey); bool some = false, other = false;
            float Side(int o) { float d = ex * (corners[o + 1] - ay) - ey * (corners[o] - ax); return Math.Abs(d) <= near ? 0 : d; } // a corner on the line belongs to both sides
            for (int i = 0; i < f.N; i++) { float d = Side(f.At + 6 * i); some |= d > 0; other |= d < 0; }
            if (!other || !some) return some;
            int inner = Room(f.N + 2), outer = Room(f.N + 2), ni = 0, no = 0;
            for (int i = 0; i < f.N; i++)
            {
                int a = f.At + 6 * i, b = f.At + 6 * ((i + 1) % f.N); float da = Side(a), db = Side(b);
                if (da >= 0) Array.Copy(corners, a, corners, inner + 6 * ni++, 6); if (da <= 0) Array.Copy(corners, a, corners, outer + 6 * no++, 6);
                if (da * db >= 0) continue; float t = da / (da - db); int to = inner + 6 * ni++; for (int k = 0; k < 6; k++) corners[to + k] = corners[a + k] + t * (corners[b + k] - corners[a + k]); Array.Copy(corners, to, corners, outer + 6 * no++, 6);
            }
            faces.Add(new Face { At = outer, N = no }); f.At = inner; f.N = ni; return true;
        }

        // A corner of one piece can lie on the side of another. The graphics card rounds it off that side, which leaves a gap where a pixel can fall through. So such a side gets a corner there too.

        float jointLeft, jointTop, jointRight, jointBottom; // around every corner of what was cut
        void Gather(float left, float top, float right, float bottom)
        {
            jointLeft = jointTop = float.MaxValue; jointRight = jointBottom = float.MinValue; joints.Clear(left, top, right, bottom, 3);
            foreach (var f in faces) if (f.Cut) for (int i = 0; i < f.N; i++)
                { int at = f.At + 6 * i; float x = corners[at], y = corners[at + 1]; hits.Clear(); joints.Find(x, y, x, y, hits); bool known = false; foreach (int k in hits) if (corners[k] == x && corners[k + 1] == y) { known = true; break; } if (known) continue; joints.Add(at, x, y, x, y); jointLeft = Math.Min(jointLeft, x - Near); jointRight = Math.Max(jointRight, x + Near); jointTop = Math.Min(jointTop, y - Near); jointBottom = Math.Max(jointBottom, y + Near); }
        }

        /// <summary>Adds the triangles of a piece to cut.</summary>
        void Fan(in Face f, bool join)
        {
            int rim = cornerCount, n = 0; bool more = false;
            for (int i = 0; i < f.N; i++)
            {
                int a = f.At + 6 * i, b = f.At + 6 * ((i + 1) % f.N); int own = Room(1); n++; Array.Copy(corners, a, corners, own, 6); if (!join) continue;
                float ax = corners[a], ay = corners[a + 1], ex = corners[b] - ax, ey = corners[b + 1] - ay, length = MathF.Sqrt(ex * ex + ey * ey); if (length < 2 * Near) continue;
                float x0 = Math.Min(ax, ax + ex) - Near, x1 = Math.Max(ax, ax + ex) + Near, y0 = Math.Min(ay, ay + ey) - Near, y1 = Math.Max(ay, ay + ey) + Near; if (x0 > jointRight || x1 < jointLeft || y0 > jointBottom || y1 < jointTop) continue;
                hits.Clear(); joints.Find(x0, y0, x1, y1, hits); found.Clear();
                foreach (int at in hits) { float px = corners[at] - ax, py = corners[at + 1] - ay, t = (px * ex + py * ey) / length; if (t > Near && t < length - Near && Math.Abs(px * ey - py * ex) < Near * length) found.Add((t, at)); }
                if (found.Count == 0) continue; found.Sort(); float last = 0;
                foreach (var (t, at) in found)
                {
                    if (t - last < Near) continue; last = t; int o = Room(1); n++; more = true; for (int k = 2; k < 6; k++) corners[o + k] = corners[a + k] + t / length * (corners[b + k] - corners[a + k]); corners[o] = corners[at]; corners[o + 1] = corners[at + 1];
                }
            }
            if (cutCount + 18 * n > cut.Length) Array.Resize(ref cut, 2 * cut.Length + 18 * n);
            if (!more) for (int k = 2; k < n; k++) { Array.Copy(corners, rim, cut, cutCount, 6); Array.Copy(corners, rim + 6 * (k - 1), cut, cutCount + 6, 12); cutCount += 18; }
            else
            {
                int mid = Room(1); for (int k = 0; k < 6; k++) { float sum = 0; for (int i = 0; i < f.N; i++) sum += corners[f.At + 6 * i + k]; corners[mid + k] = sum / f.N; } // from the middle, so that no triangle is flat
                for (int k = 0; k < n; k++) { Array.Copy(corners, mid, cut, cutCount, 6); Array.Copy(corners, rim + 6 * k, cut, cutCount + 6, 6); Array.Copy(corners, rim + 6 * ((k + 1) % n), cut, cutCount + 12, 6); cutCount += 18; }
            }
            cornerCount = rim;
        }
    }
}
