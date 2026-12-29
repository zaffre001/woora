// Copied by tests/unity/test.sh into a Unity project of its own, as Assets/Editor/Check.cs. Not part of the package.
// Run with -executeMethod WooraCheck.Check.Run -wooraOut <folder>, where cases.txt lists the figures in Assets/Rigs. In the editor it makes the
// prefabs and checks them, then builds a player of a scene that holds Run (unless -wooraNoBuild), then enters Play Mode with that scene and
// waits for Run. With -wooraPhone it only makes the prefabs and builds for a phone. It quits with 0 when all is well and 1 otherwise. Its report is report.txt in that folder.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using Woora;
using Woora.EditorTools;

namespace WooraCheck
{
    [InitializeOnLoad]
    public static class Check
    {
        const string Playing = "WooraCheck.playing", Failed = "WooraCheck.failed", Deadline = "WooraCheck.deadline", Out = "WooraCheck.out";
        static Check() { if (SessionState.GetBool(Playing, false)) EditorApplication.update += Wait; } // again after the domain reload of Play Mode

        static string Arg(string name) { var a = Environment.GetCommandLineArgs(); int i = Array.IndexOf(a, name); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; }
        static bool Flag(string name) => Environment.GetCommandLineArgs().Contains(name);

        public static void Run()
        {
            string dir = Path.GetFullPath(Arg("-wooraOut") ?? "out"); Look.ReportPath = Path.Combine(dir, "report.txt"); Look.PictureDir = Path.Combine(dir, "got");
            Directory.CreateDirectory(Look.PictureDir); File.WriteAllText(Look.ReportPath, ""); Look.Failed = false; Look.Heard.Clear(); Application.logMessageReceived += Look.Listen;
            try
            {
                Look.Say($"edit: Unity {Application.unityVersion}, {SystemInfo.graphicsDeviceType}, {Application.platform}");
                Look.Ok("edit: a graphics device", SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null, "run without -nographics");
                PlayerSettings.macOS.microphoneUsageDescription = PlayerSettings.iOS.microphoneUsageDescription = "Not used: the check gives the mouth sound of its own."; // or a project with the VTuber module cannot be built for macOS
                PlayerSettings.colorSpace = ColorSpace.Gamma; // so Unity draws what the command line draws, to a step (SPEC.md, Atlas)
                var cases = new List<Case>();
                foreach (var line in File.ReadAllLines(Path.Combine(dir, "cases.txt")).Where(l => l.Trim() != ""))
                {
                    var w = line.Split('\t'); var c = new Case { name = w[0], clip = w[1], t = float.Parse(w[2], System.Globalization.CultureInfo.InvariantCulture), want = AssetDatabase.LoadAssetAtPath<TextAsset>($"Assets/Want/{w[0]}.bytes"), follow = AssetDatabase.LoadAssetAtPath<TextAsset>($"Assets/Rigs/{w[0]}/follow.json") };
                    try
                    {
                        var made = SkelImport.Make($"Assets/Rigs/{c.name}/rig.json"); Look.Ok($"edit {c.name}: Make Prefab", made != null);
                        c.prefab = made == null ? null : made.GetComponent<SkelPlayer>(); if (c.prefab != null) cases.Add(c); // Play Mode and the player try it even if it fails here
                        if (made != null && !Flag("-wooraPhone")) Figure(made, c);
                    }
                    catch (Exception e) { Look.Ok($"edit {c.name}: checked", false, e.ToString()); }
                    Look.NothingHeard("edit " + c.name);
                }
                Look.Ok("edit: every figure has a prefab", cases.Count > 0 && cases.Count == File.ReadAllLines(Path.Combine(dir, "cases.txt")).Count(l => l.Trim() != ""), cases.Count + " prefabs");

                // the scene of Play Mode and of the player
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single); var run = new GameObject("check").AddComponent<Run>();
                run.cases = cases.ToArray(); run.report = Look.ReportPath; run.pictures = Look.PictureDir; EditorSceneManager.SaveScene(scene, "Assets/Check.unity");
                EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene("Assets/Check.unity", true) };
                if (Flag("-wooraPhone")) { Phone(dir); End(); return; }
                if (!Flag("-wooraNoBuild")) Build(dir);

