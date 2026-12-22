// Copied by tests/unity/test.sh into a Unity project that has the VTuber module, as Assets/Check/Follow.cs. Not part of the package.
// Plays a tracking app: sends a face over UDP as the VMC protocol does, and looks whether the figure follows it, picks, speaks, and is let go.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using UnityEngine;
using Woora.Vtuber;

namespace WooraCheck
{
    public static class FollowCheck
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)] static void Hook() { Look.Follow = Go; }

        static void Text(List<byte> to, string s) { to.AddRange(Encoding.ASCII.GetBytes(s)); do to.Add(0); while (to.Count % 4 != 0); }
        static void Number(List<byte> to, float v) { var b = BitConverter.GetBytes(v); if (BitConverter.IsLittleEndian) Array.Reverse(b); to.AddRange(b); }
        static byte[] Message(string address, string name = null, params float[] values)
        {
            var m = new List<byte>(); Text(m, address); Text(m, name == null ? "," : ",s" + new string('f', values.Length)); if (name != null) Text(m, name); foreach (var v in values) Number(m, v); return m.ToArray();
        }

        static IEnumerator Go(string where, Case c)
        {
            where += " with a face"; int port; using (var free = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0))) port = ((IPEndPoint)free.Client.LocalEndPoint).Port; // one that nothing else has
            var holder = new GameObject("follows"); holder.SetActive(false); var p = UnityEngine.Object.Instantiate(c.prefab, holder.transform); p.speed = 0; // so that only the face moves it
            var f = p.gameObject.AddComponent<SkelFollower>(); f.follow = c.follow; f.port = port; var picks = new List<string>(); f.Picked += (n, v) => picks.Add(n + "=" + v);
            var voice = p.gameObject.AddComponent<SkelVoice>(); voice.enabled = false; // off, or it would ask for the microphone: the sound comes from Hear
            holder.SetActive(true); Look.Ok(where + ": the follow file is read", f.Follower != null); if (f.Follower == null) { UnityEngine.Object.Destroy(holder); yield break; }
            var app = new UdpClient(); var to = new IPEndPoint(IPAddress.Loopback, port);
            void Send(byte[] b) => app.Send(b, b.Length, to);
            void Face(float yaw, float smile)
            {
                float a = yaw * Mathf.Deg2Rad / 2; Send(Message("/VMC/Ext/Bone/Pos", "Head", 0, 0, 0, 0, Mathf.Sin(a), 0, Mathf.Cos(a)));
                foreach (var n in new[] { "mouthSmileLeft", "mouthSmileRight" }) Send(Message("/VMC/Ext/Blend/Val", n, smile)); Send(Message("/VMC/Ext/Blend/Val", "jawOpen", 0)); Send(Message("/VMC/Ext/Blend/Apply"));
            }
            float Given(string link) { var all = f.Follower.Map.Links; for (int i = 0; i < all.Count; i++) if (all[i].Name == link) return f.Follower.Given(i); return float.NaN; }
            Vector3[] Shape() { p.Draw(); return p.GetComponent<MeshFilter>().sharedMesh.vertices; }
            float Apart(Vector3[] a, Vector3[] b) { float most = a.Length == b.Length ? 0 : float.PositiveInfinity; for (int i = 0; i < a.Length && i < b.Length; i++) most = Mathf.Max(most, (a[i] - b[i]).magnitude); return most * p.pixelsPerUnit; }

            float until = Time.realtimeSinceStartup + 5; while (!f.Follower.Ready && Time.realtimeSinceStartup < until) { Face(0, 0); yield return null; }
            Look.Ok(where + ": it learns how the person sits", f.Follower.Ready && f.Following);
            for (until = Time.realtimeSinceStartup + 1; Time.realtimeSinceStartup < until;) { Face(0, 0); yield return null; }
            float ahead = Given("turn"); var front = Shape();
            for (until = Time.realtimeSinceStartup + 1.5f; Time.realtimeSinceStartup < until;) { Face(20, 0); yield return null; }
            float turned = Given("turn"); var side = Shape(); Look.Ok(where + ": the head turns", Mathf.Abs(ahead) < 1 && Mathf.Abs(turned) > 5, $"turn {ahead:0.00}, then {turned:0.00}");
            Look.Ok(where + ": and the mesh with it", Apart(front, side) > 5, $"{Apart(front, side):0.0} pixels at most");
            for (until = Time.realtimeSinceStartup + 1; Time.realtimeSinceStartup < until;) { Face(0, 1); yield return null; }
            Look.Ok(where + ": a smile picks", picks.Contains("smileMouth=1"), string.Join(" ", picks));

            // an "ah" of half a second: a voice of 120 Hz whose overtones are loud near 700 and 1200 Hz
            const int rate = 16000; var ah = new float[rate / 50]; int at = 0; float open = 0, began = Time.realtimeSinceStartup;
            while (at < rate / 2)
            {
                Face(0, 0); for (; at < rate * (Time.realtimeSinceStartup - began); at += ah.Length) // as fast as it is spoken
                {
                    for (int i = 0; i < ah.Length; i++) { double s = 0, t = (at + i) / (double)rate; for (int h = 1; h < 30; h++) { double hz = 120 * h; s += Math.Sin(2 * Math.PI * hz * t) * (Math.Exp(-Math.Pow((hz - 700) / 150, 2)) + 0.6 * Math.Exp(-Math.Pow((hz - 1200) / 150, 2)) + 0.05 / h); } ah[i] = (float)(0.15 * s); }
                    voice.Hear(ah, ah.Length, 1, rate);
                }
                yield return null; open = Mathf.Max(open, Given("talk"));
            }
            Look.Ok(where + ": a voice opens the mouth", open > 0.3f, $"talk {open:0.00}");

            for (until = Time.realtimeSinceStartup + 1.5f; Time.realtimeSinceStartup < until;) yield return null; // the app has gone
            Look.Ok(where + ": it is let go when nobody is there", !f.Following); app.Close(); UnityEngine.Object.Destroy(holder); yield return null;
            var again = new UdpClient(new IPEndPoint(IPAddress.Loopback, port)); again.Close(); Look.Ok(where + ": the port is free again", true); // throws if it is not
        }
    }
}
