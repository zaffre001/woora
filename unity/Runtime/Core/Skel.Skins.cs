// What the figure is wearing: which layers are drawn, and which bones, helpers, chains and limbs that belong to an outfit are there to move.
// All the others always run, so a change of clothes never shows in their motion.
using System;
using System.Linq;

namespace Woora
{
    public sealed partial class Skel
    {
        int[] worn;                     // option of each group, -1 is nothing
        bool[] onlyWorn;                // layers that some option shows: hidden unless such an option is worn
        bool[] visible, spare;

        /// <summary>Goes up each time the set of visible layers changes.</summary>
        public int LookVersion { get; private set; }

        void StartSkins()
        {
            int n = Rig.Layers.Count; onlyWorn = new bool[n]; visible = new bool[n]; spare = new bool[n]; worn = new int[Rig.SkinGroups.Count];
            for (int g = 0; g < worn.Length; g++)
            {
                worn[g] = Rig.SkinGroups[g].Default;
                foreach (var o in Rig.SkinGroups[g].Options) foreach (int i in o.Show) onlyWorn[i] = true;
            }
            StartFaces(); Look(visible); StartTucks(); StartBrought();
        }

        void Look(bool[] v)
        {
            for (int i = 0; i < v.Length; i++) v[i] = !onlyWorn[i];
            for (int g = 0; g < worn.Length; g++) if (worn[g] >= 0) foreach (int i in Rig.SkinGroups[g].Options[worn[g]].Show) v[i] = true;
            foreach (var f in faces) foreach (int i in f.Now.Show) v[i] = true;
            for (int g = 0; g < worn.Length; g++) if (worn[g] >= 0) foreach (int i in Rig.SkinGroups[g].Options[worn[g]].Hide) v[i] = false; // last: hide beats show
            foreach (var f in faces) foreach (int i in f.Now.Hide) v[i] = false;
        }

        /// <summary>Change one group. null or "none" takes it off. Layers change at once, the bones and springs that come with it from the next Update.</summary>
        public void Wear(string group, string option)
        {
            int g = Group(group), o = -1; var all = Rig.SkinGroups[g].Options;
            if (option != null && option != "none")
            {
                for (int i = 0; i < all.Count; i++) if (all[i].Name == option) o = i;
                if (o < 0) throw new ArgumentException($"\"{group}\" has no option named \"{option}\". {Suggest(option, all.Select(x => x.Name).Append("none").ToArray(), "options")}");
            }
            if (worn[g] == o) return;
            worn[g] = o; when[g] = ++dressed; if (brought.Length > 0) { Follow(); changed = true; } TuckAgain(); LookAgain();
        }
        void LookAgain()
        {
            Look(spare);
            for (int i = 0; i < spare.Length; i++) if (spare[i] != visible[i]) { (visible, spare) = (spare, visible); LookVersion++; return; }
        }

        /// <summary>The option a group is wearing, or null.</summary>
        public string Worn(string group) { int g = Group(group); return worn[g] < 0 ? null : Rig.SkinGroups[g].Options[worn[g]].Name; }

        /// <summary>Whether the current outfit shows this layer. Its alpha channel is separate.</summary>
        public bool Visible(Layer l) => visible[l.Index];

        // ---- bones and constraints that come with an option ----

        bool[] brought;                 // by bone, then by limb, then by path: named by some option, so off unless such an option is worn. Empty when no option brings any
        bool[] active, live;            // the same order: on in the current outfit, and in the pose
        bool[] fresh;                   // comes on in this change of clothes
        bool changed, muted;            // the outfit is not in the pose yet; something is off in the pose
        int dressing;                   // 1 and 2: posing in the old and in the new outfit, only to put springs in place
        float[] oldX, oldY; Stance[] old; // pivots, places of rest and turns in the old outfit
        int[] young;                    // steps until a spring that was just put on feels everything
        const int Young = 12;

        void StartBrought()
        {
            int n = Rig.Bones.Count, limbs = n + Rig.Iks.Count, all = limbs + Rig.Paths.Count; active = new bool[all]; live = new bool[all]; young = new int[n + Rig.Hair.Count]; bool any = false; brought = new bool[all];
            foreach (var g in Rig.SkinGroups) foreach (var o in g.Options) { foreach (int i in o.With) any = brought[i] = true; foreach (int k in o.Limbs) any = brought[n + k] = true; foreach (int k in o.Paths) any = brought[limbs + k] = true; }
            any |= Rig.Tucks.Exists(t => t.Top.Chains.Length > 0);
            if (!any) brought = new bool[0];
            int some = any ? n : 0; fresh = new bool[some]; oldX = new float[some]; oldY = new float[some]; old = new Stance[some];
            Follow(); Array.Copy(active, live, all); muted = Array.IndexOf(live, false) >= 0;
        }