                if (Flag("-wooraNoPlay")) { End(); return; }
                SessionState.SetBool(Playing, true); SessionState.SetBool(Failed, Look.Failed); SessionState.SetString(Out, dir);
                SessionState.SetFloat(Deadline, (float)EditorApplication.timeSinceStartup + 300);
                Application.logMessageReceived -= Look.Listen; EditorApplication.EnterPlaymode(); // with the domain reload that a game has by default
            }
            catch (Exception e) { Look.Ok("edit: ran", false, e.ToString()); End(); }
        }

        /// <summary>Puts the prefab that Make Prefab made in the scene, and checks it there.</summary>
        static void Figure(GameObject prefab, Case c)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab); var p = go.GetComponent<SkelPlayer>();
            try
            {
                Look.Ok($"edit {c.name}: built", p != null && p.Skel != null);
                for (int i = 0; i < 10; i++) p.Advance(1 / 30f); // the way of Play Mode, without it
                Look.Mesh("edit " + c.name, p); Look.Picture("edit " + c.name, p, c);
                var b = go.GetComponent<MeshFilter>().sharedMesh.bounds; var all = p.Skel.Rig.Layers.Select(l => l.Name).ToArray(); // a cut across the middle of every layer, which makes the mesh anew
                int pieces = p.Cut(all, new Vector3(b.min.x - 1, b.center.y), new Vector3(b.max.x + 1, b.center.y)); p.Draw(); Look.Say($"     edit {c.name}: cut across the middle, {pieces} pieces off");
                Look.Mesh($"edit {c.name} after a cut", p);
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }

        static void Build(string dir)
        {
            var target = Application.platform == RuntimePlatform.OSXEditor ? BuildTarget.StandaloneOSX : Application.platform == RuntimePlatform.WindowsEditor ? BuildTarget.StandaloneWindows64 : BuildTarget.StandaloneLinux64;
            string app = Path.Combine(dir, "player", target == BuildTarget.StandaloneOSX ? "WooraCheck.app" : target == BuildTarget.StandaloneWindows64 ? "WooraCheck.exe" : "WooraCheck");
            PlayerSettings.productName = "WooraCheck"; PlayerSettings.fullScreenMode = FullScreenMode.Windowed; PlayerSettings.defaultScreenWidth = 640; PlayerSettings.defaultScreenHeight = 480;
            var r = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { "Assets/Check.unity" }, locationPathName = app, target = target, options = BuildOptions.None });
            Look.Ok("build: a player for " + target, r.summary.result == BuildResult.Succeeded, $"{r.summary.result}, {r.summary.totalErrors} errors, {r.summary.totalTime.TotalSeconds:0} s, {app}");
            Look.NothingHeard("build");
        }

        /// <summary>For the phone that the editor was started for with -buildTarget: an APK for Android, or a project of Xcode for the simulator, with -wooraDevice for a real iPhone. There IL2CPP turns the C# into C++, and the pages are compressed as phones have them.</summary>
        static void Phone(string dir)
        {
            var target = EditorUserBuildSettings.activeBuildTarget; Look.Ok("build: the editor is set to a phone", target == BuildTarget.iOS || target == BuildTarget.Android, target.ToString()); if (Look.Failed) return;
            PlayerSettings.productName = "WooraCheck"; PlayerSettings.enableFrameTimingStats = true; // for Speed.cs
            if (target == BuildTarget.Android)
            {
                var android = UnityEditor.Build.NamedBuildTarget.Android; PlayerSettings.SetApplicationIdentifier(android, "com.woora.check"); PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.IL2CPP); PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64; EditorUserBuildSettings.buildAppBundle = false;
                var a = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { "Assets/Check.unity" }, locationPathName = Path.Combine(dir, "check.apk"), target = target, options = BuildOptions.None });
                Look.Ok("build: an APK", a.summary.result == BuildResult.Succeeded, $"{a.summary.result}, {a.summary.totalErrors} errors, {a.summary.totalTime.TotalSeconds:0} s, {a.summary.totalSize / 1048576f:0.0} MB"); Look.NothingHeard("build"); return;
            }
            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.iOS, "com.woora.check"); PlayerSettings.iOS.sdkVersion = Flag("-wooraDevice") ? iOSSdkVersion.DeviceSDK : iOSSdkVersion.SimulatorSDK;
#if UNITY_2022_3_OR_NEWER
            PlayerSettings.iOS.simulatorSdkArchitecture = AppleMobileArchitectureSimulator.ARM64;
#endif
            PlayerSettings.iOS.targetOSVersionString = "15.0"; // the oldest that Xcode 27 builds for
            var r = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { "Assets/Check.unity" }, locationPathName = Path.Combine(dir, "xcode"), target = target, options = BuildOptions.None });
            Look.Ok("build: a project of Xcode", r.summary.result == BuildResult.Succeeded, $"{r.summary.result}, {r.summary.totalErrors} errors, {r.summary.totalTime.TotalSeconds:0} s"); Look.NothingHeard("build");
        }

        static void Wait()
        {
            bool late = EditorApplication.timeSinceStartup > SessionState.GetFloat(Deadline, 0);
            if (!late && !(EditorApplication.isPlaying && WooraCheck.Run.Finished)) return;
            EditorApplication.update -= Wait; SessionState.EraseBool(Playing);
            Look.ReportPath = Path.Combine(SessionState.GetString(Out, "out"), "report.txt");
            if (late) Look.Ok("play: finished in time", false, "Run did not finish within 300 s of the editor's time");
            Look.Failed |= SessionState.GetBool(Failed, false); End();
        }

        static void End() { Look.Say(Look.Failed ? "FAILED" : "PASSED"); EditorApplication.Exit(Look.Failed ? 1 : 0); }
    }
}
