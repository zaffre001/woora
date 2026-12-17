// A whole figure in one file, for programs that take a model from somebody else, such as the streaming page in web/demo/face.html.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Woora.Vtuber;

namespace Woora.Cli
{
    static partial class Program
    {
        /// <summary>The rig, its layers on pages and its follow file as one JSON file, with what a page needs for its buttons, so that it need not read the rig.</summary>
        static int PackCmd(string path)
        {
            if (Opt("with") != null) throw new Fail("pack takes the rig alone. Put the clothes under \"skins\" in the rig to have them in the file");
            int max = (int)Num("max", 4096, 64, 16384), pad = (int)Num("pad", 4, 2, 256); Load(path); string here = Path.GetDirectoryName(Path.GetFullPath(path)), o = Opt("o", Path.GetFileName(here) + ".woora"), name = Path.GetFileNameWithoutExtension(o); if (Path.GetExtension(o) != ".woora") throw new Fail("the file must end in .woora");
            string mapPath = Opt("map") ?? Path.Combine(here, "follow.json"), map = Opt("map") != null || File.Exists(mapPath) ? ReadFile(mapPath, "follow file") : null; var issues = new List<Issue>();
            if (map != null) { var m = FollowMap.Load(map, rig); issues = Named(mapPath, m.Issues); if (!m.Ok) { Out(new { ok = false, issues = issues.Where(i => i.Level == "error").Select(Show) }); return 1; } }
            var view = Frame(0); var a = Atlas.Pack(rig, i => Pic(i).Px, max, pad, Num("pot", 1, 0, 1) > 0);
            var pages = new Fields { All = a.Pages.Select(p => (p.Image, (object)System.Convert.ToBase64String(Png.Bytes(new Picture(p.W, p.H) { Px = p.Px })))).ToList() };
            Fields Groups(IEnumerable<SkinGroup> all) => new Fields { All = all.Select(g => (g.Name, (object)new { options = g.Options.Select(x => x.Name), start = g.Default < 0 ? null : g.Options[g.Default].Name })).ToList() };
            var b = new System.Text.StringBuilder(); Write(b, new
            {
                wooraModel = 1, name, view = new[] { view.X, view.Y, view.W, view.H },
                clips = new Fields { All = rig.Clips.Values.Select(c => (c.Name, (object)new { length = c.Length, loop = c.Loop })).ToList() },
                outfits = Groups(rig.SkinGroups), faces = Groups(rig.FaceGroups), rig = File.ReadAllText(path), atlas = a.ToJson(), follow = map, pages
            }, 0);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(o))); File.WriteAllText(o, b.ToString() + "\n");
            Out(new { model = o, bytes = (int)new FileInfo(o).Length, pages = a.Pages.Count, follows = map != null, hint = map != null ? null : "no follow.json beside the rig, so the figure will play its clips but follow no face. See \"The VTuber module\" in SPEC.md", issues = issues.Select(Show) });
            return 0;
        }
    }
}
