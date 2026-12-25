// SPDX-License-Identifier: AGPL-3.0-or-later

using System;

namespace GUO.Notatree.Hud
{
    /// <summary>
    /// How big the orbs are and where they stand, in device pixels. They grow with the window, as
    /// Diablo's do, and are never smaller than what the player's own scale of the game asks for.
    /// </summary>
    internal readonly record struct OrbLayout(int Side, int Margin, int Bottom, int TextScale)
    {
        /// <summary>An orb's part of the window's height, and the most it takes of its width.</summary>
        private const float OfHeight = 0.21f, OfWidth = 0.25f;

        /// <summary>In the game's own pixels: an orb's smallest side, and the room around it.</summary>
        private const int LeastSide = 96, Around = 6;

        /// <summary>In the game's own pixels: the line the player types on, which stays free below.</summary>
        private const int ChatLine = 22;

        /// <summary>The side at which the client's bitmap font is drawn at its own size.</summary>
        private const int SideOfPlainText = 96;

        /// <summary>
        /// The layout in a window of <paramref name="width"/> by <paramref name="height"/> device
        /// pixels, with the game drawn <paramref name="scale"/> times its size.
        /// </summary>
        public static OrbLayout For(int width, int height, float scale)
        {
            scale = Math.Max(scale, 0.5f);
            float side = Math.Max(height * OfHeight, LeastSide * scale);
            side = Math.Max(1f, Math.Min(side, width * OfWidth));
            return new OrbLayout(
                (int) MathF.Round(side),
                (int) MathF.Round(Around * scale),
                (int) MathF.Round(ChatLine * scale),
                // The font is a bitmap: a whole number keeps its pixels square.
                Math.Max(1, (int) MathF.Round(side / SideOfPlainText)));
        }

        /// <summary>
        /// How far right of <paramref name="x"/>, in the game's own pixels, words must start so that
        /// the orb in the left corner does not cover them.
        /// </summary>
        public int Clear(int x, float scale) =>
            Math.Max(0, (int) MathF.Ceiling((2 * Margin + Side) / Math.Max(scale, 0.5f)) - x);
    }
}
