using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Woora.Cli;

namespace Woora.Tests
{
    static partial class Tests
    {
        static void NoteTests()
        {
            // two pictures beside each other, one that is not worn on top of them, and a hidden one
            var s = Make("'bones':{'a':{'at':[100,100]},'b':{'at':[300,100]}},'layers':[{'name':'A','at':[50,50],'bind':'a'},{'name':'B','at':[250,50],'bind':'b'},{'name':'C','at':[50,50],'bind':'b'},{'name':'D','at':[50,50],'bind':'b','hidden':true}],'skins':{'g':{'default':'x','options':{'x':{'show':[]},'y':{'show':['C']}}}}".Replace('\'', '"')); s.Settle();
            var m = Program.Under(s, new float[] { 60, 60, 140, 140 }); Ok("a line means the layer it crosses, not one that is off or hidden", m.layers.SequenceEqual(new[] { "A" }), string.Join(" ", m.layers)); Ok("and the bone there", m.bones.SequenceEqual(new[] { "a" }), string.Join(" ", m.bones));
            Ok("its box is in canvas pixels", m.box.SequenceEqual(new float[] { 60, 60, 80, 80 }), string.Join(" ", m.box));
            m = Program.Under(s, new float[] { 20, 20, 400, 20, 400, 180, 20, 180, 20, 22 }); Ok("a closed line means what it goes round", m.layers.OrderBy(x => x).SequenceEqual(new[] { "A", "B" }), string.Join(" ", m.layers));
            m = Program.Under(s, new float[] { 5, 5, 8, 8 }); Ok("beside the figure there is nothing", m.layers.Count == 0 && m.bones.Count == 0);
            s.Wear("g", "y"); m = Program.Under(s, new float[] { 60, 60, 140, 140 }); Ok("what is worn counts", m.layers.SequenceEqual(new[] { "C" }), string.Join(" ", m.layers));

            string dir = Path.Combine(Path.GetTempPath(), "woora-notes-" + Guid.NewGuid().ToString("N")); var book = new NoteBook(Path.Combine(dir, "rig.json"));
            try
            {
                Ok("no notes at first, and no folder made", book.Read().Count == 0 && !Directory.Exists(dir));
                string odd = "line one\n   \"two\" \\ {머리}"; var none = new List<(string, object)>();
                Ok("notes are counted from 1", book.Add(odd, new byte[] { 1 }, none) == 1 && book.Add("b", null, none) == 2); var all = book.Read(); Ok("a text comes back as it was", all.Count == 2 && all[0].Text == odd, all[0].Text);
                Ok("with its picture", all[0].Image == "0001.png" && File.Exists(Path.Combine(book.Folder, "0001.png")) && all[1].Image == null);
                book.Done(1, "heavier"); all = book.Read(); Ok("an answer closes its own note only", all[0].Answer != null && all[1].Answer == null);
                string said = null; try { book.Done(1, ""); } catch (Exception e) { said = e.Message; } Ok("and only once", said != null); said = null; try { book.Done(9, ""); } catch (Exception e) { said = e.Message; } Ok("a note that is not there cannot be answered", said != null);
                Ok("a number is not used twice", book.Add("c", null, none) == 3);
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }
    }
}
