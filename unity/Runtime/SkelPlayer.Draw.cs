// From a pose to the mesh. The bones follow one another and are few, so the core works them out on the main thread.
// The vertices do not need one another: each figure gives its own to a job, which Burst compiles, and the mesh is filled just before the frame is drawn.
using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.Rendering;

namespace Woora
{
    public sealed partial class SkelPlayer
    {
        /// <summary>Vertices one after another that one bone holds alone, or with Bone -1 each several.</summary>
        struct Stretch { public int From, To, Bone; }
        struct Hold { public int Bone; public float Weight, Z; }
        /// <summary>What the job does for a piece: vertices From..To of the rig go to Start in the mesh, by the stretches First..Last.
        /// Through is for a clipped piece: the way back through the bone of a layer, and where its picture lies on the page.</summary>
        struct Part { public int From, Start, First, Last; public bool Through, Hole; public Mat M; public float Q, X, Y, Ex, Ey, Pw, Ph, Sw, Sh; }

        // The rig as the job reads it. rest: the picture before the bones, which is written again for a layer that something bends. holds: from holdAt[i] on, those of vertex i
        NativeArray<Vector2> rest; NativeArray<int> holdAt; NativeArray<Hold> holds; NativeArray<Stretch> stretches; int[] restAt, stretchAt; bool[] bentNow;
        NativeArray<Mat> bones; NativeArray<Skel.Ball> balls; NativeArray<Part> parts;                // the pose
        NativeArray<Vector3> places, box; NativeArray<Spot> spots;                                    // what it writes. box: the smallest and the largest corner
        float[] before = new float[0]; JobHandle job; bool working, queued; int dyed, dyedTo, spotted, spottedTo; // which vertices have new colours, and which new places in pictures
        static readonly List<SkelPlayer> begun = new List<SkelPlayer>(); // they finish just before the frame is drawn

        void Reserve(Rig r, int vertices, int most)
        {
            int n = r.Layers.Count, total = 0; restAt = new int[n]; stretchAt = new int[n + 1]; bentNow = new bool[n]; var runs = new List<Stretch>(); var all = new List<Hold>();
            foreach (var l in r.Layers) { restAt[l.Index] = total; total += l.Count; before = before.Length < 2 * l.Count ? new float[2 * l.Count] : before; }
            rest = Keep<Vector2>(total); holdAt = Keep<int>(total + 1);
            foreach (var l in r.Layers)
            {
                int at = restAt[l.Index]; var ends = Skel.Runs(l); stretchAt[l.Index] = runs.Count; Copy(l.Rest, at, l.Count);
                for (int i = 0; i < ends.Length; i += 2) runs.Add(new Stretch { From = at + ends[i], To = at + (i + 2 < ends.Length ? ends[i + 2] : l.Count), Bone = ends[i + 1] });
                for (int i = 0; i < l.Count; i++) { holdAt[at + i] = all.Count; for (int k = 4 * i; k < 4 * i + 4 && l.Weight[k] != 0; k++) all.Add(new Hold { Bone = l.BoneIx[k], Weight = l.Weight[k], Z = l.Z[k] }); }
            }
            stretchAt[n] = runs.Count; holdAt[total] = all.Count; stretches = new NativeArray<Stretch>(runs.ToArray(), Allocator.Persistent); holds = new NativeArray<Hold>(all.ToArray(), Allocator.Persistent);
            int moving = skel != null && skel.Rig == r ? skel.World.Length : r.Bones.Count; bones = Keep<Mat>(moving); balls = Keep<Skel.Ball>(moving); // with the pieces that have come off
            parts = Keep<Part>(most); places = Keep<Vector3>(vertices); spots = Keep<Spot>(vertices); box = Keep<Vector3>(2);
        }
        static NativeArray<T> Keep<T>(int n) where T : struct => new NativeArray<T>(n, Allocator.Persistent);
        void Copy(float[] from, int at, int count) { if (count > 0) NativeArray<float>.Copy(from, 0, rest.Reinterpret<float>(8), 2 * at, 2 * count); }

        void Free()
        {
            if (working) { job.Complete(); working = false; }
            if (!rest.IsCreated) return;
            rest.Dispose(); holdAt.Dispose(); holds.Dispose(); stretches.Dispose(); bones.Dispose(); balls.Dispose(); parts.Dispose(); places.Dispose(); spots.Dispose(); box.Dispose();
        }

        static bool Same(Color32 a, Color32 b) => a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;
        const MeshUpdateFlags Quick = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;
        void Send<T>(T[] what, int from, int to, int stream) where T : struct => mesh.SetVertexBufferData(what, from, from, to - from, stream, Quick);
        void Send<T>(NativeArray<T> what, int from, int to, int stream) where T : struct => mesh.SetVertexBufferData(what, from, from, to - from, stream, Quick);

