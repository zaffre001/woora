// Command line side of the atlas.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Woora.Cli
{
    static partial class Program
    {
        static int AtlasCmd(string path)
        {
            int max = (int)Num("max", 4096, 64, 16384), pad = (int)Num("pad", 4, 2, 256); if (!OutfitPictures(path)) Load(path); string dir = Opt("o", Path.GetDirectoryName(Path.GetFullPath(path)));
            var a = Atlas.Pack(rig, i => Pic(i).Px, max, pad, Num("pot", 1, 0, 1) > 0); // pot: sides are powers of two, or Unity does not compress a page with mipmaps
            Directory.CreateDirectory(dir);
            foreach (var p in a.Pages) Png.Write(Path.Combine(dir, p.Image), new Picture(p.W, p.H) { Px = p.Px });
            string json = Path.Combine(dir, "atlas.json"); File.WriteAllText(json, a.ToJson());
            Out(new
            {
                atlas = json, images = a.Images.Values.Distinct().Count(),
                pages = a.Pages.Select((p, i) => { var on = a.Images.Values.Distinct().Where(e => e.Page == i).ToList(); return new { image = p.Image, size = new[] { p.W, p.H }, images = on.Count, full = R(on.Sum(e => e.W * (float)e.H) / (p.W * (float)p.H)) }; })
            });
            return 0;
        }
    }
}
