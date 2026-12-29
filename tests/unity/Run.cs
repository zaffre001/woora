// Copied by tests/unity/test.sh into a Unity project of its own, as Assets/Check/Run.cs. Not part of the package.
// Look: what the checks share. Run: the check in Play Mode and in a built player, which plays each figure for a while and then looks at it.
// Urp.cs and Follow.cs, which test.sh copies beside this one only where they belong, add to it through Look.Ways and Look.Follow.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using Woora;

namespace WooraCheck
{
    /// <summary>A figure to check: the prefab that Make Prefab made, and the pose and picture of woora view.</summary>
    [Serializable] public struct Case { public string name, clip; public float t; public SkelPlayer prefab; public TextAsset want, follow; }

    public static class Look
    {
        public static bool Failed;
        public static string ReportPath, PictureDir;
        /// <summary>A way to draw: what to do to the camera first, and the end of the name in the report. One, which does nothing, unless a render pipeline has several renderers.</summary>
        public struct Way { public string Name; public Action<Camera> Set; }
        public static Way[] Ways = { new Way { Name = "" } };
        /// <summary>Checks that a figure follows a face, if the VTuber module is in the project.</summary>
        public static Func<string, Case, IEnumerator> Follow;
        public static void Say(string s) { Debug.Log("WOORA-CHECK " + s); if (!string.IsNullOrEmpty(ReportPath)) File.AppendAllText(ReportPath, s + "\n"); }
        public static void Ok(string what, bool ok, string more = "") { if (!ok) Failed = true; Say((ok ? "ok   " : "FAIL ") + what + (more == "" ? "" : "  " + more)); }

        /// <summary>Errors, exceptions and failed asserts that Unity logs while a check runs.</summary>
        public static readonly List<string> Heard = new List<string>();
        public static void Listen(string m, string stack, LogType t)
        {
            if (t == LogType.Error || t == LogType.Exception || t == LogType.Assert) Heard.Add(t + ": " + m + (t == LogType.Exception ? " " + stack.Split('\n')[0] : ""));
        }
        public static void NothingHeard(string where) { Ok(where + ": no errors or exceptions", Heard.Count == 0, string.Join(" | ", Heard)); Heard.Clear(); }

        /// <summary>The mesh is there, has vertices and materials, and its bounds are those of a figure on its canvas.</summary>
        public static void Mesh(string where, SkelPlayer p)
        {
            var mf = p.GetComponent<MeshFilter>(); var mesh = mf == null ? null : mf.sharedMesh; Ok(where + ": a mesh", mesh != null); if (mesh == null) return;
            Ok(where + ": vertices", mesh.vertexCount > 0, mesh.vertexCount + " vertices, " + mesh.subMeshCount + " submeshes");
            var mats = p.GetComponent<MeshRenderer>().sharedMaterials; bool all = mats.Length > 0 && mesh.subMeshCount == mats.Length;
            foreach (var m in mats) all &= m != null && m.mainTexture != null; Ok(where + ": a material with a page for each submesh", all, mats.Length + " materials");
            var b = mesh.bounds; float w = p.Skel.Rig.Width / p.pixelsPerUnit, h = p.Skel.Rig.Height / p.pixelsPerUnit;
            bool finite = !float.IsNaN(b.size.x) && !float.IsInfinity(b.size.x) && !float.IsNaN(b.size.y) && !float.IsInfinity(b.size.y);
            Ok(where + ": bounds of a figure", finite && b.size.x > 0.05f * w && b.size.y > 0.05f * h && b.size.x < 3 * w && b.size.y < 3 * h, $"{b.size.x:0.00} x {b.size.y:0.00} units on a canvas of {w:0.00} x {h:0.00}");
            var v = mesh.vertices; int bad = 0; foreach (var q in v) if (float.IsNaN(q.x) || float.IsNaN(q.y) || float.IsInfinity(q.x) || float.IsInfinity(q.y)) bad++;
            Ok(where + ": every vertex is a number", bad == 0, bad + " are not");
        }

        /// <summary>Poses the figure as woora view did, draws its canvas with a camera in each of the ways, and compares each picture with that of woora view.</summary>
        public static void Picture(string where, SkelPlayer p, Case c)
        {
            p.Play(c.clip, 0); p.Skel.Settle(c.t); p.Draw(); foreach (var way in Ways) Draw(way.Name == "" ? where : where + " " + way.Name, p, c, way.Set);
        }
        static void Draw(string where, SkelPlayer p, Case c, Action<Camera> set)
        {
            var want = new Texture2D(2, 2, TextureFormat.RGBA32, false); bool read = c.want != null && want.LoadImage(c.want.bytes);
            Ok(where + ": the picture of woora view", read); if (!read) return;
            int w = want.width, h = want.height; Ok(where + ": the picture is the size of the canvas", w == p.Skel.Rig.Width && h == p.Skel.Rig.Height, $"{w}x{h}, canvas {p.Skel.Rig.Width}x{p.Skel.Rig.Height}");
            float ppu = p.pixelsPerUnit;
            var cam = new GameObject("woora check camera").AddComponent<Camera>(); cam.enabled = false; cam.orthographic = true; cam.orthographicSize = h / ppu / 2;
            cam.transform.position = p.transform.position + new Vector3(0, h / ppu / 2, -10); cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.white;
            cam.nearClipPlane = 0.01f; cam.farClipPlane = 100; set?.Invoke(cam);
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32); cam.targetTexture = rt; cam.aspect = (float)w / h; cam.Render();
            var was = RenderTexture.active; RenderTexture.active = rt; var got = new Texture2D(w, h, TextureFormat.RGBA32, false); got.ReadPixels(new Rect(0, 0, w, h), 0, 0); got.Apply(); RenderTexture.active = was;
            cam.targetTexture = null; UnityEngine.Object.DestroyImmediate(cam.gameObject); rt.Release(); UnityEngine.Object.DestroyImmediate(rt);
            if (!string.IsNullOrEmpty(PictureDir)) File.WriteAllBytes(Path.Combine(PictureDir, where.Replace(' ', '-') + ".png"), got.EncodeToPNG());