        /// <summary>Fills the mesh with the pose of now.</summary>
        public void Draw() { Begin(); Finish(); }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Hook()
        {
            begun.Clear(); Application.onBeforeRender -= FinishAll; Application.onBeforeRender += FinishAll;
            Camera.onPreCull -= Seen; Camera.onPreCull += Seen; RenderPipelineManager.beginContextRendering -= Seen; RenderPipelineManager.beginContextRendering += Seen; // a game may render a camera itself, at any time
        }
        static void Seen(Camera c) => FinishAll();
        static void Seen(ScriptableRenderContext c, List<Camera> all) => FinishAll();
        static void FinishAll()
        {
            if (begun.Count == 0) return;
            foreach (var p in begun) { p.queued = false; p.Finish(); }
            begun.Clear();
        }
        void DrawLater() { Begin(); if (!queued) { queued = true; begun.Add(this); } }

        /// <summary>Gives the pose of now to a job. The mesh has it after Finish.</summary>
        void Begin()
        {
            Finish(); // nobody has drawn the last one
            if (meshSeen != skel.MeshVersion) Lay(skel.Rig); // a layer was cut
            if (bendSeen != skel.BendVersion) { bendSeen = skel.BendVersion; arranged = false; } // another layer gives way to a hand, and one matrix no longer says where it is
            foreach (var l in skel.Rig.Layers) { bool on = drawable[l.Index] && skel.Alpha(l) > 0; if (on != shown[l.Index]) { shown[l.Index] = on; arranged = false; } } // alpha is 0 for what is not worn, too
            bool anew = !arranged || orderSeen != skel.OrderVersion; if (anew) Arrange(); dyed = spotted = int.MaxValue; dyedTo = spottedTo = 0;
            for (int i = 0; i < pieceCount; i++)
            {
                ref var p = ref pieces[i]; var l = p.Shape; int end = p.Start + l.Count; var c = tint; c.a *= skel.Alpha(p.Paint); skel.Colors(p.Paint, out float cr, out float cg, out float cb, out float gr, out float gg, out float gb);
                Dye dye; dye.Glow = new Color(gr * c.r, gg * c.g, gb * c.b, p.Hole == null ? 1 : p.Paint.Blend == Blend.Add ? 0 : 0.5f); c.r *= cr; c.g *= cg; c.b *= cb; dye.Color = c;
                if (anew || !Same(dye.Color, p.Dye.Color) || !Same(dye.Glow, p.Dye.Glow)) { p.Dye = dye; for (int j = p.Start; j < end; j++) dyes[j] = dye; dyed = Math.Min(dyed, p.Start); dyedTo = end; }
                var from = skel.Before(l, before); bool bent = from != l.Rest; if (bent || bentNow[l.Index]) { Copy(from, restAt[l.Index], l.Count); bentNow[l.Index] = bent; }
                var part = new Part { From = restAt[l.Index], Start = p.Start, First = stretchAt[l.Index], Last = stretchAt[l.Index + 1] };
                if (p.Shape != p.Paint || p.Hole != null) { Project(p, ref part); spotted = Math.Min(spotted, p.Start); spottedTo = end; }
                parts[i] = part;
            }
            if (anew) { spotted = 0; spottedTo = vertCount; }
            bones.CopyFrom(skel.World); balls.CopyFrom(skel.balls);
            job = new Work { Rest = rest, HoldAt = holdAt, Holds = holds, Stretches = stretches, Bones = bones, Balls = balls, Parts = parts, Count = pieceCount, Scale = 1 / pixelsPerUnit, Cx = skel.Rig.Width * 0.5f, H = skel.Rig.Height, Places = places, Spots = spots, Box = box }.Schedule();
            JobHandle.ScheduleBatchedJobs(); working = true;
        }

        void Finish()
        {
            if (!working) return; job.Complete(); working = false;
            if (vertCount > 0) Send(places, 0, vertCount, 0); if (dyed < dyedTo) Send(dyes, dyed, dyedTo, 1); if (spotted < spottedTo) Send(spots, spotted, spottedTo, 2);
            Bound();
        }

        /// <summary>Unity sorts by the middle of the bounds, which moves with a raised arm. While a camera has SkelSort they reach as far to every side of the feet, so that the middle stays there.</summary>
        void Bound()
        {
            var b = new Bounds(); if (vertCount > 0) b.SetMinMax(box[0], box[1]);
            if (sorters > 0 && vertCount > 0) b = new Bounds(Vector3.zero, 2 * Vector3.Max(Vector3.Max(b.max, -b.min), Vector3.zero)); mesh.bounds = b;
        }
        static int sorters; // how many SkelSort are on
        internal static void Sorters(int more)
        {
            bool was = sorters > 0; sorters += more; if (was == sorters > 0) return;
            foreach (var p in Resources.FindObjectsOfTypeAll<SkelPlayer>()) if (p.mesh != null && !p.working) p.Bound(); // one that is working does so when it finishes
        }

