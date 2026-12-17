using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Woora.EditorTools
{
    public static class SkelImport
    {
        [MenuItem("Assets/Woora/Make Prefab", true)] static bool Can() => AssetDatabase.GetAssetPath(Selection.activeObject).EndsWith(".json");
        [MenuItem("Assets/Woora/Make Prefab")] static void Menu() => Selection.activeObject = Make(AssetDatabase.GetAssetPath(Selection.activeObject));

        /// <summary>For -executeMethod: pass -wooraRig Assets/Danmu/rig.json</summary>
        public static void FromCommandLine()
        {
            var a = Environment.GetCommandLineArgs(); int i = Array.IndexOf(a, "-wooraRig"); if (i < 0 || i + 1 >= a.Length) throw new ArgumentException("-wooraRig <Assets/.../rig.json> is required");
            Debug.Log("Woora prefab: " + AssetDatabase.GetAssetPath(Make(a[i + 1])));
        }

        /// <summary>
        /// Packs the layer pictures into atlas.json and atlas_0.png beside the rig, and saves a prefab there. Without the layer
        /// pictures it uses the atlas that is already there. Doing it again keeps what was set on the prefab.
        /// </summary>
        public static GameObject Make(string rigPath)
        {
            var text = AssetDatabase.LoadAssetAtPath<TextAsset>(rigPath); if (text == null) throw new ArgumentException("no rig at " + rigPath);
            string dir = Path.GetDirectoryName(rigPath).Replace('\\', '/'), atlasPath = dir + "/atlas.json"; var probe = Rig.Load(text.text, _ => new AlphaImage { W = 1, H = 1, A = new byte[] { 255 } }, true);
            if (!probe.Ok) throw new Exception(rigPath + " has errors:\n" + string.Join("\n", probe.Issues));
            string At(string image) => (probe.Images == "" ? dir : dir + "/" + probe.Images) + "/" + image;
            var missing = probe.Layers.Select(l => At(l.File)).Distinct().Where(p => !File.Exists(p)).ToList();
            if (missing.Count == 0) Pack(p => Rig.Load(text.text, p), At, dir, atlasPath);
            else if (!File.Exists(atlasPath)) throw new Exception($"no picture at {missing[0]}, and no {atlasPath} to use instead");
            else Debug.Log($"Woora: {missing.Count} layer pictures are not in the project, using {atlasPath} as it is");
            AssetDatabase.ImportAsset(atlasPath); var atlas = Atlas.Load(File.ReadAllText(atlasPath)); var r = atlas.LoadRig(text.text);
            if (!r.Ok) throw new Exception($"{rigPath} does not fit {atlasPath}:\n" + string.Join("\n", r.Issues));

            string name = new DirectoryInfo(dir).Name, to = $"{dir}/{name}.prefab"; var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(to); SkelPlayer s = null; bool old = prefab != null && prefab.TryGetComponent(out s); GameObject go = null;
            if (!old) { go = new GameObject(name); go.SetActive(false); s = go.AddComponent<SkelPlayer>(); }
            s.rig = text; s.atlas = AssetDatabase.LoadAssetAtPath<TextAsset>(atlasPath); s.pages = atlas.Pages.Select(p => Page(dir + "/" + p.Image)).ToArray(); s.shader = Shader.Find("Woora/Layer");
            if (s.clip == null || !probe.Clips.ContainsKey(s.clip)) s.clip = probe.Clips.Keys.FirstOrDefault() ?? "";
            if (old) return PrefabUtility.SavePrefabAsset(prefab);
            go.SetActive(true); prefab = PrefabUtility.SaveAsPrefabAsset(go, to); UnityEngine.Object.DestroyImmediate(go); return prefab;
        }

        [MenuItem("Assets/Woora/Pack Outfit", true)] static bool CanOutfit() => Can();
        [MenuItem("Assets/Woora/Pack Outfit")] static void OutfitMenu() => PackOutfit(AssetDatabase.GetAssetPath(Selection.activeObject));

        /// <summary>Packs the layer pictures of an outfit file into atlas.json and atlas_0.png beside it, for SkelPlayer.AddOutfit. It needs a folder of its own. Gives the pages.</summary>
        public static Texture2D[] PackOutfit(string path)
        {
            var text = AssetDatabase.LoadAssetAtPath<TextAsset>(path); if (text == null) throw new ArgumentException("no outfit file at " + path); string dir = Path.GetDirectoryName(path).Replace('\\', '/'), atlasPath = dir + "/atlas.json";
            var probe = Rig.Pictures(text.text, _ => new AlphaImage { W = 1, H = 1, A = new byte[] { 255 } }, true); if (!probe.Ok) throw new Exception(path + " has errors:\n" + string.Join("\n", probe.Issues));
            if (File.Exists(dir + "/rig.json")) throw new Exception($"there is a rig in {dir}, whose atlas would be lost: give the outfit a folder of its own");
            Pack(p => Rig.Pictures(text.text, p), i => (probe.Images == "" ? dir : dir + "/" + probe.Images) + "/" + i, dir, atlasPath); AssetDatabase.ImportAsset(atlasPath);
            return Atlas.Load(File.ReadAllText(atlasPath)).Pages.Select(p => Page(dir + "/" + p.Image)).ToArray();
        }

        static void Pack(Func<Func<string, AlphaImage>, Rig> load, Func<string, string> at, string dir, string atlasPath)
        {
            var pics = new Dictionary<string, (AlphaImage alpha, byte[] px)>(); (AlphaImage alpha, byte[] px) Pic(string i) => pics.TryGetValue(i, out var p) ? p : pics[i] = Read(at(i));
            var r = load(i => Pic(i).alpha); if (!r.Ok) throw new Exception("the rig has errors:\n" + string.Join("\n", r.Issues));
            var a = Atlas.Pack(r, i => Pic(i).px, powerOfTwo: true); File.WriteAllText(atlasPath, a.ToJson());
            foreach (var p in a.Pages)
            {
                var t = new Texture2D(p.W, p.H, TextureFormat.RGBA32, false); t.LoadRawTextureData(Flip(p.Px, p.W, p.H)); File.WriteAllBytes(dir + "/" + p.Image, t.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(t);
            }
        }
        /// <summary>Reads the file itself, so the layers' import settings do not matter.</summary>
        static (AlphaImage, byte[]) Read(string path)
        {
            var t = new Texture2D(2, 2); if (!t.LoadImage(File.ReadAllBytes(path))) throw new Exception("cannot read " + path);
            var c = t.GetPixels32(); var px = new byte[4 * c.Length]; var a = new AlphaImage { W = t.width, H = t.height, A = new byte[c.Length] }; UnityEngine.Object.DestroyImmediate(t);
            for (int i = 0; i < c.Length; i++) { px[4 * i] = c[i].r; px[4 * i + 1] = c[i].g; px[4 * i + 2] = c[i].b; px[4 * i + 3] = c[i].a; }
            px = Flip(px, a.W, a.H); for (int i = 0; i < a.A.Length; i++) a.A[i] = px[4 * i + 3]; return (a, px);
        }
        static byte[] Flip(byte[] px, int w, int h) { var r = new byte[px.Length]; for (int y = 0; y < h; y++) Buffer.BlockCopy(px, 4 * y * w, r, 4 * (h - 1 - y) * w, 4 * w); return r; } // Unity keeps the bottom row first

        static Texture2D Page(string path)
        {
            AssetDatabase.ImportAsset(path); var im = AssetImporter.GetAtPath(path) as TextureImporter; if (im == null) throw new Exception("no picture at " + path);
            im.textureType = TextureImporterType.Default; im.sRGBTexture = true; im.isReadable = false; im.mipmapEnabled = true; im.npotScale = TextureImporterNPOTScale.None; im.wrapMode = TextureWrapMode.Clamp; im.filterMode = FilterMode.Bilinear;
            im.alphaIsTransparency = false; // the packer has filled the colour of clear pixels already
            im.maxTextureSize = 16384; im.textureCompression = TextureImporterCompression.CompressedHQ; if (EditorUtility.IsDirty(im)) im.SaveAndReimport();
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            // Unity compresses a texture with mipmaps only when both sides are powers of two, and says nothing when it does not
            if (!Mathf.IsPowerOfTwo(t.width) || !Mathf.IsPowerOfTwo(t.height)) Debug.LogWarning($"Woora: {path} is {t.width}x{t.height}, so Unity keeps it uncompressed. With the layer pictures in the project, Make Prefab packs a page that can be compressed", t);
            return t;
        }
    }
}
