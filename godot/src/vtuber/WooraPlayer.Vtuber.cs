// Following a face and a voice, as seen by the node. Compiled only with build.sh --vtuber; the hooks it fills in WooraPlayer.cs are left out otherwise.
using System;
using System.Collections.Generic;
using System.Linq;
using Woora.Vtuber;

namespace Woora.Godot
{
    sealed unsafe partial class WooraPlayer
    {
        Follower follower; VmcTracker tracker; Rig followRig; string followPath, followText; // the follow file as it was read, and for which figure
        readonly Woora.Vtuber.Face pending = new Woora.Vtuber.Face(); readonly Woora.Vtuber.Body pendingBody = new Woora.Vtuber.Body(); float sincePicture; // what the tracker last gave, and how long ago that was
        LipSync lip; long lipRate; Voice voice; int learning = -1; // made when the first voice comes, and again when the rate changes
        readonly List<(string name, int value)> picks = new List<(string, int)>(); // what links that pick landed on in a step, told as the signal picked once it is over

        static partial void MoreSignals(List<(string name, (string name, VT type)[] args)> all) => all.Add(("picked", new[] { ("name", VT.String), ("value", VT.Int) }));

        static partial void More(List<Method> all)
        {
            void Add(string name, VT returns, Body body, (string, VT)[] args, params Variant[] defaults) =>
                all.Add(new Method { Name = name, Returns = returns, Body = body, Args = args.Select(a => (a.Item1, a.Item2, a.Item2 == VT.Nil)).ToArray(), Defaults = defaults });

            Add("follow", VT.Bool, (p, a) => p.Follow(a[0].Text, (int)a[1].Int), new[] { ("path", VT.String), ("port", VT.Int) }, (Variant)39539); // 39539: the usual port of the tracking apps
            Add("unfollow", VT.Nil, (p, a) => { p.Unfollow(); return default; }, Array.Empty<(string, VT)>());
            Add("following", VT.Bool, (p, a) => p.follower != null && p.follower.Following, Array.Empty<(string, VT)>());
            Add("recenter", VT.Nil, (p, a) => { p.follower?.Recenter(); return default; }, Array.Empty<(string, VT)>());
            Add("follow_mirror", VT.Nil, (p, a) => { if (p.follower != null) p.follower.Mirror = a[0].Bool; return default; }, new[] { ("on", VT.Bool) });
            Add("follow_strength", VT.Nil, (p, a) => { if (p.follower != null) p.follower.Strength = a[0].Float; return default; }, new[] { ("value", VT.Float) });
            Add("learn_vowel", VT.Nil, (p, a) => { p.Learn(a[0].Text); return default; }, new[] { ("vowel", VT.String) });
            Add("learned", VT.Float, (p, a) => p.lip == null ? 0f : p.lip.Learned, Array.Empty<(string, VT)>());
            Add("finish_voice", VT.String, (p, a) => p.FinishVoice(), Array.Empty<(string, VT)>());
            Add("use_voice", VT.Bool, (p, a) => p.UseVoice(a[0].Text), new[] { ("text", VT.String) });
            Add("see", VT.Nil, (p, a) => { p.See(a[0], a[1].Float); return default; }, new[] { ("face", VT.Dictionary), ("seconds", VT.Float) });
            Add("hear", VT.Nil, (p, a) => { p.Hear(a[0], a[1].Int); return default; }, new[] { ("frames", VT.Vector2s), ("sample_rate", VT.Int) });
        }

        /// <summary>Starts following the face and the voice of a follow file. Port 0: no network, only what see is given. False when the file does not fit this figure, or the port is taken; the errors are told. A file that does not fit leaves what was followed before as it was.</summary>
        bool Follow(string path, int port)
        {
            try
            {
                if (port < 0 || port > 65535) throw new ArgumentException($"port {port} is not a port");
                var r = Skel.Rig; string text = Read(path); var map = FollowMap.Load(text, r); Report(path, map);
                if (!map.Ok) return false;
                Unfollow(); // the one before lets go of the port first, so that the same port can be taken again
                tracker = port > 0 ? new VmcTracker(port) : null; // only on this computer; throws when another program has the port
                followPath = path; followText = text; followRig = r; follower = new Follower(map); follower.Picked += (n, v) => picks.Add((n, v)); return true;
            }
            catch (Exception x) { Gd.Error($"{path}: {x.Message}"); return false; }
        }

        /// <summary>Lets go of the figure, as the controls it followed are given back to the clips, and stops listening.</summary>
        void Unfollow()
        {
            if (follower != null && skel != null) follower.Release(skel);
            follower = null; tracker?.Dispose(); tracker = null; followRig = null; followPath = followText = null; picks.Clear();
        }

        partial void Leave() { tracker?.Dispose(); tracker = null; follower = null; } // the node goes away: its socket with it

        static void Report(string path, FollowMap map) { foreach (var i in map.Issues) if (i.Level == "error") Gd.Error($"{path}: {i}"); else Gd.Warn($"{path}: {i}"); }