        /// <summary>For each corner of the clipping mesh, where it falls in the clipped picture: back through the matrix of that layer's bone. With a hole, for each corner of the layer, where it falls in the picture of the hole.</summary>
        void Project(in Piece p, ref Part to)
        {
            var l = p.Hole ?? p.Paint; var m = skel.World[l.BoneIx[0]]; if (skel.Motion(l, out var o)) m = new Mat { A = m.A * o.A + m.C * o.B, B = m.B * o.A + m.D * o.B, C = m.A * o.C + m.C * o.D, D = m.B * o.C + m.D * o.D, Tx = m.X(o.Tx, o.Ty), Ty = m.Y(o.Tx, o.Ty) };
            float det = m.A * m.D - m.B * m.C; var e = sheet.Images[l.Image]; var page = sheet.Pages[e.Page]; to.Through = true; to.Hole = p.Hole != null; to.M = m; to.Q = Mathf.Abs(det) < 1e-9f ? 0 : 1 / det;
            to.X = l.X; to.Y = l.Y; to.Ex = e.X; to.Ey = e.Y; to.Pw = 1f / page.W; to.Ph = 1f / page.H; to.Sw = 1f / (l.W + 2); to.Sh = 1f / (l.H + 2); // a layer's mesh reaches one pixel past its picture
        }

        /// <summary>Moves the vertices with the bones as Skel.Vertices does, and on to where the mesh wants them.</summary>
        [BurstCompile]
        struct Work : IJob
        {
            [ReadOnly] public NativeArray<Vector2> Rest; [ReadOnly] public NativeArray<int> HoldAt; [ReadOnly] public NativeArray<Hold> Holds; [ReadOnly] public NativeArray<Stretch> Stretches;
            [ReadOnly] public NativeArray<Mat> Bones; [ReadOnly] public NativeArray<Skel.Ball> Balls; [ReadOnly] public NativeArray<Part> Parts; public int Count; public float Scale, Cx, H;
            public NativeArray<Vector3> Places, Box; public NativeArray<Spot> Spots;

            public void Execute()
            {
                float x0 = float.MaxValue, y0 = x0, x1 = float.MinValue, y1 = x1;
                for (int i = 0; i < Count; i++)
                {
                    var p = Parts[i];
                    for (int s = p.First; s < p.Last; s++)
                    {
                        var run = Stretches[s]; int to = p.Start - p.From; bool alone = run.Bone >= 0 && !Balls[run.Bone].Turned; var m = alone ? Bones[run.Bone] : default;
                        for (int v = run.From; v < run.To; v++)
                        {
                            float x = Rest[v].x, y = Rest[v].y, ox, oy;
                            if (alone) { ox = m.X(x, y); oy = m.Y(x, y); }
                            else
                            {
                                ox = oy = 0;
                                for (int k = HoldAt[v], end = HoldAt[v + 1]; k < end; k++)
                                {
                                    var h = Holds[k]; var b = Bones[h.Bone]; float qx = x, qy = y; var ball = Balls[h.Bone];
                                    if (ball.Turned)
                                    {
                                        float dx = x - ball.Cx, dy = y - ball.Cy, nx = dx * ball.CosT + h.Z * ball.SinT, nz = h.Z * ball.CosT - dx * ball.SinT;
                                        qx = x + (nx - dx); qy = y + (dy * ball.CosN + nz * ball.SinN - dy);
                                    }
                                    ox += h.Weight * b.X(qx, qy); oy += h.Weight * b.Y(qx, qy);
                                }
                            }
                            if (p.Through) Spots[v + to] = Back(p, Spots[v + to], ox, oy);
                            ox = (ox - Cx) * Scale; oy = (H - oy) * Scale; Places[v + to] = new Vector3(ox, oy);
                            x0 = Math.Min(x0, ox); x1 = Math.Max(x1, ox); y0 = Math.Min(y0, oy); y1 = Math.Max(y1, oy);
                        }
                    }
                }
                Box[0] = new Vector3(x0, y0); Box[1] = new Vector3(x1, y1);
            }

            static Spot Back(in Part p, Spot v, float x, float y)
            {
                x -= p.M.Tx; y -= p.M.Ty; float u = (p.M.D * x - p.M.C * y) * p.Q - p.X, w = (p.M.A * y - p.M.B * x) * p.Q - p.Y; var at = new Vector2((p.Ex + u) * p.Pw, 1 - (p.Ey + w) * p.Ph);
                if (!p.Hole) v.Uv = at; else { v.Clip.x = at.x; v.Clip.y = at.y; }
                v.Clip.z = p.Q == 0 ? -1 : (u + 1) * p.Sw; v.Clip.w = (w + 1) * p.Sh; return v;
            }
        }
    }
}
