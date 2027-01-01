// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using GUO.Dss.LiveMap;

namespace GUO.Dss.Ui
{
    /// <summary>
    /// Draws the land of a map in square pieces, one pixel to a tile, so that only what is looked at is drawn and
    /// only what changed is drawn again. Pure: no Godot and no files, so <c>tools/dss_tests</c> checks it.
    /// </summary>
    internal static class LandPicture
    {
        /// <summary>Tiles, and pixels, along a side of a piece.</summary>
        public const int Size = ExploredLand.Side * Block;

        private const int Block = 8;

        /// <summary>
        /// Reads a block of 8x8 tiles, row by row: the colour of each as red, green, blue and alpha from the lowest
        /// byte up, and its height. False where there is no land to show.
        /// </summary>
        public delegate bool Reader(int x, int y, Span<uint> colors, Span<sbyte> heights);

        /// <summary>A piece of the picture, or null where there is no land in it. Slopes are lit from the southwest as on the client's map.</summary>
        public static uint[] Draw(Reader read, int pieceX, int pieceY)
        {
            // One more block to the west and one to the south, for the slopes at the edges.
            const int Blocks = ExploredLand.Side + 1, Wide = Blocks * Block;
            var colors = new uint[Wide * Wide];
            var heights = new sbyte[Wide * Wide];
            Span<uint> color = stackalloc uint[Block * Block];
            Span<sbyte> height = stackalloc sbyte[Block * Block];
            int left = pieceX * ExploredLand.Side - 1, top = pieceY * ExploredLand.Side;
            bool any = false;
            for (int by = 0; by < Blocks; by++)
            {
                for (int bx = 0; bx < Blocks; bx++)
                {
                    if (left + bx < 0 || !read(left + bx, top + by, color, height))
                        continue;
                    any |= bx > 0 && by < Blocks - 1;
                    for (int y = 0; y < Block; y++)
                    {
                        int row = (by * Block + y) * Wide + bx * Block;
                        color.Slice(y * Block, Block).CopyTo(colors.AsSpan(row));
                        height.Slice(y * Block, Block).CopyTo(heights.AsSpan(row));
                    }
                }
            }
            if (!any)
                return null;
            var picture = new uint[Size * Size];
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    int here = y * Wide + x + Block, southwest = here + Wide - 1;
                    uint c = colors[here];
                    picture[y * Size + x] = c == 0 || colors[southwest] == 0 || heights[here] == heights[southwest]
                        ? c
                        : Lit(c, heights[here] < heights[southwest] ? 0.8f : 1.25f);
                }
            }
            return picture;
        }

        private static uint Lit(uint c, float by)
        {
            uint Part(int at) => (uint) Math.Min(255, (int) (((c >> at) & 0xFF) * by)) << at;
            return Part(0) | Part(8) | Part(16) | c & 0xFF_00_00_00;
        }

        /// <summary>
        /// The pieces within <paramref name="reach"/> tiles of a point, on a map so many tiles wide and high, the
        /// nearest first.
        /// </summary>
        public static List<(int X, int Y)> Around(float x, float y, float reach, int wide, int high)
        {
            var found = new List<(int X, int Y)>();
            if (wide <= 0 || high <= 0)
                return found;
            int First(float from) => Math.Max(0, (int) MathF.Floor(from / Size));
            int Last(float to, int tiles) => Math.Min((tiles - 1) / Size, (int) MathF.Floor(to / Size));
            for (int py = First(y - reach); py <= Last(y + reach, high); py++)
                for (int px = First(x - reach); px <= Last(x + reach, wide); px++)
                    found.Add((px, py));
            float Away((int X, int Y) piece)
            {
                float dx = (piece.X + 0.5f) * Size - x, dy = (piece.Y + 0.5f) * Size - y;
                return dx * dx + dy * dy;
            }
            found.Sort((a, b) => Away(a).CompareTo(Away(b)));
            return found;
        }
    }
}
