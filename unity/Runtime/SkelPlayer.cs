using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Unity.Collections;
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
        /// <summary>Put the top of a group into the trousers or over them, whichever was put on first. null leaves it to that again: what is put on later goes over.</summary>
        public void Tuck(string group, bool? into) => Skel.Tuck(group, into);
        /// <summary>Cuts a layer, and what is clipped into it, along a stroke through the world, such as where a finger went. Gives the number of pieces that come off: they fall to Skel.Floor.</summary>
        public int Cut(string layer, params Vector3[] stroke) => Cut(new[] { layer }, stroke);
        /// <summary>Cuts several layers with one stroke, which Uncut takes back as one.</summary>
        public int Cut(string[] layers, params Vector3[] stroke)
        {
            var p = new float[2 * stroke.Length]; var s = Skel; for (int i = 0; i < stroke.Length; i++) ToCanvas(stroke[i], out p[2 * i], out p[2 * i + 1]); return s.Cut(layers, p);
        }
        /// <summary>Takes back the last cut. False when there is none.</summary>
        public bool Uncut() => Skel.Uncut();
        /// <summary>Takes hold of a layer at a place in the world, such as where a finger is. Gives a number for Drag and Drop, or 0 when the layer is not there; null for whatever is in front. Radius is in canvas pixels, see Skel.Grab.</summary>
        public int Grab(string layer, Vector3 at, float radius = 0) => Grab(layer == null ? null : new[] { layer }, at, radius);
        /// <summary>Takes hold of several layers at once, which give way together.</summary>
        public int Grab(string[] layers, Vector3 at, float radius = 0) { ToCanvas(at, out float x, out float y); return Skel.Grab(layers, x, y, radius); }
        /// <summary>Moves a hand to a place in the world. False when it holds nothing any more.</summary>
        public bool Drag(int hand, Vector3 to) { ToCanvas(to, out float x, out float y); return Skel.Drag(hand, x, y); }
        /// <summary>Lets go. What was held swings back, or with keep stays bent as it is.</summary>
        public bool Drop(int hand, bool keep = false) => Skel.Drop(hand, keep);
        /// <summary>Picks up a piece that has come off, at a place in the world. Gives a number for Drag, Turn, Drop and Weld, or 0 when no piece is there.</summary>
        public int Pick(Vector3 at) { ToCanvas(at, out float x, out float y); return Skel.Pick(x, y); }
        /// <summary>Turns a piece in the hand to so many degrees clockwise from how it was when it was cut.</summary>
        public bool Turn(int hand, float degrees) => Skel.Turn(hand, degrees);
        /// <summary>Welds a layer onto another where the two lie on one another now. With a fade only what is that near to the weld, in canvas pixels, follows. False when they do not meet.</summary>
        public bool Weld(string layer, string onto, float fade = 0) => Skel.Weld(layer, onto, fade);
        /// <summary>The same along a seam through the world.</summary>
        public bool Weld(string layer, string onto, float fade, Vector3[] seam)
        {
            var p = new float[2 * seam.Length]; for (int i = 0; i < seam.Length; i++) ToCanvas(seam[i], out p[2 * i], out p[2 * i + 1]); return Skel.Weld(layer, onto, fade, p);
        }
        /// <summary>Welds the piece that a hand holds onto one of these layers, or without names onto the one it was cut from.</summary>
        public bool Weld(int hand, params string[] onto) => Skel.Weld(hand, onto);
        /// <summary>Undoes the last weld, or all of them. False when there is none.</summary>
        public bool Unweld(bool all = false) => Skel.Unweld(all);
        /// <summary>Undoes what holds this layer and its pieces.</summary>
        public bool Unweld(string layer) => Skel.Unweld(layer);
        /// <summary>Takes back the last bend that was kept, or all of them. False when there is none.</summary>
        public bool Unbend(bool all = false) => Skel.Unbend(all);
        /// <summary>Makes a layer whole again, or every layer.</summary>
        public void Mend(string layer = null) => Skel.Mend(layer);
        /// <summary>Takes away the pieces that have come off.</summary>
        public void Sweep() => Skel.Sweep();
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
        // Places change every frame, colours seldom and the pictures of clipped layers only, so each of the three has a stream of its own and is sent alone.
        [StructLayout(LayoutKind.Sequential)] struct Dye { public Color32 Color, Glow; }
        [StructLayout(LayoutKind.Sequential)] struct Spot { public Vector2 Uv; public Vector4 Clip; }
        /// <summary>Part of the mesh: the triangles of Shape, showing the picture of Paint. They differ only for a clipped layer. Hole: what the shader cuts out of it, or null.</summary>
        struct Piece { public Layer Shape, Paint, Hole; public int Start; public Dye Dye; }
        struct Run { public Material Mat; public int First, Count; }
        enum Use { Draw, MaskOn, Masked, MaskOff, Outside } const int Uses = 5;
        enum Mix { Plain, Light, Multiply, Screen }            // Light: normal and add in one material, for a figure that has add. Any other keeps Plain

        Skel skel; Atlas sheet; Mesh mesh; bool stale, arranged, light; Vector3 last; float angle; int side; // where the object was, and how it was turned, when skel was last told
        bool[] drawable, easy, shown;                          // per layer; easy: clipped in the shader, without the stencil
        Dye[] dyes; int[] tris; Piece[] pieces; Run[] runs; Material[][] lists; int vertCount, triCount, pieceCount, runCount, orderSeen, meshSeen, bendSeen;
        Material[] mats; readonly List<(Shader, Texture2D, Use, Mix)> held = new List<(Shader, Texture2D, Use, Mix)>();
        static readonly VertexAttributeDescriptor[] Format =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3, 0), new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4, 1),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2, 2), new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 4, 2),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord2, VertexAttributeFormat.UNorm8, 4, 1)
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
            Free();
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
            Release(); meshSeen = skel == null ? 0 : skel.MeshVersion; int n = r.Layers.Count, nv = 0, nt = 0; drawable = new bool[n]; easy = new bool[n]; shown = new bool[n];
            foreach (var l in r.Layers)
            {
                var m = l.Clip < 0 ? null : r.Layers[l.Clip]; drawable[l.Index] = l.Count > 0 && (m == null || m.Count > 0); if (!drawable[l.Index]) continue;
                easy[l.Index] = m != null && m.Loose == 0 && Rigid(r, l.Outside ? m : l) && PageOf(l) == PageOf(m); nv += l.Count + (m == null ? 0 : m.Count); nt += l.Tris.Length + (m == null ? 0 : m.Tris.Length);
            }
            Reserve(r, nv, 2 * n); dyes = new Dye[nv]; tris = new int[nt]; pieces = new Piece[2 * n]; runs = new Run[3 * n]; lists = new Material[3 * n + 1][]; mats = new Material[4 * Uses * sheet.Pages.Count]; arranged = false; light = r.Layers.Exists(l => l.Blend == Blend.Add);
            mesh = new Mesh { name = rig.name, hideFlags = HideFlags.HideAndDontSave, indexFormat = nv > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.MarkDynamic(); mesh.SetVertexBufferParams(nv, Format); Send(places, 0, nv, 0); Send(dyes, 0, nv, 1); Send(spots, 0, nv, 2); // Unity reads the buffer before the first Draw fills it
            if (isActiveAndEnabled) GetComponent<MeshFilter>().sharedMesh = mesh; // built while it is off, it is shown once it is on
            var show = GetComponent<MeshRenderer>(); show.shadowCastingMode = ShadowCastingMode.Off; show.receiveShadows = false; show.lightProbeUsage = LightProbeUsage.Off; show.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }
        int PageOf(Layer l) => sheet.Images[l.Image].Page;
        /// <summary>Moves with one bone and never bends, so one matrix says where any point falls in the picture. A written mesh may show its picture turned or stretched.</summary>
        static bool Rigid(Rig r, Layer l)
        {
            if (l.Written || l.Sliced || l.Warps.Count > 0 || l.Shapes.Count > 0 || l.Tucks.Count > 0 || l.Forms.Count > 0 || l.Lattice != null || r.Bones[l.BoneIx[0]].Volume != null) return false;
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
                int want = m == null || easy[l.Index] && !skel.Dented(l.Outside ? m : l) ? -1 : m.Index;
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
                var uv = new Vector2((e.X + shape.Uv[2 * i]) / p.W, 1 - (e.Y + shape.Uv[2 * i + 1]) / p.H);
                spots[vertCount++] = new Spot { Uv = uv, Clip = clipped ? new Vector4(uv.x + add, uv.y, 0, 0) : new Vector4(add - 1, 0, 0, 0) };
            }
        }

        void LateUpdate() { if (!Application.isPlaying) { if (stale && rig != null) Build(); else if (skel != null && Turn(skel)) { skel.ResetPhysics(); Draw(); } } else if (skel != null) { Step(Time.deltaTime); if (skel != null) DrawLater(); } }

        /// <summary>Move time forward and redraw. In play mode this happens by itself every frame.</summary>
        public void Advance(float seconds) { Step(seconds); if (skel != null) Draw(); } // a listener may have switched this object off
        void Step(float seconds)
        {
            Turn(Skel); // first: Moved is along the axes the figure has after it
            var d = transform.InverseTransformVector(transform.position - last) * (pixelsPerUnit * inertia); last = transform.position;
            Skel.Moved(d.x, -d.y); Skel.Update(seconds * speed);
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
    }
}