        /// <summary>The figure has another rig, from build or an outfit. The follower copes with that by itself and keeps how the person sits; this only tells what the new rig lacks, and stops if it does not fit.</summary>
        void Refit()
        {
            followRig = skel.Rig; var map = FollowMap.Load(followText, followRig); Report(followPath, map);
            if (!map.Ok) { Gd.Error($"{followPath}: no longer followed, the figure does not fit this file"); Unfollow(); }
        }

        /// <summary>Puts the face and the voice on the figure. The seconds are real ones, so a speed of the node does not slow the tracker. Called before every update of the skeleton.</summary>
        partial void Before(float seconds)
        {
            if (follower == null) return;
            try
            {
                if (followRig != skel.Rig) Refit(); if (follower == null) return;
                sincePicture += seconds; if (tracker != null && tracker.Poll(pending, pendingBody)) { follower.See(pending, pendingBody, sincePicture); sincePicture = 0; } // only the newest picture counts
                follower.Step(skel, seconds);
            }
            catch (Exception x) { Gd.Error($"{followPath}: {x.Message}"); Unfollow(); }
            if (picks.Count == 0) return;
            var all = picks.ToArray(); picks.Clear(); // a script that acts on one may follow another file
            foreach (var (name, value) in all) Gd.Do(Self, "emit_signal", "picked", name, value);
        }

        /// <summary>One picture from a script: its values by the names of Face.Set and of Body.Set, in the one Dictionary. An empty Dictionary is a picture with nobody in it; a face and a body are each seen only when a name of theirs is given.</summary>
        void See(in Variant values, float seconds)
        {
            if (follower == null) { Gd.Error("see: nothing is followed, call follow first"); return; }
            using var n = Gd.Call(values, "size"); var face = new Woora.Vtuber.Face(); var body = new Woora.Vtuber.Body(); bool faced = false, bodied = false; using var keys = Gd.Call(values, "keys");
            for (int i = 0; i < n.Int; i++)
            {
                using var k = Gd.Call(keys, "get", i); using var v = Gd.Call(values, "get", k.Copy());
                if (v.Type != VT.Int && v.Type != VT.Float && v.Type != VT.Bool) { Gd.Error($"see: \"{k.Text}\" is not a number"); continue; }
                if (body.Set(k.Text, v.Float)) bodied = true; else if (face.Set(k.Text, v.Float)) faced = true;   // a body's names are its own, so the two cannot be mixed up; a name of neither is passed over, and sees nobody
            }
            face.Seen = faced; body.Seen = bodied;
            follower.See(faced ? face : null, bodied ? body : null, seconds);
        }

        /// <summary>What hear gets from now on is this vowel: a, i, u, e or o, until learned() is 1. Empty: learn no more.</summary>
        void Learn(string vowel)
        {
            int i = Array.IndexOf(Voice.Vowels, vowel); if (i < 0 && vowel != "") { Gd.Error($"learn_vowel: no such vowel: \"{vowel}\" (a, i, u, e, o)"); return; } learning = i; lip?.Learn(i);
        }
        /// <summary>Ends the learning: the voice is used from now on, and given as text to keep. Empty, with an error, when a vowel has not been heard long enough.</summary>
        string FinishVoice()
        {
            learning = -1; try { if (lip == null) throw new InvalidOperationException("no sound has been heard yet"); voice = lip.Finish(); return voice.ToString(); } catch (InvalidOperationException x) { Gd.Error("finish_voice: " + x.Message); return ""; }
        }
        /// <summary>Uses a voice that was learned before. Empty: none. False, with an error, when it is not one.</summary>
        bool UseVoice(string text)
        {
            var v = text == "" ? null : Voice.Load(text); if (v != null && !v.Ok) { foreach (var i in v.Issues) Gd.Error($"use_voice: {i}"); return false; } voice = v; if (lip != null) lip.Voice = v; return true;
        }

        /// <summary>A voice: frames of stereo sound, as AudioEffectCapture gives them, at a sample rate. The mouth follows it.</summary>
        void Hear(in Variant frames, long rate)
        {
            if (follower == null) { Gd.Error("hear: nothing is followed, call follow first"); return; }
            using var size = Gd.Call(frames, "size"); int n = (int)size.Int; var samples = new float[2 * n];
            long* bits = stackalloc long[2]; new Span<long>(bits, 2).Clear(); frames.To(VT.Vector2s, bits); // a copy of the array, which is freed below
            try { if (n > 0) { var at = (Vec2*)Gd.At(VT.Vector2s, bits); for (int i = 0; i < n; i++) { samples[2 * i] = at[i].X; samples[2 * i + 1] = at[i].Y; } } }
            finally { Gd.Free(VT.Vector2s, bits); }
            if (lip == null || lipRate != rate) { lip = new LipSync((int)rate) { Voice = voice }; lipRate = rate; if (learning >= 0) lip.Learn(learning); }
            lip.Add(samples, 2 * n, 2); follower.Hear(lip.Open, lip.Form);
        }
    }
}
