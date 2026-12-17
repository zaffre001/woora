// Opens the mouth of the figure by the voice of the microphone, or by sound of one's own. Not in WebGL, which has no microphone class.
#if !UNITY_WEBGL
using System;
using UnityEngine;

namespace Woora.Vtuber
{
    /// <summary>Opens the mouth of the figure by a voice. Needs a SkelFollower on the same object, whose follow file lets the mouth follow a voice (mouth "voice" or "both").</summary>
    [RequireComponent(typeof(SkelFollower))]
    public sealed class SkelVoice : MonoBehaviour
    {
        const int Rate = 16000, Pieces = 50;            // the loop is one second, read in pieces of a fiftieth: 20 ms each, so it wraps on a whole piece
        [Tooltip("The microphone, as Microphone.devices names it. Empty: the default one.")] public string device = "";
        [Tooltip("The voice of the one who speaks, as FinishLearning gave it. Empty: a rule that has to fit everybody.")] public TextAsset voice;

        SkelFollower follower; AudioClip clip; string active; LipSync lip; int lipRate; float[] piece; int at; bool rolling; // at: the next sample to read in the loop

        Voice known; int learning = -1; // kept here too, as a new sample rate needs a new LipSync

        void Awake() { follower = GetComponent<SkelFollower>(); if (voice != null) UseVoice(voice.text); }
        void OnEnable() { Begin(); }
        void OnDisable() { End(); }

        void Begin()
        {
            if (Application.isMobilePlatform && !Application.HasUserAuthorization(UserAuthorization.Microphone)) { Debug.LogError($"{name}: no permission to use the microphone. Ask for it with Application.RequestUserAuthorization, then enable this component.", this); return; }
            var names = Microphone.devices;
            if (names.Length == 0) { Debug.LogError($"{name}: no microphone found, or the app may not use one", this); return; }
            if (device != "" && Array.IndexOf(names, device) < 0) { Debug.LogError($"{name}: no microphone named \"{device}\". Found: {string.Join(", ", names)}", this); return; }
            active = device == "" ? null : device; clip = Microphone.Start(active, true, 1, Rate); // null for the default one
            if (clip == null) { Debug.LogError($"{name}: the microphone {device} would not start", this); return; }
            int chunk = clip.frequency / Pieces;
            if (chunk == 0 || clip.samples != chunk * Pieces) { Debug.LogError($"{name}: the microphone runs at {clip.frequency} Hz, which the loop does not divide into {Pieces} whole pieces", this); End(); return; }
            piece = new float[chunk]; Make(clip.frequency); at = 0; rolling = false;
        }
        void End()
        {
            if (clip != null) { Microphone.End(active); Destroy(clip); }
            clip = null; piece = null; rolling = false;
        }

        void Update()
        {
            if (clip == null) return;
            if (!Microphone.IsRecording(active))
            {
                if (rolling) { Debug.LogError($"{name}: the microphone has stopped, it may have been unplugged. The mouth stays where it is.", this); End(); } // once, not every frame
                return;
            }
            rolling = true;
            int ring = clip.samples, now = Microphone.GetPosition(active), ahead = now - at; if (ahead < 0) ahead += ring; // the loop wraps: how far the device is past our place
            while (ahead >= piece.Length)
            {
                clip.GetData(piece, at); Feed(piece, piece.Length, 1, clip.frequency); // the same array every time: no garbage
                at = (at + piece.Length) % ring; ahead -= piece.Length;
            }
            if (follower.Follower != null) follower.Follower.Hear(lip.Open, lip.Form); // every frame, as Hear only lasts a quarter of a second
        }

        /// <summary>Sound of one's own, such as what the app plays: the mouth follows it as it does the microphone. Call it on the main thread, with the samples as they are played.</summary>
        public void Hear(float[] samples, int count, int channels, int sampleRate)
        {
            Feed(samples, count, channels, sampleRate);
            if (follower.Follower != null) follower.Follower.Hear(lip.Open, lip.Form);
        }
        void Make(int rate) { lip = new LipSync(rate) { Voice = known }; lipRate = rate; if (learning >= 0) lip.Learn(learning); }

        /// <summary>Fits the mouth to one person: let them hold each vowel of Voice.Vowels in turn, with Learn before it and Learned telling when it is enough, and then call FinishLearning. -1: learn no more, for the pause between two vowels.</summary>
        public void Learn(int vowel)
        {
            if (vowel < -1 || vowel >= Voice.Vowels.Length) throw new ArgumentException($"vowels are numbered 0 to {Voice.Vowels.Length - 1}, not {vowel}", nameof(vowel)); learning = vowel; lip?.Learn(vowel);
        }
        /// <summary>How much of the vowel has been heard, 0 to 1.</summary>
        public float Learned => lip == null ? 0 : lip.Learned;
        /// <summary>Ends the learning and uses the voice from now on. Keep the text of what it gives, with ToString, for UseVoice. Throws when a vowel has not been heard long enough.</summary>
        public Voice FinishLearning() { learning = -1; if (lip == null) throw new InvalidOperationException("no sound has been heard yet"); return known = lip.Finish(); }
        /// <summary>Uses a voice that was learned before. Null or empty: none. False, with the mistakes in the console, when it is not one.</summary>
        public bool UseVoice(string text)
        {
            var v = string.IsNullOrEmpty(text) ? null : Voice.Load(text); if (v != null && !v.Ok) { Debug.LogError($"{name}: the voice has errors:\n{string.Join("\n", v.Issues)}", this); return false; }
            known = v; if (lip != null) lip.Voice = v; return true;
        }
        void Feed(float[] samples, int count, int channels, int rate)
        {
            if (lip == null || lipRate != rate) Make(rate); // another rate starts the mouth afresh
            lip.Add(samples, count, channels);
        }
    }
}
#endif
