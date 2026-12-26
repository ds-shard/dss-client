// SPDX-License-Identifier: AGPL-3.0-or-later

using System;

namespace GUO.Notatree.Text
{
    /// <summary>
    /// A letter as its font draws it: how much of each pixel is inked, 0 to 255, row by row. Pure, so
    /// <c>tools/notatree_tests</c> checks what is made of it.
    /// </summary>
    /// <param name="Left">From the pen to the first column; <paramref name="Top"/> likewise from the baseline, negative above it.</param>
    internal sealed record Drawing(int Left, int Top, int Width, int Height, byte[] Cover, float Advance)
    {
        public int this[int x, int y] => x >= 0 && y >= 0 && x < Width && y < Height ? Cover[y * Width + x] : 0;

        /// <summary>Leaning to the right, about its baseline.</summary>
        public Drawing Slanted()
        {
            const float Lean = 0.2f;
            int Shift(int y) => (int) MathF.Round(-(Top + y) * Lean);
            int first = Shift(Height - 1), wider = Shift(0) - first;
            var cover = new byte[(Width + wider) * Height];
            for (int y = 0; y < Height; y++)
                Array.Copy(Cover, y * Width, cover, y * (Width + wider) + Shift(y) - first, Width);
            return this with { Left = Left + first, Width = Width + wider, Cover = cover };
        }

        /// <summary>
        /// The picture of it in cells of <paramref name="density"/> pixels a side, the pixels of the
        /// client's art. Its colours are multiplied by how much they cover, as the client's shaders want.
        /// </summary>
        /// <param name="penX">Where the pen and the baseline are, in pixels of the screen.</param>
        /// <param name="ink">Red in the lowest byte, then green and blue.</param>
        /// <param name="rim">How far around the letter the outline goes, in pixels of the screen, or 0.</param>
        public Picture Paint(int density, int penX, int baseline, uint ink, uint outline, float rim)
        {
            int around = Math.Max(0, (int) MathF.Ceiling(rim - 0.5f)); // half a pixel more is the soft end of it
            int left = FloorDiv(penX + Left - around, density), top = FloorDiv(baseline + Top - around, density);
            int width = FloorDiv(penX + Left + Width + around - 1, density) - left + 1;
            int height = FloorDiv(baseline + Top + Height + around - 1, density) - top + 1;
            int offX = left * density - penX - Left, offY = top * density - baseline - Top;

            var pixels = new uint[width * density * height * density];
            for (int y = 0, i = 0; y < height * density; y++)
            for (int x = 0; x < width * density; x++, i++)
            {
                float cover = this[x + offX, y + offY] / 255f, shade = cover;
                for (int dy = -around; dy <= around; dy++)
                for (int dx = -around; dx <= around; dx++)
                {
                    float reach = Math.Clamp(rim + 0.5f - MathF.Sqrt(dx * dx + dy * dy), 0f, 1f);
                    if (reach > 0f)
                        shade = MathF.Max(shade, reach * this[x + offX + dx, y + offY + dy] / 255f);
                }
                pixels[i] = Mix(ink, cover, outline, shade - cover);
            }
            return new Picture(left, top, width, height, pixels);
        }

        private static uint Mix(uint a, float partA, uint b, float partB)
        {
            uint Channel(int shift) => (uint) MathF.Round((a >> shift & 255) * partA + (b >> shift & 255) * partB) << shift;
            return Channel(0) | Channel(8) | Channel(16) | (uint) MathF.Round(255 * (partA + partB)) << 24;
        }

        private static int FloorDiv(int a, int b) => a >= 0 ? a / b : -((b - 1 - a) / b);
    }

    /// <summary>A painted letter: its place and size in pixels of the client's art, its pixels in those of the screen.</summary>
    internal sealed record Picture(int Left, int Top, int Width, int Height, uint[] Pixels);
}
