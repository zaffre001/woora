using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Rendering;

namespace Woora
{
    /// <summary>
    /// Shows a woora rig as one mesh, so a figure with a one-page atlas is one draw call. The origin is the bottom centre of the canvas.
    /// </summary>
    [ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(SortingGroup), typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed partial class SkelPlayer : MonoBehaviour
    {
        [Serializable] public struct Outfit { public string group; [Tooltip("Empty or none: wear nothing.")] public string option; }
        [Serializable] public struct Expression { public string face, group; }

        public TextAsset rig;
        [Tooltip("atlas.json, written by Assets > Woora > Make Prefab or by woora atlas.")] public TextAsset atlas;
        [Tooltip("atlas_0.png, atlas_1.png ... in this order.")] public Texture2D[] pages = new Texture2D[0];
        public Shader shader;
        public string clip = "";
        [Tooltip("What to wear at the start, where it differs from the rig's defaults.")] public Outfit[] outfits = new Outfit[0];
        [Tooltip("The expression at the start. An empty group means every group that has it. It covers what the clips do with that group; leave the list empty to see the default face of the rig and those of the clips.")] public Expression[] faces = new Expression[0];
        public Color tint = Color.white;
        public float pixelsPerUnit = 100, speed = 1;
        [Tooltip("How much moving this object swings hair and cloth.")] public float inertia = 1;
        [Tooltip("Turning this object swings hair and cloth too, and they hang toward the world's down.")] public bool feelTurning = true;
        [Tooltip("Called with the name of every event of the clips that play.")] public UnityEvent<string> onEvent = new UnityEvent<string>();

        /// <summary>The running figure: Skel.Set("blink", 1), Skel.Play("idle", 0.3f) ...</summary>
        public Skel Skel { get { if (skel == null) Build(); return skel; } }
        /// <summary>Start a clip. Lanes above 0 play on top of it: they cover the channels their clip has tracks for, or with add only add to them.</summary>
        public void Play(string name, float fade = 0.2f, int lane = 0, bool add = false, string ease = null) => Skel.Play(name, fade, lane, add, ease);
        public void Stop(int lane = 0, float fade = 0.2f, string ease = null) => Skel.Stop(lane, fade, ease);
        /// <summary>How much a whole lane counts, 0..1.</summary>
        public void Strength(int lane, float value) => Skel.Strength(lane, value);
        /// <summary>Skel.Event and Skel.Ended, but these listeners stay when the figure is built again, which makes a new Skel.</summary>
        public event Action<SkelEvent> Event;
        public event Action<string, int> Ended;
        void Heard(SkelEvent e) { Event?.Invoke(e); onEvent?.Invoke(e.Name); }
        void Done(string clip, int lane) { Ended?.Invoke(clip, lane); }
        public void Set(string name, float value) => Skel.Set(name, value);
        /// <summary>Hold the colour of a layer: Set("body.glow", "#ffffff"), Set("cheeks.color", "#ff9090"). null releases it.</summary>
        public void Set(string name, string color) => Skel.Set(name, color);
        /// <summary>Change one group of clothes. null or "none" takes it off.</summary>
        public void Wear(string group, string option) => Skel.Wear(group, option);
        /// <summary>Change the expression, in every group that has one of this name or in one group. "neutral" is the picture as drawn, and null leaves it to the clips. Without a time it takes as long as the rig says.</summary>
        public void Face(string name, string group = null, float fade = -1) => Skel.Face(name, group, fade);
        /// <summary>Run, Hold (chains keep the shape they have now) or Off (chains are stiff).</summary>
        public SkelPhysics Physics { get => Skel.Physics; set => Skel.Physics = value; }
        /// <summary>Put hair and cloth to rest where the object is now. Call it after a teleport, which is then not felt.</summary>
        public void ResetPhysics() { var s = Skel; last = transform.position; Turn(s); s.ResetPhysics(); }
        /// <summary>Put a bone's pivot at a place in the world, such as a foot on the ground.</summary>
        public void MoveTo(string bone, Vector3 world)
        {
            ToCanvas(world, out float x, out float y); Skel.MoveTo(bone, x, y);
        }
        /// <summary>The area of the rig at a place in the world, the one on top, or null.</summary>
        public string Hit(Vector3 world) { ToCanvas(world, out float x, out float y); return Skel.Hit(x, y); }

        void ToCanvas(Vector3 world, out float x, out float y) { var p = transform.InverseTransformPoint(world) * pixelsPerUnit; x = p.x + Skel.Rig.Width * 0.5f; y = Skel.Rig.Height - p.y; }
        /// <summary>A canvas point in this object's own space.</summary>
        internal Vector3 FromCanvas(float x, float y) => new Vector3((x - skel.Rig.Width * 0.5f) / pixelsPerUnit, (skel.Rig.Height - y) / pixelsPerUnit);
        /// <summary>The figure if it is there now. Does not build it, so a broken one is not tried again every frame.</summary>
        internal Skel Running => skel;

        // Clip.xy: this point in the picture that clips, x = -1 for none, and 8 more for a layer that adds. Clip.zw: 0..1 over the clipped picture's own mesh.
        // A layer seen outside another has Glow.a below 1: a half, or 0 if it adds. Then Clip.xy may lie anywhere, and Clip.zw is 0..1 over the picture that clips.
        [StructLayout(LayoutKind.Sequential)] struct Vertex { public Vector3 Pos; public Color32 Color; public Vector2 Uv; public Vector4 Clip; public Color32 Glow; }
        /// <summary>Part of the mesh: the triangles of Shape, showing the picture of Paint. They differ only for a clipped layer. Hole: what the shader cuts out of it, or null.</summary>
        struct Piece { public Layer Shape, Paint, Hole; public int Start; }
        struct Run { public Material Mat; public int First, Count; }
        enum Use { Draw, MaskOn, Masked, MaskOff, Outside } const int Uses = 5;
        enum Mix { Plain, Light, Multiply, Screen }            // Light: normal and add in one material, for a figure that has add. Any other keeps Plain

        Skel skel; Atlas sheet; Mesh mesh; bool stale, arranged, light; Vector3 last; float angle; int side; // where the object was, and how it was turned, when skel was last told
        bool[] drawable, easy, shown;                          // per layer; easy: clipped in the shader, without the stencil
        Vertex[] verts; int[] tris; Piece[] pieces; Run[] runs; Material[][] lists; int vertCount, triCount, pieceCount, runCount, orderSeen;
        Material[] mats; readonly List<(Shader, Texture2D, Use, Mix)> held = new List<(Shader, Texture2D, Use, Mix)>();
        static readonly VertexAttributeDescriptor[] Format =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3), new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2), new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord2, VertexAttributeFormat.UNorm8, 4)
        };

        void OnEnable() { if (skel == null) { if (rig != null) Build(); } else { GetComponent<MeshFilter>().sharedMesh = mesh; ResetPhysics(); Draw(); } } // Draw: it may have been told things since it was built
        void OnDisable() { Clear(); }
        void OnDestroy() { Clear(); } // whoever spoke to it while it was off has built it again
        void OnValidate() { stale = true; } // edited in the inspector

        void Clear()
        {
            Release(); if (skel != null) { skel.Event -= Heard; skel.Ended -= Done; } // it may be in the middle of telling
            skel = null;
        }
        /// <summary>Gives back what Lay has made.</summary>
        void Release()
        {
            if (mesh != null) { GetComponent<MeshFilter>().sharedMesh = null; Kill(mesh); }
            foreach (var k in held) if (--pool[k].Uses == 0) { Kill(pool[k].Mat); pool.Remove(k); }
            held.Clear(); mesh = null;
        }
        static void Kill(UnityEngine.Object o) { if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }

        public void Build()
        {
            stale = false; Clear(); if (rig == null) throw new InvalidOperationException("SkelPlayer needs a rig");
            if (atlas == null) { Debug.LogError($"{name}: SkelPlayer needs an atlas. Select {rig.name}.json and use Assets > Woora > Make Prefab", this); return; }
            sheet = Atlas.Load(atlas.text); var r = sheet.LoadRig(rig.text);
            foreach (var i in r.Issues) if (i.Level == "error") Debug.LogError($"{rig.name}: {i}", this); else Debug.LogWarning($"{rig.name}: {i}", this);
            string misfit = Misfit(sheet, pages); if (misfit != null) { Debug.LogError($"{name}: {misfit}", this); return; }
            if (!r.Ok) return; r = Again(r);
            var s = new Skel(r); if (!string.IsNullOrEmpty(clip)) try { s.Play(clip); } catch (ArgumentException e) { Debug.LogError($"{name}: {e.Message}", this); }
            foreach (var o in outfits) try { s.Wear(o.group, string.IsNullOrEmpty(o.option) ? null : o.option); } catch (ArgumentException e) { Debug.LogError($"{name}: {e.Message}", this); }
            foreach (var f in faces) if (!string.IsNullOrEmpty(f.face)) try { s.Face(f.face, string.IsNullOrEmpty(f.group) ? null : f.group, 0); } catch (ArgumentException e) { Debug.LogError($"{name}: {e.Message}", this); }
            last = transform.position; angle = 0; side = 0; Turn(s); s.Settle();
            Lay(r); skel = s; s.Event += Heard; s.Ended += Done; Draw();
        }
        /// <summary>Makes the mesh and all that has the size of a rig.</summary>
        void Lay(Rig r)
        {
            Release(); int n = r.Layers.Count, nv = 0, nt = 0; drawable = new bool[n]; easy = new bool[n]; shown = new bool[n];
            foreach (var l in r.Layers)
            {
                var m = l.Clip < 0 ? null : r.Layers[l.Clip]; drawable[l.Index] = l.Count > 0 && (m == null || m.Count > 0); if (!drawable[l.Index]) continue;
                easy[l.Index] = m != null && Rigid(r, l.Outside ? m : l) && PageOf(l) == PageOf(m); nv += l.Count + (m == null ? 0 : m.Count); nt += l.Tris.Length + (m == null ? 0 : m.Tris.Length);
            }
            verts = new Vertex[nv]; tris = new int[nt]; pieces = new Piece[2 * n]; runs = new Run[3 * n]; lists = new Material[3 * n + 1][]; mats = new Material[4 * Uses * sheet.Pages.Count]; arranged = false; light = r.Layers.Exists(l => l.Blend == Blend.Add);
            mesh = new Mesh { name = rig.name, hideFlags = HideFlags.HideAndDontSave, indexFormat = nv > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.MarkDynamic(); mesh.SetVertexBufferParams(nv, Format); mesh.SetVertexBufferData(verts, 0, 0, nv); // Unity reads the buffer before the first Draw fills it
            if (isActiveAndEnabled) GetComponent<MeshFilter>().sharedMesh = mesh; // built while it is off, it is shown once it is on
            var show = GetComponent<MeshRenderer>(); show.shadowCastingMode = ShadowCastingMode.Off; show.receiveShadows = false; show.lightProbeUsage = LightProbeUsage.Off; show.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }
        int PageOf(Layer l) => sheet.Images[l.Image].Page;
        /// <summary>Moves with one bone and never bends, so one matrix says where any point falls in the picture. A written mesh may show its picture turned or stretched.</summary>
        static bool Rigid(Rig r, Layer l)
        {
            if (l.Written || l.Warps.Count > 0 || l.Shapes.Count > 0 || l.Forms.Count > 0 || l.Lattice != null || r.Bones[l.BoneIx[0]].Volume != null) return false;
            for (int i = 0; i < l.Count; i++) if (l.BoneIx[4 * i] != l.BoneIx[0] || l.Weight[4 * i] < 0.9999f) return false; return true;
        }

        // ---- materials, shared by every player that shows the same page ----

        sealed class Shared { public Material Mat; public int Uses; }
        static readonly Dictionary<(Shader, Texture2D, Use, Mix), Shared> pool = new Dictionary<(Shader, Texture2D, Use, Mix), Shared>();
        Material Mat(int page, Use use, Mix mix = Mix.Plain)
        {
            int i = Uses * (4 * page + (int)mix) + (int)use; if (mats[i] != null) return mats[i];
            var k = (shader != null ? shader : Shader.Find("Woora/Layer"), textures[page], use, mix);
            if (!pool.TryGetValue(k, out var p))
            {
                p = pool[k] = new Shared { Mat = new Material(k.Item1) { name = textures[page].name, mainTexture = textures[page], hideFlags = HideFlags.HideAndDontSave } };
                if (use == Use.Masked || use == Use.Outside) p.Mat.SetFloat("_StencilComp", (float)(use == Use.Masked ? CompareFunction.Equal : CompareFunction.NotEqual));
                if (use == Use.MaskOn || use == Use.MaskOff) { p.Mat.EnableKeyword("SKEL_MASK"); p.Mat.SetFloat("_ColorMask", 0); p.Mat.SetFloat("_StencilOp", (float)(use == Use.MaskOn ? StencilOp.Replace : StencilOp.Zero)); }
                if (mix != Mix.Plain)
                {
                    p.Mat.EnableKeyword("SKEL_BLEND"); void Set(string name, BlendMode how) => p.Mat.SetFloat(name, (float)how);
                    Set("_SrcBlend", mix == Mix.Multiply ? BlendMode.DstColor : BlendMode.One); if (mix == Mix.Screen) Set("_DstBlend", BlendMode.OneMinusSrcColor);
                    if (mix == Mix.Multiply) { Set("_SrcAlpha", BlendMode.Zero); Set("_DstAlpha", BlendMode.One); } // where nothing is below, there is nothing to darken
                }
            }
            p.Uses++; held.Add(k); return mats[i] = p.Mat;
        }

        Mix MixOf(Layer l) => l.Blend == Blend.Multiply ? Mix.Multiply : l.Blend == Blend.Screen ? Mix.Screen : light ? Mix.Light : Mix.Plain;

        // ---- the mesh ----

        /// <summary>Lays out the layers that are drawn, back to front. Needed only when that set or their order changes.
        /// The buffers hold any order: at worst every clipped layer brings its own mask, which Build counts, and needs three runs.</summary>
        void Arrange()
        {
            vertCount = triCount = pieceCount = runCount = 0; int mask = -1; Run off = default; arranged = true; var order = skel.DrawOrder; orderSeen = skel.OrderVersion;
            for (int i = 0; i < order.Count; i++)
            {
                var l = skel.Rig.Layers[order[i]]; if (!shown[l.Index]) continue; var m = l.Clip < 0 ? null : skel.Rig.Layers[l.Clip];
                // A clipped layer is drawn on the mesh of the layer that clips it, and the shader multiplies the two alphas.
                // That needs a rigid layer on the same page. Any other gets a stencil mask, with a harder edge and three more draw calls.
                // A layer seen outside another keeps its own mesh, since it reaches past the other one, and there it is the other one that must be rigid.
                int want = m == null || easy[l.Index] ? -1 : m.Index;
                if (mask != want)
                {
                    if (mask >= 0) runs[runCount++] = off; // so that the mask cannot leak to the next figure
                    if (want >= 0) { Add(m, m, Use.MaskOn); off = runs[runCount - 1]; off.Mat = Mat(PageOf(m), Use.MaskOff); }
                    mask = want;
                }
                if (want >= 0) Add(l, l, l.Outside ? Use.Outside : Use.Masked); else if (l.Outside) Add(l, l, Use.Draw, m); else Add(m ?? l, l, Use.Draw);
            }
            if (mask >= 0) runs[runCount++] = off;
            mesh.subMeshCount = runCount; var list = lists[runCount] ?? (lists[runCount] = new Material[runCount]);
            for (int i = 0; i < runCount; i++) { mesh.SetTriangles(tris, runs[i].First, runs[i].Count, i, false); list[i] = runs[i].Mat; }
            GetComponent<MeshRenderer>().sharedMaterials = list;
        }

        void Add(Layer shape, Layer paint, Use use, Layer hole = null)
        {
            var mat = Mat(PageOf(paint), use, use == Use.MaskOn ? Mix.Plain : MixOf(paint)); float add = paint.Blend == Blend.Add ? 8 : 0; pieces[pieceCount++] = new Piece { Shape = shape, Paint = paint, Hole = hole, Start = vertCount };
            if (runCount > 0 && runs[runCount - 1].Mat == mat && use != Use.MaskOn) runs[runCount - 1].Count += shape.Tris.Length;
            else runs[runCount++] = new Run { Mat = mat, First = triCount, Count = shape.Tris.Length };
            for (int i = 0; i < shape.Tris.Length; i++) tris[triCount++] = shape.Tris[i] + vertCount;
            var e = sheet.Images[shape.Image]; var p = sheet.Pages[e.Page]; bool clipped = shape != paint;
            for (int i = 0; i < shape.Count; i++)
            {
                ref var v = ref verts[vertCount++]; var uv = new Vector2((e.X + shape.Uv[2 * i]) / p.W, 1 - (e.Y + shape.Uv[2 * i + 1]) / p.H);
                v.Uv = uv; v.Clip = clipped ? new Vector4(uv.x + add, uv.y, 0, 0) : new Vector4(add - 1, 0, 0, 0);
            }
        }

        void LateUpdate() { if (!Application.isPlaying) { if (stale && rig != null) Build(); else if (skel != null && Turn(skel)) { skel.ResetPhysics(); Draw(); } } else if (skel != null) Advance(Time.deltaTime); }

        /// <summary>Move time forward and redraw. Called by itself every frame in play mode.</summary>
        public void Advance(float seconds)
        {
            Turn(Skel); // first: Moved is along the axes the figure has after it
            var d = transform.InverseTransformVector(transform.position - last) * (pixelsPerUnit * inertia); last = transform.position;
            Skel.Moved(d.x, -d.y); Skel.Update(seconds * speed); if (skel != null) Draw(); // a listener may have switched this object off
        }

        /// <summary>Tell the springs how far the object has turned about the figure's origin since the last time. False if it has not.</summary>
        bool Turn(Skel s)
        {
            float was = angle; int old = side; if (!feelTurning) { angle = 0; side = 0; } else Facing(transform.localToWorldMatrix, ref angle, ref side);
            float d = angle - was; d -= 360 * Mathf.Round(d / 360); if (d == 0) return false;
            if (side != old) d += d > 0 ? 360 : -360; // mirrored in one go: more than a quarter turn is a jump, which the springs do not feel
            s.Turned(d, s.Rig.Width * 0.5f, s.Rig.Height); return true;
        }

        /// <summary>The clockwise angle on screen of the object's up axis, in degrees, as the figure has it before it is mirrored, and side: -1 when it is mirrored, else 1.
        /// A left-right flip of an upright figure is no turn. Both stay as they are while the figure is seen edge-on, where they say nothing.</summary>
        static void Facing(in Matrix4x4 m, ref float angle, ref int side)
        {
            float det = m.m00 * m.m11 - m.m01 * m.m10, full = (m.m00 * m.m00 + m.m10 * m.m10 + m.m20 * m.m20) * (m.m01 * m.m01 + m.m11 * m.m11 + m.m21 * m.m21);
            if (!(det * det > 1e-4f * full)) return;
            side = det < 0 ? -1 : 1; angle = side * Mathf.Atan2(m.m01, m.m11) * Mathf.Rad2Deg;
        }

        public void Draw()
        {
            foreach (var l in skel.Rig.Layers) { bool on = drawable[l.Index] && skel.Alpha(l) > 0; if (on != shown[l.Index]) { shown[l.Index] = on; arranged = false; } } // alpha is 0 for what is not worn, too
            if (!arranged || orderSeen != skel.OrderVersion) Arrange();
            float k = 1 / pixelsPerUnit, cx = skel.Rig.Width * 0.5f, h = skel.Rig.Height, x0 = float.MaxValue, y0 = x0, x1 = float.MinValue, y1 = x1;
            for (int i = 0; i < pieceCount; i++)
            {
                var p = pieces[i]; var from = skel.Vertices(p.Shape); int n = p.Shape.Count; var c = tint; c.a *= skel.Alpha(p.Paint); skel.Colors(p.Paint, out float cr, out float cg, out float cb, out float gr, out float gg, out float gb);
                Color32 glow = new Color(gr * c.r, gg * c.g, gb * c.b, p.Hole == null ? 1 : p.Paint.Blend == Blend.Add ? 0 : 0.5f); c.r *= cr; c.g *= cg; c.b *= cb; Color32 color = c;
                for (int j = 0; j < n; j++)
                {
                    float x = (from[2 * j] - cx) * k, y = (h - from[2 * j + 1]) * k; ref var v = ref verts[p.Start + j]; v.Pos.x = x; v.Pos.y = y; v.Color = color; v.Glow = glow;
                    if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y;
                }
                if (p.Shape != p.Paint || p.Hole != null) Project(p, from, n);
            }
            mesh.SetVertexBufferData(verts, 0, 0, vertCount, 0, MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
            var b = new Bounds(); if (vertCount > 0) b.SetMinMax(new Vector3(x0, y0), new Vector3(x1, y1)); mesh.bounds = b;
        }

        /// <summary>For each corner of the clipping mesh, where it falls in the clipped picture: back through the matrix of that layer's bone. With a hole, for each corner of the layer, where it falls in the picture of the hole.</summary>
        void Project(Piece p, float[] from, int n)
        {
            var l = p.Hole ?? p.Paint; var m = skel.World[l.BoneIx[0]]; if (skel.Motion(l, out var o)) m = new Mat { A = m.A * o.A + m.C * o.B, B = m.B * o.A + m.D * o.B, C = m.A * o.C + m.C * o.D, D = m.B * o.C + m.D * o.D, Tx = m.X(o.Tx, o.Ty), Ty = m.Y(o.Tx, o.Ty) }; float det = m.A * m.D - m.B * m.C; var e = sheet.Images[l.Image]; var page = sheet.Pages[e.Page];
            float q = Mathf.Abs(det) < 1e-9f ? 0 : 1 / det, pw = 1f / page.W, ph = 1f / page.H, sw = 1f / (l.W + 2), sh = 1f / (l.H + 2); // a layer's mesh reaches one pixel past its picture
            for (int j = 0; j < n; j++)
            {
                float x = from[2 * j] - m.Tx, y = from[2 * j + 1] - m.Ty, u = (m.D * x - m.C * y) * q - l.X, w = (m.A * y - m.B * x) * q - l.Y; ref var v = ref verts[p.Start + j];
                var at = new Vector2((e.X + u) * pw, 1 - (e.Y + w) * ph); if (p.Hole == null) v.Uv = at; else { v.Clip.x = at.x; v.Clip.y = at.y; }
                v.Clip.z = q == 0 ? -1 : (u + 1) * sw; v.Clip.w = (w + 1) * sh;
            }
        }
    }
}
