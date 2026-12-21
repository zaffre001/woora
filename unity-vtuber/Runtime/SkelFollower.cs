// Makes a SkelPlayer's figure follow a face: from a VMC tracker on this computer or the network, or from See for a tracker of one's own. The follow file says which control follows what.
using System;
using UnityEngine;
using UnityEngine.Events;

namespace Woora.Vtuber
{
    /// <summary>Makes the figure of a SkelPlayer follow a face. The follow file says which control follows what; the numbers come from a VMC tracker or from See.</summary>
    [RequireComponent(typeof(SkelPlayer)), DisallowMultipleComponent]
    public sealed class SkelFollower : MonoBehaviour
    {
        public enum Source { None, Vmc }

        [Tooltip("The follow file, such as examples/claude/follow.json: which control follows which signal of the face.")] public TextAsset follow;
        [Tooltip("Turns the other way from what the follow file says with its mirror. Takes effect at once.")] public bool otherWay;
        [Range(0, 5), Tooltip("Times the strength of the follow file. Takes effect at once.")] public float strength = 1;
        [Tooltip("Where the face comes from. Vmc: a VMC tracker sends it to the port below. None: only See gives it.")] public Source source = Source.Vmc;
        [Tooltip("The UDP port the VMC protocol comes in on. The tracker must send to the same port.")] public int port = VmcTracker.UsualPort;
        [Tooltip("Lets other computers and phones on the network send the face to this one. Off: only this computer can, so nobody else on the network can move the figure.")] public bool otherComputers;
        [Tooltip("Called with the name and the new value of a link of the follow file that picks: a switch that went on (1) or off (0), a toggle that changed over, steps that went to another band. For a sound or anything else a gesture should set off.")]
        public UnityEvent<string, int> onPick = new UnityEvent<string, int>();
        /// <summary>The same as onPick, for code.</summary>
        public event Action<string, int> Picked;

        SkelPlayer player; VmcTracker tracker; Skel last; float since; bool dirty; readonly Face picture = new Face(); readonly Body limbs = new Body();
        TextAsset usedFollow; int usedPort; Source usedSource; bool usedOther;   // what the tracker was opened with, so a change of these reopens it

        /// <summary>Turns the figure. Null while this component is off, or its follow file is wrong.</summary>
        public Follower Follower { get; private set; }
        /// <summary>Whether a face is being followed now.</summary>
        public bool Following => Follower != null && Follower.Following;

        void OnEnable() { player = GetComponent<SkelPlayer>(); Begin(); }
        void OnDisable() { End(); }
        void OnValidate() { dirty = true; } // the socket is not touched here: Update reopens it if it must

        /// <summary>Takes how the person sits now as looking straight ahead.</summary>
        public void Recenter() { if (Follower != null) Follower.Recenter(); }
        /// <summary>A picture of a tracker of one's own. dt: seconds since the picture before. Null, or a face that is not Seen, means nobody is there.</summary>
        public void See(Face face, float dt) { if (Follower != null) Follower.See(face, dt); }
        /// <summary>A picture of a tracker that sees the body as well. Either may be null, or not Seen: a face and a body come and go on their own.</summary>
        public void See(Face face, Body body, float dt) { if (Follower != null) Follower.See(face, body, dt); }

        void Begin()
        {
            dirty = false; since = 0; usedFollow = follow; usedPort = port; usedSource = source; usedOther = otherComputers;
            if (player.rig == null) { Debug.LogError($"{name}: SkelPlayer has no rig", this); enabled = false; return; }
            last = player.Skel; if (last == null) { enabled = false; return; } // SkelPlayer has said why it could not build
            if (follow == null) { Debug.LogError($"{name}: SkelFollower needs a follow file, such as examples/claude/follow.json", this); enabled = false; return; }
            var map = FollowMap.Load(follow.text, last.Rig);
            if (!map.Ok) { Debug.LogError($"{name}: the follow file {follow.name} has errors:\n{string.Join("\n", map.Issues)}", this); enabled = false; return; }
            if (map.Issues.Count > 0) Debug.LogWarning($"{name}: the follow file {follow.name}:\n{string.Join("\n", map.Issues)}", this);
            Follower = new Follower(map); Follower.Picked += (n, v) => { Picked?.Invoke(n, v); onPick?.Invoke(n, v); }; Tune();
            OpenTracker();
        }
        void Tune() { var map = Follower.Map; Follower.Mirror = map.Mirror != otherWay; Follower.Strength = map.Strength * strength; }
        void OpenTracker()
        {
            if (source != Source.Vmc) return;
            try { tracker = new VmcTracker(port, otherComputers); }
            catch (Exception e) { Debug.LogError($"{name}: cannot listen on port {port}: {e.Message}. If another program has it, pick a free port here and send the tracker to it.", this); }
        }
        void End()
        {
            if (Follower != null && last != null) Follower.Release(last); // hand the figure back to its clips
            tracker?.Dispose(); tracker = null; Follower = null; last = null;
        }

        void Update()
        {
            if (dirty)
            {
                dirty = false;
                if (follow != usedFollow || port != usedPort || source != usedSource || otherComputers != usedOther) { End(); Begin(); return; }
            }
            if (Follower == null || !player.isActiveAndEnabled) return;
            var s = player.Skel; // the figure may be built again, which makes a new Skel: Step takes it every frame
            if (s == null) { enabled = false; return; } // it cannot be built, and SkelPlayer has said why, once
            last = s; Tune();
            float dt = Time.unscaledDeltaTime; since += dt; // real time, so that the speed of the figure does not change how it tracks
            if (tracker != null && tracker.Poll(picture, limbs)) { Follower.See(picture, limbs, since); since = 0; }
            Follower.Step(s, dt); // SkelPlayer poses the figure in LateUpdate, so the values must be there before
        }
    }
}
