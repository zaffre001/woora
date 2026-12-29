// Copied by tests/unity/test.sh into a Unity project of its own, as Assets/Check/Speed.cs. Not part of the package.
// How long a frame takes with 1, 10 and 50 figures on the screen. It only tells: how fast is fast enough depends on the phone and the game.
// Runs after the pictures on a phone, and in another player that is started with -wooraSpeed.
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Woora;

namespace WooraCheck
{
    /// <summary>Starts the clock before the first LateUpdate of a frame. Clock stops it after the last, so between them is what all SkelPlayers take there: bones and springs. The meshes are filled later, and are in the time of the main thread.</summary>
    [DefaultExecutionOrder(-32000)] public sealed class ClockStart : MonoBehaviour { public static long At; void LateUpdate() => At = System.Diagnostics.Stopwatch.GetTimestamp(); }
    [DefaultExecutionOrder(32000)] public sealed class Clock : MonoBehaviour
    {
        public readonly List<float> Players = new List<float>(), Frames = new List<float>(), Cpu = new List<float>(), Gpu = new List<float>();
        readonly FrameTiming[] last = new FrameTiming[1];
        void LateUpdate()
        {
            Players.Add((System.Diagnostics.Stopwatch.GetTimestamp() - ClockStart.At) * 1000f / System.Diagnostics.Stopwatch.Frequency); Frames.Add(Time.unscaledDeltaTime * 1000);
            FrameTimingManager.CaptureFrameTimings(); if (FrameTimingManager.GetLatestTimings(1, last) == 0) return; // of some frames ago. Not every phone tells the time of its GPU
#if UNITY_2022_1_OR_NEWER
            if (last[0].cpuMainThreadFrameTime > 0) Cpu.Add((float)last[0].cpuMainThreadFrameTime);
#endif
            if (last[0].gpuFrameTime > 0) Gpu.Add((float)last[0].gpuFrameTime);
        }
        public void Clear() { Players.Clear(); Frames.Clear(); Cpu.Clear(); Gpu.Clear(); }
    }

    public static class Speed
    {
        const string Figure = "danmu"; // the largest of the examples: 1280 px, physics in hair and scarf
        public static bool Wanted => Application.isMobilePlatform || Array.IndexOf(Environment.GetCommandLineArgs(), "-wooraSpeed") >= 0;

        public static IEnumerator Measure(string where, Case[] cases)
        {
            int at = Array.FindIndex(cases, c => c.name == Figure); if (at < 0) { Look.Ok($"{where} speed: {Figure} is there", false); yield break; }
#if UNITY_2022_2_OR_NEWER
            float hz = (float)Screen.currentResolution.refreshRateRatio.value;
#else
            float hz = Screen.currentResolution.refreshRate;
#endif
            int sync = QualitySettings.vSyncCount, rate = Application.targetFrameRate, sleep = Screen.sleepTimeout;
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = Application.isMobilePlatform ? Mathf.Max(60, Mathf.RoundToInt(hz)) : 1000; Screen.sleepTimeout = SleepTimeout.NeverSleep;
            var stage = new GameObject("speed"); stage.AddComponent<ClockStart>(); var clock = stage.AddComponent<Clock>();
            var cam = new GameObject("speed camera").AddComponent<Camera>(); cam.transform.SetParent(stage.transform); cam.orthographic = true; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.white; cam.nearClipPlane = 0.01f; cam.farClipPlane = 100;
            Look.Say($"{where} speed: {SystemInfo.deviceModel}, {SystemInfo.processorType}, {SystemInfo.graphicsDeviceName}, {Screen.width}x{Screen.height}, a screen of {hz:0} Hz. Milliseconds, the middle one of all frames and the one that 95 of 100 stay under");
            var made = new List<SkelPlayer>();
            foreach (int n in new[] { 1, 10, 50 })
            {
                while (made.Count < n) { var p = UnityEngine.Object.Instantiate(cases[at].prefab, stage.transform); p.Play(p.clip, 0); made.Add(p); }
                var rig = made[0].Skel.Rig; float w = rig.Width / made[0].pixelsPerUnit, h = rig.Height / made[0].pixelsPerUnit, wide = (float)Screen.width / Screen.height;
                int columns = 1; float half = float.MaxValue; for (int c = 1; c <= n; c++) { int r = (n + c - 1) / c; float need = Mathf.Max(r * h, c * w / wide) / 2; if (need < half) { half = need; columns = c; } } // all of them on the screen, as large as they fit
                int rows = (n + columns - 1) / columns; for (int i = 0; i < n; i++) made[i].transform.position = new Vector3((i % columns - (columns - 1) / 2f) * w, (rows / 2f - 1 - i / columns) * h, 0);
                cam.orthographicSize = half; cam.transform.position = new Vector3(0, 0, -10);
                for (float until = Time.realtimeSinceStartup + 1.5f; Time.realtimeSinceStartup < until;) yield return null; // Burst, the first pictures and the clock speed of the chip settle
                clock.Clear(); for (float until = Time.realtimeSinceStartup + 4; Time.realtimeSinceStartup < until;) yield return null;
                Look.Say($"{where} speed {n}: {clock.Frames.Count} frames, frame {Two(clock.Frames)}, bones and springs {Two(clock.Players)}, main thread {Two(clock.Cpu)}, GPU {Two(clock.Gpu)}");
            }
            UnityEngine.Object.Destroy(stage); QualitySettings.vSyncCount = sync; Application.targetFrameRate = rate; Screen.sleepTimeout = sleep; yield return null; Look.NothingHeard(where + " speed");
        }
        static string Two(List<float> v) { if (v.Count == 0) return "not told"; v.Sort(); return FormattableString.Invariant($"{v[v.Count / 2]:0.00} ({v[Math.Min(v.Count - 1, v.Count * 95 / 100)]:0.00})"); }
    }
}
