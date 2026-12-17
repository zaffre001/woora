// Layers that show one cell of a sheet, a picture that holds many drawings. From here on such a cell is like a file of its own.
using System;
using System.Collections.Generic;

namespace Woora
{
    /// <summary>A rectangle of a sheet, in its pixels. Where it lies is known only once the sheet has been read, which a rig loaded through an atlas never does.</summary>
    public sealed class Cell
    {
        public string File; public int X, Y, W, H, SheetW, SheetH;
        int cols, rows, number;                                // 0: the rectangle was given

        /// <summary>What the cell is called wherever a picture needs a name. No file can have it, since the sheet is no folder.</summary>
        internal string Key => cols > 0 ? $"{File}/{cols}x{rows}/{number}" : $"{File}/{X},{Y},{W},{H}";

        /// <summary>The cell that a layer asks for, or null if it shows a whole file or asks in a wrong way.</summary>
        internal static Cell Read(Node layer, string file)
        {
            var at = layer["cell"]; var grid = layer["grid"]; if (!at.Exists && !grid.Exists) return null;
            if (!at.Exists) { grid.Error("grid divides a sheet, but the layer does not say which cell it shows", "add \"cell\": 1 for the one at the top left"); return null; }
            if (grid.Exists)
            {
                var g = grid.Nums(2, "[columns, rows]"); if (g == null) return null;
                if (!Whole(g, 1) || g[0] > 256 || g[1] > 256) { grid.Error("columns and rows must be whole numbers in 1..256"); return null; }
                int all = (int)(g[0] * g[1]); if (!at.IsNum) { at.Error("with a grid, cell is a number", $"use 1..{all}, from left to right and then down"); return null; }
                float k = at.Num(1, 1, all); if (k != MathF.Round(k)) { at.Error($"expected a whole number, got {k}", $"use 1..{all}, from left to right and then down"); return null; }
                return new Cell { File = file, cols = (int)g[0], rows = (int)g[1], number = (int)k };
            }
            if (at.IsNum) { at.Error("a cell given by its number needs a grid to count in", "add \"grid\": [columns, rows], or write the cell as [x, y, width, height]"); return null; }
            var r = at.Nums(4, "a rectangle [x, y, width, height] of the sheet"); if (r == null) return null;
            if (!Whole(r, 0) || r[2] < 1 || r[3] < 1) { at.Error("a cell is [x, y, width, height] in whole pixels of the sheet, with a width and height of at least 1"); return null; }
            return new Cell { File = file, X = (int)r[0], Y = (int)r[1], W = (int)r[2], H = (int)r[3] };
        }
        static bool Whole(float[] v, float least) => Array.TrueForAll(v, x => x >= least && x == MathF.Round(x));

        /// <summary>The alpha of the cell, or null and an issue.</summary>
        internal AlphaImage Cut(AlphaImage sheet, Node layer)
        {
            if (sheet.A == null) { layer["image"].Error("a cell can only be cut from a picture with pixels", "load an atlas with Atlas.LoadRig"); return null; }
            SheetW = sheet.W; SheetH = sheet.H;
            if (cols > 0) // a size that cannot be divided evenly gives cells that differ by a pixel, with nothing left over
            {
                int c = (number - 1) % cols, r = (number - 1) / cols; X = c * SheetW / cols; Y = r * SheetH / rows; W = (c + 1) * SheetW / cols - X; H = (r + 1) * SheetH / rows - Y;
                if (W < 1 || H < 1) { layer["grid"].Error($"the sheet is only {SheetW}x{SheetH} and has no room for {cols}x{rows} cells"); return null; }
            }
            else if ((long)X + W > SheetW || (long)Y + H > SheetH) { layer["cell"].Error($"the cell reaches outside the sheet, which is {SheetW}x{SheetH}"); return null; }
            var a = new AlphaImage { W = W, H = H, A = new byte[W * H] }; for (int y = 0; y < H; y++) Buffer.BlockCopy(sheet.A, (Y + y) * SheetW + X, a.A, y * W, W); return a;
        }
        /// <summary>The same for RGBA pixels.</summary>
        public byte[] Cut(byte[] rgba)
        {
            if (rgba.Length != 4 * SheetW * SheetH) throw new ArgumentException($"\"{File}\" is not the {SheetW}x{SheetH} picture that the rig was loaded with");
            var o = new byte[4 * W * H]; for (int y = 0; y < H; y++) Buffer.BlockCopy(rgba, 4 * ((Y + y) * SheetW + X), o, 4 * y * W, 4 * W); return o;
        }
    }

    public sealed partial class Rig
    {
        bool cut;                                              // images gives every cell by itself

        AlphaImage Picture(Layer l, Node n, Func<string, AlphaImage> images)
        {
            l.File = l.Image; l.Cell = Woora.Cell.Read(n, l.File); if (l.Cell == null) return n["cell"].Exists || n["grid"].Exists ? null : images(l.File);
            if (cut) { l.Image = l.Cell.Key; return images(l.Image); }
            var a = l.Cell.Cut(images(l.File), n); l.Image = l.Cell.Key; return a;
        }
    }
}