            // drawn: not the white of the background. A figure that is not drawn, or drawn elsewhere or upside down, covers other pixels than woora view's.
            var a = want.GetPixels32(); var b = got.GetPixels32(); int wantOn = 0, gotOn = 0, apart = 0, far = 0, most = 0;
            for (int i = 0; i < a.Length; i++)
            {
                bool x = Off(a[i]) > 24, y = Off(b[i]) > 24; if (x) wantOn++; if (y) gotOn++; if (x != y) apart++;
                int d = Math.Max(Math.Abs(a[i].r - b[i].r), Math.Max(Math.Abs(a[i].g - b[i].g), Math.Abs(a[i].b - b[i].b))); most = Math.Max(most, d); if (d > 16) far++;
            }
            UnityEngine.Object.DestroyImmediate(want); UnityEngine.Object.DestroyImmediate(got);
            Ok(where + ": pixels are drawn", gotOn > a.Length / 200, $"{100f * gotOn / a.Length:0.00}% of the canvas, woora view {100f * wantOn / a.Length:0.00}%");
            Ok(where + ": where woora view draws", apart < 0.02f * Math.Max(1, wantOn), $"{100f * apart / Math.Max(1, wantOn):0.00}% of the figure's pixels are drawn in one and not the other");
            Ok(where + ": as woora view draws", far < 0.01f * a.Length, $"{100f * far / a.Length:0.000}% of the pixels differ by more than 16 of 255, at most {most}");
        }
        static int Off(Color32 c) => Math.Max(255 - c.r, Math.Max(255 - c.g, 255 - c.b));
    }

    /// <summary>In Play Mode and in a built player: puts each figure in the scene, lets it play by itself, then checks it.</summary>
    public sealed class Run : MonoBehaviour
    {
        public Case[] cases = new Case[0];
        public string report, pictures, where = "play";
        public static bool Finished;

        void Awake()
        {
            Finished = false; Look.Failed = false; Look.Heard.Clear(); Application.logMessageReceived += Look.Listen;
            var args = Environment.GetCommandLineArgs(); int i = Array.IndexOf(args, "-wooraReport"); if (i >= 0 && i + 1 < args.Length) { report = args[i + 1]; where = "player"; }
            if (Application.isMobilePlatform) { where = Application.platform == RuntimePlatform.Android ? "android" : "ios"; report = Path.Combine(Application.persistentDataPath, "player.txt"); pictures = Path.Combine(Application.persistentDataPath, "got"); File.Delete(report); }
            if (!string.IsNullOrEmpty(pictures)) Directory.CreateDirectory(pictures);
            Look.ReportPath = report; Look.PictureDir = pictures;
        }
        void OnDestroy() { Application.logMessageReceived -= Look.Listen; }

        const string Backend =
#if ENABLE_IL2CPP
            "IL2CPP";
#else
            "Mono";
#endif

        IEnumerator Start()
        {
            Look.Say($"{where}: Unity {Application.unityVersion}, {SystemInfo.graphicsDeviceType}, {(Application.isEditor ? "editor" : "player")}, {Backend}, {(GraphicsSettings.currentRenderPipeline == null ? "the built-in pipeline" : GraphicsSettings.currentRenderPipeline.GetType().Name)}, colour space {QualitySettings.activeColorSpace}, {SystemInfo.deviceModel}");
            Look.Ok(where + ": a graphics device", SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null);
            Look.Ok(where + ": figures to check", cases.Length > 0, cases.Length + " prefabs");
            foreach (var c in cases)
            {
                SkelPlayer p = null;
                try { p = Instantiate(c.prefab); p.name = c.name; } catch (Exception e) { Look.Ok($"{where} {c.name}: made", false, e.ToString()); continue; }
                float start = p.Skel.Time; int frames = 0;
                for (float until = Time.realtimeSinceStartup + 0.5f; frames < 20 || Time.realtimeSinceStartup < until; frames++) yield return null; // LateUpdate moves it and Burst draws it
                try
                {
                    Look.Ok($"{where} {c.name}: plays by itself", p.Skel.Time != start, $"clip {p.clip} from {start:0.00} to {p.Skel.Time:0.00} s in {frames} frames");
                    Look.Mesh($"{where} {c.name}", p); Look.Picture(where + " " + c.name, p, c);
                }
                catch (Exception e) { Look.Ok($"{where} {c.name}: checked", false, e.ToString()); }
                Destroy(p.gameObject); yield return null;
                Look.NothingHeard($"{where} {c.name}");
                if (Look.Follow != null && c.follow != null) { yield return Look.Follow(where + " " + c.name, c); Look.NothingHeard($"{where} {c.name} with a face"); }
            }
            if (Speed.Wanted) yield return Speed.Measure(where, cases);
            Look.Say(where + ": " + (Look.Failed ? "FAILED" : "PASSED")); Finished = true;
            if (!Application.isEditor && !Application.isMobilePlatform) Application.Quit(Look.Failed ? 1 : 0);
        }
    }
}
