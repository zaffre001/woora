// Going on with another rig: the one of before with an outfit file more or less. What is running is carried over by name.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Woora
{
    public sealed partial class Skel
    {
        /// <summary>Go on with another rig, such as Rig.With(outfit) or Rig.Without(name). Whatever has the same name in both goes on without a jump: clips, Set(), clothes, expressions and springs. Listeners stay.
        /// What is new starts as in a new figure, its springs at rest. What is gone is let go: a clip stops, and a group that wore it wears its default.
        /// Layers, bones and limbs have other numbers now, so look them up in Rig again. A listener of Event may call this too.</summary>
        public void Swap(Rig rig)
        {
            if (!rig.Ok) throw new InvalidOperationException("the rig has errors:\n" + string.Join("\n", rig.Issues));
            if (rig == Rig) return;
            var old = (Skel)MemberwiseClone(); var lanes = (float[])strength.Clone(); Start(rig); Array.Copy(lanes, strength, lanes.Length); // Start makes every array anew, so old keeps its own

            foreach (var t in old.Rig.Targets) if (rig.Targets.TryGetValue(t.Key, out int i)) { manual[i] = old.manual[t.Value]; covered[i] = old.covered[t.Value]; if (covered[i] > 0) covers++; }
            for (int i = 0; i < worn.Length; i++)
            {
                int g = old.Rig.SkinGroups.FindIndex(x => x.Name == rig.SkinGroups[i].Name); if (g < 0) continue; if (old.worn[g] < 0) { worn[i] = -1; continue; }
                int o = rig.SkinGroups[i].Options.FindIndex(x => x.Name == old.Rig.SkinGroups[g].Options[old.worn[g]].Name); if (o >= 0) worn[i] = o;
            }
            foreach (var v in voices) Carry(v);
            foreach (var f in faces) { var was = Array.Find(old.faces, x => x.Group.Name == f.Group.Name); if (was != null) Carry(was, f); }
            CarryTucks(old); CarrySprings(old); CarryForms(old); CarryBends(old); if (slices.Count > 0) Slices();
            Follow(); changed = true; muted = Array.IndexOf(live, false) >= 0; Look(visible); Refresh(); LookVersion++; OrderVersion++;
        }

        void Carry(Voice v)
        {
            if (v.Clip == Silence) return; var was = v.Clip;
            if (!Rig.Clips.TryGetValue(was.Name, out var c)) { v.Clip = Silence; v.Wind = null; return; } // its share goes to nothing, as after Stop
            v.Clip = c; v.Wind = c.Tracks.Find(t => t.Target == Rig.WindChannel);
            if (c.Length != was.Length || c.Loop != was.Loop || !c.Events.Select(e => e.Time).SequenceEqual(was.Events.Select(e => e.Time))) { float goal = v.Goal; Aim(v, v.Time + carry); v.Goal = goal; } // not the same clip any more
        }

        static void Carry(FaceState was, FaceState f)
        {
            int drawn = was.Group.All.Length - 1; int To(int i) => i < 0 ? -1 : i == drawn ? f.Group.All.Length - 1 : Array.FindIndex(f.Group.All, 0, f.Group.All.Length - 1, x => x.Name == was.Group.All[i].Name);
            for (int i = 0; i <= drawn; i++) { int k = To(i); if (k >= 0) { f.From[k] = was.From[i]; f.Own[k] = was.Own[i]; } }
            int now = To(was.Drawn); if (now >= 0) { f.Drawn = now; f.Now = f.Group.All[now]; }
            f.Held = To(was.Held); f.Was = To(was.Was); f.Since = was.Since; f.Fade = was.Fade; f.Blink = was.Blink && f.Group.Blink != null; f.ShutFrom = was.ShutFrom;
            if (was.Held >= 0 && f.Held < 0) { f.Was = -1; Finish(f); } // the expression is gone, so the clips have their say again
        }

        void CarrySprings(Skel old)
        {
            var rig = Rig; int n = rig.Bones.Count, was = old.Rig.Bones.Count; var number = new Dictionary<string, int>(); foreach (var b in rig.Bones) number[b.Name] = b.Index;
            // to: by old place, the new one. First the bones, then the masses of hair, as the springs have them
            var to = new int[was + old.Rig.Hair.Count]; for (int i = 0; i < to.Length; i++) to[i] = -1;
            void Copy<T>(T[] from, T[] into) { for (int i = 0; i < from.Length && i < to.Length; i++) if (to[i] >= 0 && to[i] < into.Length) into[to[i]] = from[i]; }
            foreach (var b in old.Rig.Bones)
            {
                if (!number.TryGetValue(b.Name, out int i)) continue; var now = rig.Bones[i];
                if (b.Chain != null == (now.Chain != null) && b.Chain?.Mass != null == (now.Chain?.Mass != null) && b.Helper?.Spring != null == (now.Helper?.Spring != null)) to[b.Index] = i; // else its springs say nothing about the new one
            }
            foreach (var m in old.Rig.Hair)
            {
                var now = rig.Hair.Find(x => x.Name == m.Name); bool same = now != null && m.Chains.Select(c => (c.Name, c.Count)).SequenceEqual(now.Chains.Select(c => (c.Name, c.Count)));
                if (same) { to[was + m.Index] = n + now.Index; (masses[now.Index] = old.masses[m.Index]).Slot = n + now.Index; }
                else foreach (var c in m.Chains) for (int i = 0; i < c.Count; i++) to[c.First + i] = -1;
            }
            Array.Clear(live, 0, live.Length); Copy(old.live.Take(was).ToArray(), live); // what is new is off until Dress puts it on, its springs at rest
            foreach (var k in old.Rig.Iks) { int i = rig.Iks.FindIndex(x => x.Name == k.Name); if (i >= 0) live[n + i] = old.live[was + old.Rig.Iks.IndexOf(k)]; }
            foreach (var p in old.Rig.Paths) { var now = rig.Paths.Find(x => x.Name == p.Name); if (now != null) live[n + rig.Iks.Count + now.Index] = old.live[was + old.Rig.Iks.Count + p.Index]; }
            fresh = new bool[n]; oldX = new float[n]; oldY = new float[n]; this.old = new Stance[n]; // Dress needs room for them also when no option brings anything

            Copy(old.angle, angle); Copy(old.speed, speed); Copy(old.prevAngle, prevAngle); Copy(old.stretch, stretch); Copy(old.stretchSpeed, stretchSpeed); Copy(old.prevStretch, prevStretch); Copy(old.rigid, rigid); Copy(old.offset, offset);
            Copy(old.px, px); Copy(old.py, py); Copy(old.vx, vx); Copy(old.vy, vy); Copy(old.ax, ax); Copy(old.ay, ay); Copy(old.slack, slack); Copy(old.young, young);
            Copy(old.softX, softX); Copy(old.softY, softY); Copy(old.softVx, softVx); Copy(old.softVy, softVy); Copy(old.prevSoftX, prevSoftX); Copy(old.prevSoftY, prevSoftY); Copy(old.facing, facing);
            Copy(old.rot, rot); Copy(old.World, World); Copy(old.frame, frame); Copy(old.ikTurn, ikTurn); Copy(old.ikFull, ikFull); Copy(old.ikOver, ikOver); Copy(old.longer, longer); Copy(old.pathTurn, pathTurn);
        }

        void CarryForms(Skel old)
        {
            for (int i = 0; i < formAt.Length; i++) formAt[i] = float.NaN; // Place puts those that nothing is carried to at their value
            foreach (var f in old.Rig.Forms)
            {
                var now = Rig.Forms.Find(x => x.Name == f.Name); if (now == null || f.Spring == null || now.Spring == null || !now.By.SequenceEqual(f.By)) continue;
                for (int k = 0; k < 3; k++) { int a = 3 * f.Index + k, b = 3 * now.Index + k; formAt[b] = old.formAt[a]; prevFormAt[b] = old.prevFormAt[a]; formSpeed[b] = old.formSpeed[a]; formOffset[b] = old.formOffset[a]; }
            }
            if (old.heldSwing.Length > 0 && heldSwing.Length > 0) foreach (var c in old.Rig.Chains) { var now = Rig.Chains.Find(x => x.Name == c.Name); if (now != null) heldSwing[now.First] = old.heldSwing[c.First]; }
        }
    }
}
