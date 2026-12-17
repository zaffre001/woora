// An atlas together with those of outfits. Every file keeps its own pages; only their numbers go on from one to the next.
using System.Linq;

namespace Woora
{
    public sealed partial class Atlas
    {
        /// <summary>The rig with an outfit file whose pictures are in this atlas, as LoadRig does for a rig.</summary>
        public Rig LoadOutfit(Rig rig, string json) => rig.With(json, (image, layer) => Alpha(image, layer), true);

        /// <summary>A new atlas with the pages of this one and after them those of an outfit. Its pictures have the names that Layer.Image has in Rig.With.</summary>
        public Atlas With(string outfit, Atlas more)
        {
            var a = new Atlas(); int first = Pages.Count; a.Pages.AddRange(Pages.Concat(more.Pages)); foreach (var i in Images) a.Images[i.Key] = i.Value;
            foreach (var i in more.Images) { var e = i.Value; a.Images[Rig.InOutfit(outfit, i.Key)] = new Entry { Page = e.Page + first, X = e.X, Y = e.Y, W = e.W, H = e.H, Grid = e.Grid, Own = e.Own }; }
            return a;
        }
    }
}