        /// <summary>Whether a bone moves in the current outfit. One that does not stays fixed to its parent, and so does everything that hangs from it.</summary>
        public bool Active(Bone b) => active[b.Index];
        /// <summary>Whether a limb reaches for its target in the current outfit.</summary>
        public bool Active(Ik k) => active[Rig.Bones.Count + Rig.Iks.IndexOf(k)];
        /// <summary>Whether a path moves its bones in the current outfit.</summary>
        public bool Active(BonePath p) => active[Rig.Bones.Count + Rig.Iks.Count + p.Index];

        void Follow()
        {
            int n = Rig.Bones.Count, limbs = n + Rig.Iks.Count; for (int i = 0; i < active.Length; i++) active[i] = brought.Length == 0 || !brought[i];
            for (int g = 0; g < worn.Length; g++) if (worn[g] >= 0) { var o = Rig.SkinGroups[g].Options[worn[g]]; foreach (int i in o.With) active[i] = true; foreach (int k in o.Limbs) active[n + k] = true; foreach (int k in o.Paths) active[limbs + k] = true; }
            foreach (var t in Rig.Tucks) if (tucks[t.Index] > 0) foreach (int i in t.Top.Chains) active[i] = false; // a hem inside the trousers does not swing
            for (int i = 0; i < n; i++) { int p = Rig.Bones[i].Parent; if (p >= 0 && !active[p]) active[i] = false; } // parents come first in the list
            for (int i = n; i < limbs; i++) { var k = Rig.Iks[i - n]; if (!active[k.First] || k.Second >= 0 && !active[k.Second]) active[i] = false; }
            foreach (var p in Rig.Paths) foreach (int b in p.Bones) if (!active[b]) active[limbs + p.Index] = false;
        }

        /// <summary>Takes a change of clothes into the pose before anything else happens to it. Springs that come on start at rest where they are now;
        /// of the others, those that hang from something that the change put elsewhere go along without feeling it.</summary>
        void Dress()
        {
            if (!changed) return; changed = false; bool any = false;
            for (int i = 0; i < live.Length; i++) { bool differs = active[i] != live[i]; any |= differs; if (i < fresh.Length) fresh[i] = differs && active[i]; }
            if (!any) return; // taken off and put on again
            if (primed) { dressing = 1; Evaluate(0); Pose(true, 1); }
            Array.Copy(active, live, live.Length); muted = Array.IndexOf(live, false) >= 0;
            if (primed) { dressing = 2; Evaluate(0); Pose(true, 1); dressing = 0; } // before the first step every spring starts at rest anyway
        }

        /// <summary>What is off has no channels of its own, whoever asks for them.</summary>
        void Mute()
        {
            int n = Rig.Bones.Count;
            for (int i = 0; i < n; i++)
            {
                if (live[i]) continue; var b = Rig.Bones[i]; int c = i * Rig.PerBone; Array.Clear(Channels, c, Rig.PerBone);
                if (b.Helper != null) Channels[c + Rig.HelperMix] = -1; else if (b.Chain != null && b.Link == 0) Channels[c + Rig.ChainMix] = -1;
            }
            int limbs = n + Rig.Iks.Count; foreach (var p in Rig.Paths) if (!live[limbs + p.Index]) Channels[p.MixChannel] = -p.Mix;
            for (int i = n; i < limbs; i++) if (!live[i]) { var k = Rig.Iks[i - n]; Channels[k.MixChannel] = -k.Mix; }
        }

        /// <summary>While dressing, a spring that was on already only goes along with its pivot, its place of rest and the way its parent points.
        /// True when that is all there is to do; by says how far the last three are from where they were.</summary>
        bool Carried(int i, float x, float y, Stance now, out Stance by)
        {
            by = default; if (dressing == 0 || fresh[i]) return false;
            if (dressing == 1) { oldX[i] = x; oldY[i] = y; old[i] = now; return true; }
            px[i] += x - oldX[i]; py[i] += y - oldY[i]; by = new Stance { A = now.A - old[i].A, B = now.B - old[i].B, Way = now.Way - old[i].Way }; return true;
        }
        struct Stance { public float A, B, Way; }

        /// <summary>How much of its pivot's movement a spring feels. One that was just put on cannot tell yet how fast it was already going,
        /// so it takes the first speed it sees as given, and the rest comes in little by little.</summary>
        float Feels(int i, float speedX, float speedY)
        {
            if (young[i] == 0) return 1; if (young[i] == Young) { vx[i] = speedX; vy[i] = speedY; }
            return 1 - --young[i] / (float)Young;
        }

        int Group(string name)
        {
            for (int g = 0; g < worn.Length; g++) if (Rig.SkinGroups[g].Name == name) return g;
            throw new ArgumentException($"no skin group named \"{name}\". {(worn.Length == 0 ? "this rig has no skins" : Suggest(name ?? "", Rig.SkinGroups.Select(x => x.Name).ToArray(), "groups"))}");
        }
        static string Suggest(string name, string[] known, string what) => Names.Hint(name, known) ?? $"{what}: {string.Join(", ", known)}";
    }
}
