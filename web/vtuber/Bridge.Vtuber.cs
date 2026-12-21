// The vtuber part of the browser core: a figure follows a face and a voice. Only the build with --vtuber has it (web/build.sh), so a game's build holds none of it.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices.JavaScript;

namespace Woora.Web
{
    using Woora.Vtuber; // inside the namespace, so that its Face wins over the Face of the rig
    static partial class Bridge
    {
        // one follower and one listener per figure, by its number. Unfollow lets both go
        static readonly Dictionary<int, Follower> followers = new Dictionary<int, Follower>();
        static readonly Dictionary<int, LipSync> listeners = new Dictionary<int, LipSync>();
        static readonly List<string> picks = new List<string>();   // what a step picked, as names and values one after the other, handed back by StepFollower

        /// <summary>Makes a figure follow a face, with a follow file that is checked against its rig. Throws with every problem of the file. Takes the place of a follower that was there.</summary>
        [JSExport] internal static void Follow(int f, string map)
        {
            var rig = figures[f].Skel.Rig; var m = FollowMap.Load(map, rig); if (!m.Ok) throw new ArgumentException("the follow file has errors:\n" + string.Join("\n", m.Issues));
            if (followers.TryGetValue(f, out var old)) old.Release(figures[f].Skel); // so that the figure does not keep what the old one put on it
            var o = followers[f] = new Follower(m); o.Picked += (name, value) => { picks.Add(name); picks.Add(value.ToString(System.Globalization.CultureInfo.InvariantCulture)); };
        }
        /// <summary>Lets the figure go, and stops listening to it. Called when the figure is no longer followed.</summary>
        [JSExport] internal static void Unfollow(int f)
        {
            if (followers.TryGetValue(f, out var o)) { if (figures[f] != null) o.Release(figures[f].Skel); followers.Remove(f); }
            listeners.Remove(f);
        }
        static Follower FollowerOf(int f) => followers.TryGetValue(f, out var o) ? o : throw new InvalidOperationException("the figure is not followed: call Follow first");

        /// <summary>The names of the shapes, in the order that See takes them after yaw, pitch, roll, x and y.</summary>
        [JSExport] internal static string[] ShapeNames() => Face.Names;
        /// <summary>The names of a body's numbers, in the order that See takes them.</summary>
        [JSExport] internal static string[] BodyNames() => Body.Names;
        /// <summary>One picture: the face as yaw, pitch, roll, x, y and then the shapes in the order of ShapeNames, and the body in the order of BodyNames. Either empty means that much is not seen. dt: seconds since the picture before.</summary>
        [JSExport] internal static void See(int f, double[] values, double[] limbs, double dt)
        {
            Face face = null; Body body = null;
            if (values.Length > 0)
            {
                if (values.Length != 5 + Face.Names.Length) throw new ArgumentException($"a face is 5 numbers and {Face.Names.Length} shapes, got {values.Length} numbers");
                face = new Face { Yaw = Num(values[0]), Pitch = Num(values[1]), Roll = Num(values[2]), X = Num(values[3]), Y = Num(values[4]) };
                for (int i = 0; i < Face.Names.Length; i++) face.Shapes[i] = Num(values[5 + i]);
            }
            if (limbs.Length > 0)
            {
                if (limbs.Length != Body.Names.Length) throw new ArgumentException($"a body is {Body.Names.Length} numbers, got {limbs.Length}");
                body = new Body();
                for (int i = 0; i < Body.Names.Length; i++) body.Set(Body.Names[i], Num(limbs[i]));
            }
            FollowerOf(f).See(face, body, (float)dt);
        }
        /// <summary>What a voice says about the mouth: open from 0 shut to 1 wide, form from -1 round to 1 wide. Call it all the time while the voice is heard.</summary>
        [JSExport] internal static void Hear(int f, double open, double form) => FollowerOf(f).Hear((float)open, (float)form);
        /// <summary>Puts the follow on the figure, dt seconds later. Called every frame that is drawn, before figure.frame. Gives what links that pick landed on in it, as a name and its value after each other; mostly nothing.</summary>
        [JSExport] internal static string[] StepFollower(int f, double dt)
        {
            picks.Clear(); FollowerOf(f).Step(figures[f].Skel, (float)dt); if (picks.Count == 0) return Array.Empty<string>();
            var all = picks.ToArray(); picks.Clear(); return all;
        }
        [JSExport] internal static void Recenter(int f) => FollowerOf(f).Recenter();
        [JSExport] internal static void SetMirror(int f, bool on) => FollowerOf(f).Mirror = on;
        [JSExport] internal static bool Mirror(int f) => FollowerOf(f).Mirror;
        [JSExport] internal static void SetStrength(int f, double strength) => FollowerOf(f).Strength = (float)strength;
        [JSExport] internal static double Strength(int f) => FollowerOf(f).Strength;
        /// <summary>0 not following, 1 finding out how the person sits, 2 following.</summary>
        [JSExport] internal static int State(int f) => followers.TryGetValue(f, out var o) ? (o.Following ? (o.Ready ? 2 : 1) : 0) : 0;

        /// <summary>Starts listening to the sound of a figure at this sample rate. Sound then gives the mouth.</summary>
        [JSExport] internal static void Listen(int f, int sampleRate) => listeners[f] = new LipSync(sampleRate) { Voice = listeners.TryGetValue(f, out var old) ? old.Voice : null };
        /// <summary>The next samples of the voice, -1..1, one channel. Gives the open mouth and its form, and passes them on to the follower if there is one.</summary>
        [JSExport] internal static double[] Sound(int f, double[] samples)
        {
            if (!listeners.TryGetValue(f, out var ls)) throw new InvalidOperationException("the figure does not listen: call Listen first");
            var a = new float[samples.Length]; for (int i = 0; i < a.Length; i++) a[i] = Num(samples[i]);
            ls.Add(a, a.Length);
            if (followers.TryGetValue(f, out var o)) o.Hear(ls.Open, ls.Form);
            return new[] { (double)ls.Open, (double)ls.Form };
        }

        static LipSync ListenerOf(int f) => listeners.TryGetValue(f, out var o) ? o : throw new InvalidOperationException("the figure does not listen: call Listen first");
        /// <summary>What is heard from now on is this vowel: a, i, u, e or o. Empty: learn no more.</summary>
        [JSExport] internal static void Learn(int f, string vowel)
        {
            int i = Array.IndexOf(Voice.Vowels, vowel); if (i < 0 && vowel != "") throw new ArgumentException($"no such vowel: \"{vowel}\" (a, i, u, e, o)"); ListenerOf(f).Learn(i);
        }
        /// <summary>How much of it has been heard, 0 to 1.</summary>
        [JSExport] internal static double Learned(int f) => ListenerOf(f).Learned;
        /// <summary>Ends the learning: the voice is used from now on, and given as the text of a file.</summary>
        [JSExport] internal static string FinishVoice(int f) => ListenerOf(f).Finish().ToString();
        /// <summary>For each vowel of the voice that was learned, how well it is told from the others: 1 well, 0.5 hardly. Empty without a voice.</summary>
        [JSExport] internal static double[] VoiceTold(int f) { var v = ListenerOf(f).Voice; return v == null ? new double[0] : Array.ConvertAll(v.Told, x => (double)x); }
        /// <summary>Uses a voice that was learned before. Empty: none.</summary>
        [JSExport] internal static void SetVoice(int f, string text) => ListenerOf(f).Voice = text == "" ? null : Voice.Load(text);

        static float Num(double v) => double.IsFinite(v) ? (float)v : 0; // what a browser may send that is no number is taken as 0
    }
}
