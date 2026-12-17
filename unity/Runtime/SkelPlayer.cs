using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace Skel2D
{
    /// <summary>
    /// Shows a skel2d rig as one mesh, so a figure with a one-page atlas is one draw call. The origin is the bottom centre of the canvas.
    /// </summary>
    [ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(SortingGroup), typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class SkelPlayer : MonoBehaviour
    {
        [Serializable] public struct Outfit { public string group; [Tooltip("Empty or none: wear nothing.")] public string option; }

        public TextAsset rig;
        [Tooltip("atlas.json, written by Assets > Skel2D > Make Prefab or by skel atlas.")] public TextAsset atlas;
        [Tooltip("atlas_0.png, atlas_1.png ... in this order.")] public Texture2D[] pages = new Texture2D[0];
        public Shader shader;
        public string clip = "";
        [Tooltip("What to wear at the start, where it differs from the rig's defaults.")] public Outfit[] outfits = new Outfit[0];
        public Color tint = Color.white;
        public float pixelsPerUnit = 100, speed = 1;
        [Tooltip("How much moving this object swings hair and cloth.")] public float inertia = 1;

        /// <summary>The running figure: Skel.Set("blink", 1), Skel.Play("idle", 0.3f) ...</summary>
        public Skel Skel { get { if (skel == null) Build(); return skel; } }
        public void Play(string name, float fade = 0.2f) => Skel.Play(name, fade);
        public void Set(string name, float value) => Skel.Set(name, value);
        /// <summary>Change one group of clothes. null or "none" takes it off.</summary>
        public void Wear(string group, string option) => Skel.Wear(group, option);
        /// <summary>Put a bone's pivot at a place in the world, such as a foot on the ground.</summary>
        public void MoveTo(string bone, Vector3 world)
        {
            var p = transform.InverseTransformPoint(world) * pixelsPerUnit; float x = p.x + Skel.Rig.Width * 0.5f, y = Skel.Rig.Height - p.y;
            Skel.MoveTo(bone, x, y);
        }

        // Clip.xy: this point in the picture that clips, x = -1 for none. Clip.zw: 0..1 over the clipped picture's own mesh.
        [StructLayout(LayoutKind.Sequential)] struct Vertex { public Vector3 Pos; public Color32 Color; public Vector2 Uv; public Vector4 Clip; }
        /// <summary>Part of the mesh: the triangles of Shape, showing the picture of Paint. They differ only for a clipped layer.</summary>
        struct Piece { public Layer Shape, Paint; public int Start; }
        struct Run { public Material Mat; public int First, Count; }
        enum Use { Draw, MaskOn, Masked, MaskOff }

        Skel skel; Atlas sheet; Mesh mesh; bool stale, arranged; Vector3 last;
        bool[] drawable, easy, shown;                          // per layer; easy: clipped in the shader, without the stencil
        Vertex[] verts; int[] tris; Piece[] pieces; Run[] runs; Material[][] lists; int vertCount, triCount, pieceCount, runCount;
        Material[] mats; readonly List<(Shader, Texture2D, Use)> held = new List<(Shader, Texture2D, Use)>();
        static readonly VertexAttributeDescriptor[] Format =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3), new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2), new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 4)
        };

        void OnEnable() { if (skel == null && rig != null) Build(); last = transform.position; }
        void OnDisable() { Clear(); }
        void OnValidate() { stale = true; } // edited in the inspector

        void Clear()
        {
            if (mesh != null) { GetComponent<MeshFilter>().sharedMesh = null; Kill(mesh); }
            foreach (var k in held) if (--pool[k].Uses == 0) { Kill(pool[k].Mat); pool.Remove(k); }
            held.Clear(); mesh = null; skel = null;
        }
        static void Kill(UnityEngine.Object o) { if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }

        public void Build()
        {
            stale = false; Clear(); if (rig == null) throw new InvalidOperationException("SkelPlayer needs a rig");
            if (atlas == null) { Debug.LogError($"{name}: SkelPlayer needs an atlas. Select {rig.name}.json and use Assets > Skel2D > Make Prefab", this); return; }
            sheet = Atlas.Load(atlas.text); var r = sheet.LoadRig(rig.text);
            foreach (var i in r.Issues) if (i.Level == "error") Debug.LogError($"{rig.name}: {i}", this); else Debug.LogWarning($"{rig.name}: {i}", this);
            for (int i = 0; i < sheet.Pages.Count; i++)
            {
                var t = i < pages.Length ? pages[i] : null; var p = sheet.Pages[i]; if (t != null && Mathf.Abs(t.width * p.H / (float)(t.height * p.W) - 1) < 0.01f) continue;
                Debug.LogError($"{name}: page {i} should be {p.Image}, {p.W}x{p.H}" + (t == null ? "" : $", but {t.name} is {t.width}x{t.height}. Pack the atlas again"), this); return;
            }
            if (!r.Ok) return;
            var s = new Skel(r); if (!string.IsNullOrEmpty(clip)) s.Play(clip);
            foreach (var o in outfits) try { s.Wear(o.group, string.IsNullOrEmpty(o.option) ? null : o.option); } catch (ArgumentException e) { Debug.LogError($"{name}: {e.Message}", this); }
            s.Settle();

            int n = r.Layers.Count, nv = 0, nt = 0; drawable = new bool[n]; easy = new bool[n]; shown = new bool[n];
            foreach (var l in r.Layers)
            {
                var m = l.Clip < 0 ? null : r.Layers[l.Clip]; drawable[l.Index] = l.Count > 0 && (m == null || m.Count > 0); if (!drawable[l.Index]) continue;
                easy[l.Index] = m != null && Rigid(r, l) && PageOf(l) == PageOf(m); nv += l.Count + (m == null ? 0 : m.Count); nt += l.Tris.Length + (m == null ? 0 : m.Tris.Length);
            }
            verts = new Vertex[nv]; tris = new int[nt]; pieces = new Piece[2 * n]; runs = new Run[3 * n]; lists = new Material[3 * n + 1][]; mats = new Material[4 * sheet.Pages.Count]; arranged = false;
            mesh = new Mesh { name = rig.name, hideFlags = HideFlags.HideAndDontSave, indexFormat = nv > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.MarkDynamic(); mesh.SetVertexBufferParams(nv, Format); GetComponent<MeshFilter>().sharedMesh = mesh;
            var show = GetComponent<MeshRenderer>(); show.shadowCastingMode = ShadowCastingMode.Off; show.receiveShadows = false; show.lightProbeUsage = LightProbeUsage.Off; show.reflectionProbeUsage = ReflectionProbeUsage.Off;
            skel = s; Draw();
        }
        int PageOf(Layer l) => sheet.Images[l.Image].Page;
        /// <summary>Moves with one bone and never bends, so one matrix says where any point falls in the picture.</summary>
        static bool Rigid(Rig r, Layer l)
        {
            if (l.Warps.Count > 0 || r.Bones[l.BoneIx[0]].Volume != null) return false;
            for (int i = 0; i < l.Count; i++) if (l.BoneIx[4 * i] != l.BoneIx[0] || l.Weight[4 * i] < 0.9999f) return false; return true;
        }

        // ---- materials, shared by every player that shows the same page ----

        sealed class Shared { public Material Mat; public int Uses; }
        static readonly Dictionary<(Shader, Texture2D, Use), Shared> pool = new Dictionary<(Shader, Texture2D, Use), Shared>();
        Material Mat(int page, Use use)
        {
            int i = 4 * page + (int)use; if (mats[i] != null) return mats[i];
            var k = (shader != null ? shader : Shader.Find("Skel2D/Layer"), pages[page], use);
            if (!pool.TryGetValue(k, out var p))
            {
                p = pool[k] = new Shared { Mat = new Material(k.Item1) { name = pages[page].name, mainTexture = pages[page], hideFlags = HideFlags.HideAndDontSave } };
                if (use == Use.Masked) p.Mat.SetFloat("_StencilComp", (float)CompareFunction.Equal);
                if (use == Use.MaskOn || use == Use.MaskOff) { p.Mat.EnableKeyword("SKEL_MASK"); p.Mat.SetFloat("_ColorMask", 0); p.Mat.SetFloat("_StencilOp", (float)(use == Use.MaskOn ? StencilOp.Replace : StencilOp.Zero)); }
            }
            p.Uses++; held.Add(k); return mats[i] = p.Mat;
        }

        // ---- the mesh ----

        /// <summary>Lays out the layers that are drawn, back to front. Needed only when that set changes.</summary>
        void Arrange()
        {
            vertCount = triCount = pieceCount = runCount = 0; int mask = -1; Run off = default; arranged = true;
            foreach (var l in skel.Rig.Layers)
            {
                if (!shown[l.Index]) continue; var m = l.Clip < 0 ? null : skel.Rig.Layers[l.Clip];
                // A clipped layer is drawn on the mesh of the layer that clips it, and the shader multiplies the two alphas.
                // That needs a rigid layer on the same page. Any other gets a stencil mask, with a harder edge and three more draw calls.
                int want = m == null || easy[l.Index] ? -1 : m.Index;
                if (mask != want)
                {
                    if (mask >= 0) runs[runCount++] = off; // so that the mask cannot leak to the next figure
                    if (want >= 0) { Add(m, m, Use.MaskOn); off = runs[runCount - 1]; off.Mat = Mat(PageOf(m), Use.MaskOff); }
                    mask = want;
                }
                if (want >= 0) Add(l, l, Use.Masked); else Add(m ?? l, l, Use.Draw);
            }
            if (mask >= 0) runs[runCount++] = off;
            mesh.subMeshCount = runCount; var list = lists[runCount] ?? (lists[runCount] = new Material[runCount]);
            for (int i = 0; i < runCount; i++) { mesh.SetTriangles(tris, runs[i].First, runs[i].Count, i, false); list[i] = runs[i].Mat; }
            GetComponent<MeshRenderer>().sharedMaterials = list;
        }

        void Add(Layer shape, Layer paint, Use use)
        {
            var mat = Mat(PageOf(paint), use); pieces[pieceCount++] = new Piece { Shape = shape, Paint = paint, Start = vertCount };
            if (runCount > 0 && runs[runCount - 1].Mat == mat && use != Use.MaskOn) runs[runCount - 1].Count += shape.Tris.Length;
            else runs[runCount++] = new Run { Mat = mat, First = triCount, Count = shape.Tris.Length };
            for (int i = 0; i < shape.Tris.Length; i++) tris[triCount++] = shape.Tris[i] + vertCount;
            var e = sheet.Images[shape.Image]; var p = sheet.Pages[e.Page]; bool clipped = shape != paint;
            for (int i = 0; i < shape.Count; i++)
            {
                ref var v = ref verts[vertCount++]; var uv = new Vector2((e.X + shape.Uv[2 * i]) / p.W, 1 - (e.Y + shape.Uv[2 * i + 1]) / p.H);
                v.Uv = uv; v.Clip = clipped ? new Vector4(uv.x, uv.y, 0, 0) : new Vector4(-1, 0, 0, 0);
            }
        }

        void LateUpdate() { if (!Application.isPlaying) { if (stale && rig != null) Build(); } else if (skel != null) Advance(Time.deltaTime); }

        /// <summary>Move time forward and redraw. Called by itself every frame in play mode.</summary>
        public void Advance(float seconds)
        {
            var d = transform.InverseTransformVector(transform.position - last) * (pixelsPerUnit * inertia); last = transform.position;
            Skel.Moved(d.x, -d.y); Skel.Update(seconds * speed); Draw();
        }

        public void Draw()
        {
            foreach (var l in skel.Rig.Layers) { bool on = drawable[l.Index] && skel.Alpha(l) > 0; if (on != shown[l.Index]) { shown[l.Index] = on; arranged = false; } } // alpha is 0 for what is not worn, too
            if (!arranged) Arrange();
            float k = 1 / pixelsPerUnit, cx = skel.Rig.Width * 0.5f, h = skel.Rig.Height, x0 = float.MaxValue, y0 = x0, x1 = float.MinValue, y1 = x1;
            for (int i = 0; i < pieceCount; i++)
            {
                var p = pieces[i]; var from = skel.Vertices(p.Shape); int n = p.Shape.Count; var c = tint; c.a *= skel.Alpha(p.Paint); Color32 color = c;
                for (int j = 0; j < n; j++)
                {
                    float x = (from[2 * j] - cx) * k, y = (h - from[2 * j + 1]) * k; ref var v = ref verts[p.Start + j]; v.Pos.x = x; v.Pos.y = y; v.Color = color;
                    if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y;
                }
                if (p.Shape != p.Paint) Project(p, from, n);
            }
            mesh.SetVertexBufferData(verts, 0, 0, vertCount, 0, MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
            var b = new Bounds(); if (vertCount > 0) b.SetMinMax(new Vector3(x0, y0), new Vector3(x1, y1)); mesh.bounds = b;
        }

        /// <summary>For each corner of the clipping mesh, where it falls in the clipped picture: back through the matrix of that layer's bone.</summary>
        void Project(Piece p, float[] from, int n)
        {
            var l = p.Paint; var m = skel.World[l.BoneIx[0]]; float det = m.A * m.D - m.B * m.C; var e = sheet.Images[l.Image]; var page = sheet.Pages[e.Page];
            float q = Mathf.Abs(det) < 1e-9f ? 0 : 1 / det, pw = 1f / page.W, ph = 1f / page.H, sw = 1f / (l.W + 2), sh = 1f / (l.H + 2); // a layer's mesh reaches one pixel past its picture
            for (int j = 0; j < n; j++)
            {
                float x = from[2 * j] - m.Tx, y = from[2 * j + 1] - m.Ty, u = (m.D * x - m.C * y) * q - l.X, w = (m.A * y - m.B * x) * q - l.Y; ref var v = ref verts[p.Start + j];
                v.Uv.x = (e.X + u) * pw; v.Uv.y = 1 - (e.Y + w) * ph; v.Clip.z = q == 0 ? -1 : (u + 1) * sw; v.Clip.w = (w + 1) * sh;
            }
        }
    }
}
