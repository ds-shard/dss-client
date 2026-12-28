// SPDX-License-Identifier: AGPL-3.0-or-later

using System;

namespace GUO.Dss.Sight
{
    /// <summary>
    /// One tile as the line of sight meets it, with every height told from the player's feet.
    /// </summary>
    internal struct SightTile
    {
        /// <summary>How high the eyes are above the feet; the server's <c>EYE_HEIGHT</c>.</summary>
        public const int Eyes = 16;

        /// <summary>Heights up to so far below and above the player's feet are told apart.</summary>
        private const int Span = 64;

        /// <summary>Where one would stand on the tile, for all the player can tell.</summary>
        public int Ground;

        /// <summary>The top of what hides the view here, or <see cref="Ground"/> when nothing does.</summary>
        public int Top;

        /// <summary>Two units of height to a bit, from <c>-Span</c> up: where the view is blocked.</summary>
        private ulong _solid;

        /// <summary>A tile of bare land at <paramref name="z"/>, which hides what is under it.</summary>
        public static SightTile Land(int z)
        {
            var tile = new SightTile { Ground = z, Top = z };
            tile.Fill(-Span, z);

            return tile;
        }

        /// <summary>Something that hides the view stands here from <paramref name="z"/> up.</summary>
        public void Block(int z, int height)
        {
            // As the server has it: what is flat hides from just under where it lies.
            if (height == 0)
            {
                z--;
                height = 1;
            }

            Fill(z, z + height);

            // What begins over the head, such as a roof, is no wall that rises from this ground.
            if (z < Eyes)
            {
                Top = Math.Max(Top, z + height);
            }
        }

        /// <summary>One can stand here at <paramref name="z"/>, unless that is a storey up.</summary>
        public void Stand(int z)
        {
            if (z > Ground && z < Eyes)
            {
                Ground = z;
                Top = Math.Max(Top, z);
            }
        }

        /// <summary>Whether a line of sight at height <paramref name="z"/> ends here.</summary>
        public readonly bool Hides(int z)
        {
            int bit = (z + Span) >> 1;

            return bit is >= 0 and < 64 && (_solid >> bit & 1) != 0;
        }

        private void Fill(int from, int to)
        {
            int last = Math.Min(to - 1 + Span, 2 * Span - 1) >> 1;

            for (int bit = Math.Max(from + Span, 0) >> 1; bit <= last; bit++)
            {
                _solid |= 1UL << bit;
            }
        }
    }
}
