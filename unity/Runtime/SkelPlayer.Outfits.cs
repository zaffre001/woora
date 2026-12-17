using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Woora
{
    // Outfits from files of their own, put on and taken off while the figure plays.
    public sealed partial class SkelPlayer
    {
        sealed class Extra { public string Name, Text; public Atlas Sheet; public Texture2D[] Pages; }
        readonly List<Extra> extras = new List<Extra>(); Texture2D[] textures; // textures: the pages of the rig, and after them those of the outfits

        /// <summary>Load clothes from an outfit file, with the atlas.json and the pages that woora atlas makes from it. Everything that plays goes on. Gives the outfit's name, for RemoveOutfit.
        /// Wear() then puts on its options; a group that it brings starts with its default. A file that does not fit throws an ArgumentException that says why, and the figure stays as it is.
        /// It is kept when the figure is built again, but is not saved with the scene. The pages belong to the caller, and must stay until the outfit is removed.</summary>
        public string AddOutfit(TextAsset outfit, TextAsset atlas, params Texture2D[] pages) => AddOutfit(outfit.text, atlas == null ? null : atlas.text, pages);
        /// <summary>The same with the text of the two files. atlas may be null for an outfit without layers.</summary>
        public string AddOutfit(string outfit, string atlas, params Texture2D[] pages)
        {
            var s = Needed(); var e = new Extra { Text = outfit, Sheet = string.IsNullOrEmpty(atlas) ? new Atlas() : Atlas.Load(atlas), Pages = pages ?? new Texture2D[0] };
            var r = Put(s.Rig, e); foreach (var i in r.Issues) if (i.Level != "error" && i.Path.StartsWith(e.Name + ":")) Debug.LogWarning($"{rig.name}: {i}", this);
            extras.Add(e); Go(s, r); return e.Name;
        }

        /// <summary>Take an outfit away again, by its name. A group that wore something of it wears its default, its clips stop, and everything else goes on. Its pages are free to be unloaded after this.
        /// Throws an ArgumentException when there is none of this name, or when another outfit needs it.</summary>
        public void RemoveOutfit(string name)
        {
            var s = Needed(); var r = s.Rig.Without(name); if (!r.Ok) throw new ArgumentException($"\"{name}\" cannot be removed, another outfit needs it:\n" + Errors(r));
            extras.RemoveAll(e => e.Name == name); Go(s, r);
        }

        /// <summary>The names of the outfits that are loaded, the first one first.</summary>
        public IReadOnlyList<string> AddedOutfits => extras.ConvertAll(e => e.Name);

        Skel Needed() => Skel ?? throw new InvalidOperationException($"{name}: the figure could not be built, so it cannot take an outfit"); // Build has said why
        static string Errors(Rig r) => string.Join("\n", r.Issues.Where(i => i.Level == "error"));

        /// <summary>The rig with an outfit, or an ArgumentException.</summary>
        static Rig Put(Rig r, Extra e)
        {
            r = e.Sheet.LoadOutfit(r, e.Text); if (!r.Ok) throw new ArgumentException("the outfit does not fit this figure:\n" + Errors(r)); e.Name = r.Outfits[r.Outfits.Count - 1];
            string misfit = Misfit(e.Sheet, e.Pages); return misfit == null ? r : throw new ArgumentException($"{e.Name}: {misfit}");
        }
        static string Misfit(Atlas a, Texture2D[] pages)
        {
            for (int i = 0; i < a.Pages.Count; i++)
            {
                var t = i < pages.Length ? pages[i] : null; var p = a.Pages[i]; if (t != null && Mathf.Abs(t.width * p.H / (float)(t.height * p.W) - 1) < 0.01f) continue;
                return $"page {i} should be {p.Image}, {p.W}x{p.H}" + (t == null ? "" : $", but {t.name} is {t.width}x{t.height}. Pack the atlas again");
            }
            return null;
        }

        /// <summary>The outfits that were there before the figure was built again. One that does not fit any more is dropped.</summary>
        Rig Again(Rig r)
        {
            foreach (var e in extras.ToArray()) try { r = Put(r, e); } catch (ArgumentException x) { extras.Remove(e); Debug.LogError($"{name}: {e.Name}: {x.Message}", this); }
            Join(sheet); return r;
        }
        /// <summary>Puts the pages of the outfits after those of the rig, given the rig's own atlas.</summary>
        void Join(Atlas own)
        {
            var all = pages.Take(own.Pages.Count).ToList(); sheet = own; // pages may have more than the atlas knows
            foreach (var e in extras) { sheet = sheet.With(e.Name, e.Sheet); all.AddRange(e.Pages.Take(e.Sheet.Pages.Count)); }
            textures = all.ToArray();
        }
        void Go(Skel s, Rig r) { Join(Atlas.Load(atlas.text)); Lay(r); s.Swap(r); Draw(); }
    }
}
