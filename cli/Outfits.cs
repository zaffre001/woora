// Command line side of outfit files.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Woora.Cli
{
    static partial class Program
    {
        static readonly Dictionary<string, string> wardrobe = new Dictionary<string, string>(); // by outfit, the folder of its pictures

        static JObj Document(string json) { try { return Json.Parse(json) as JObj; } catch (FormatException) { return null; } }
        static string Field(JObj o, string key) => o != null && o.Map.TryGetValue(key, out var v) ? v as string : null;
        static bool IsOutfit(string json) => Document(json)?.Map.ContainsKey("wooraOutfit") == true;

        /// <summary>The file of a picture that an outfit has brought, or null for one of the rig.</summary>
        static string OutfitFile(string image) { int colon = image.IndexOf(':'); return colon > 0 && wardrobe.TryGetValue(image.Substring(0, colon), out var dir) ? Path.Combine(dir, image.Substring(colon + 1)) : null; }

        /// <summary>Adds the files of --with to the loaded rig.</summary>
        static void AddOutfits()
        {
            foreach (var path in List("with") ?? new string[0])
            {
                if (!rig.Ok) return; if (!File.Exists(path)) throw new Fail($"--with: no file at {path}");
                string json = File.ReadAllText(path); var o = Document(json); string name = Field(o, "name") ?? "";
                if (!rig.Outfits.Contains(name)) wardrobe[name] = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)), Field(o, "images") ?? "");
                rig = rig.With(json, i => Pic(Rig.InOutfit(name, i)).Alpha());
            }
        }

        /// <summary>The issues that are found by looking at the figure name a thing and not a place in a file. For what an outfit has brought, its name goes before that.</summary>
        static Issue Placed(Issue i)
        {
            foreach (var o in rig.Origins) if (i.Path == o.Key || i.Path.StartsWith(o.Key + ".")) return new Issue { Level = i.Level, Path = $"{o.Value}: {i.Path}", Message = i.Message, Hint = i.Hint };
            return i;
        }

        /// <summary>Loads the pictures of an outfit file by themselves, to be packed. False when the file is not one.</summary>
        static bool OutfitPictures(string path)
        {
            if (Opt("with") != null) throw new Fail("every file has an atlas of its own: pack the rig without --with, and then each outfit with woora atlas outfit.json");
            string json = File.Exists(path) ? File.ReadAllText(path) : ""; if (!IsOutfit(json)) return false;
            if (Opt("o") == null && File.Exists(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)), "rig.json"))) throw new Fail("there is a rig in this folder, and its atlas would be lost: give the outfit a folder of its own, or name another one with -o");
            file = path; imagesDir = Field(Document(json), "images") ?? ""; rig = Rig.Pictures(json, i => Pic(i).Alpha());
            if (!rig.Ok) { Out(new { ok = false, issues = rig.Issues.Select(Show) }); Environment.Exit(1); } return true;
        }
    }
}
