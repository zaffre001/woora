using System;
using System.Linq;

namespace Woora
{
    /// <summary>A figure made ready to be shown, by <see cref="SkelPlayer.Prepare"/>. <see cref="SkelPlayer.Show"/> uses it once.</summary>
    public sealed class Prepared
    {
        internal Atlas Sheet;
        internal Rig Rig;
        internal Skel Skel;
    }

    public sealed partial class SkelPlayer
    {
        /// <summary>
        /// The slow part of <see cref="Build"/>, without Unity, so it can run on any thread: reads the rig, starts the clip at a time
        /// and lets the springs settle for warm seconds (0: as long as the clip needs). Throws an ArgumentException if the rig has errors.
        /// </summary>
        public static Prepared Prepare(string rig, string atlas, string clip = null, float at = 0, float warm = 0)
        {
            var p = new Prepared { Sheet = Atlas.Load(atlas) };
            p.Rig = p.Sheet.LoadRig(rig);
            if (!p.Rig.Ok) throw new ArgumentException(string.Join("\n", p.Rig.Issues.Where(i => i.Level == "error")));
            p.Skel = new Skel(p.Rig);
            if (!string.IsNullOrEmpty(clip)) p.Skel.Play(clip);
            p.Skel.Settle(at, warm);
            return p;
        }

        /// <summary>
        /// Shows a prepared figure, on the main thread. Add the player with rig left empty, so that it does not build itself, then fill
        /// rig, atlas, pages and shader and call this. outfits and faces are not applied: give them to Skel afterwards.
        /// </summary>
        public void Show(Prepared p)
        {
            Clear(); stale = false; sheet = p.Sheet;
            string misfit = Misfit(sheet, pages); if (misfit != null) throw new ArgumentException(misfit);
            Join(sheet); last = transform.position; angle = 0; side = 0;
            Lay(p.Rig); skel = p.Skel; skel.Event += Heard; skel.Ended += Done; Draw();
        }
    }
}
