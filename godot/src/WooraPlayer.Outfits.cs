// Outfits from files of their own, put on and taken off while the figure plays.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Woora.Godot
{
    sealed unsafe partial class WooraPlayer
    {
        sealed class Extra { public string Name, Path, AtlasPath; public Atlas Sheet; }
        readonly List<Extra> extras = new List<Extra>(); Atlas own; // own: the atlas of the rig by itself. The pages of the outfits are in pages after those of the rig, in this order

        /// <summary>Gives the name of the outfit, or nothing when it does not fit: then the error says why, and the figure stays as it is.</summary>
        string AddOutfit(string path, string at)
        {
            int first = pages.Count;
            try
            {
                var s = Skel; first = pages.Count; string dir = path.Substring(0, path.LastIndexOf('/') + 1); var e = new Extra { Path = path, AtlasPath = at != "" ? at : dir + "atlas.json" };
                var r = Put(s.Rig, e); foreach (var i in r.Issues) if (i.Level != "error" && i.Path.StartsWith(e.Name + ":")) Gd.Warn($"{path}: {i}");
                extras.Add(e); Go(s, r); return e.Name;
            }
            catch (Exception x) when (x is ArgumentException || x is InvalidOperationException || x is FormatException) { DropPages(first, pages.Count - first); Gd.Error($"{path}: {x.Message}"); return ""; }
        }

        /// <summary>False when there is none of this name, or another outfit needs it.</summary>
        bool RemoveOutfit(string name)
        {
            try
            {
                var s = Skel; var r = s.Rig.Without(name); if (!r.Ok) throw new ArgumentException($"\"{name}\" cannot be removed, another outfit needs it:\n" + Errors(r));
                int k = extras.FindIndex(e => e.Name == name), first = own.Pages.Count + extras.Take(k).Sum(e => e.Sheet.Pages.Count), count = extras[k].Sheet.Pages.Count; extras.RemoveAt(k);
                StopDrawing(); DropPages(first, count); Go(s, r); return true;
            }
            catch (Exception x) when (x is ArgumentException || x is InvalidOperationException) { Gd.Error(x.Message); return false; }
        }
        static string Errors(Rig r) => string.Join("\n", r.Issues.Where(i => i.Level == "error"));

        /// <summary>The rig with an outfit, whose pages are then the last ones.</summary>
        Rig Put(Rig r, Extra e)
        {
            string text = Read(e.Path); using (var there = Gd.CallStatic("FileAccess", "file_exists", e.AtlasPath)) e.Sheet = there.Bool ? Atlas.Load(Read(e.AtlasPath)) : new Atlas(); // an outfit without layers needs none
            r = e.Sheet.LoadOutfit(r, text); if (!r.Ok) throw new ArgumentException((e.Sheet.Pages.Count == 0 ? $"there is no atlas at {e.AtlasPath}. Make it with: woora atlas {e.Path.Substring(e.Path.LastIndexOf('/') + 1)}\n" : "") + Errors(r));
            LoadPages(e.Sheet, e.AtlasPath.Substring(0, e.AtlasPath.LastIndexOf('/') + 1)); e.Name = r.Outfits[r.Outfits.Count - 1]; return r;
        }
        void DropPages(int first, int count) { for (int i = first; i < first + count; i++) pages[i].Dispose(); pages.RemoveRange(first, count); pageRids.RemoveRange(first, pageRids.Count - first < count ? pageRids.Count - first : count); }

        /// <summary>The outfits that were there before the figure was built again. One that does not fit any more is dropped.</summary>
        Rig AddAgain(Rig r)
        {
            foreach (var e in extras.ToArray())
            {
                int first = pages.Count; try { r = Put(r, e); }
                catch (Exception x) when (x is ArgumentException || x is FormatException) { extras.Remove(e); DropPages(first, pages.Count - first); Gd.Error($"{e.Path}: {x.Message}"); }
            }
            Join(); return r;
        }
        void Join() { sheet = own; foreach (var e in extras) sheet = sheet.With(e.Name, e.Sheet); }
        void Go(Skel s, Rig r) { StopDrawing(); Join(); s.Swap(r); StartDrawing(); Draw(); }
    }
}
