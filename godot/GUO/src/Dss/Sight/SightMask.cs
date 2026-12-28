// SPDX-License-Identifier: AGPL-3.0-or-later

using System;

namespace GUO.Dss.Sight
{
    /// <summary>
    /// How dark each part of the world is drawn around a player who sees by where the character
    /// looks. It is a square picture laid over the world with the player in its middle, one texel
    /// for each 22 pixels: across it runs <c>x - y</c> and down it <c>x + y</c>, as on the screen,
    /// so each tile falls on a texel. A tile that lies higher is drawn further up, and is dark
    /// there too.
    ///
    /// It shows what the server lets the player know and decides nothing: whoever is in the dark
    /// was never sent. The lines here run as the server's do but for the rounding.
    /// </summary>
    internal sealed class SightMask
    {
        /// <summary>How far one sees, in tiles; the server's <c>DEFAULT_AOI_RANGE</c>.</summary>
        public const int Range = 36;

        /// <summary>Texels from the middle to the edge. The outermost are always dark.</summary>
        private const int Half = 2 * Range + 2;

        /// <summary>Texels of a side.</summary>
        public const int Side = 2 * Half + 1;

        /// <summary>Pixels of the world to a texel.</summary>
        public const int TexelPixels = 22;

        /// <summary>Pixels a unit of height lifts what is drawn.</summary>
        private const int HeightPixels = 4;

        private const int Row = 2 * Range + 1;

        private readonly SightTile[] _tiles = new SightTile[Row * Row];
        private readonly bool[] _seen = new bool[Row * Row];
        private readonly byte[] _wanted = new byte[Side * Side];
        private byte[] _light = new byte[Side * Side];
        private byte[] _spare = new byte[Side * Side];
        private int _x, _y;
        private bool _placed;

        /// <summary>How light each texel is now, from 0 (not seen) to 255.</summary>
        public ReadOnlySpan<byte> Light => _light;

        /// <summary>Whether the tile so far from the player was seen at the last look.</summary>
        public bool Sees(int dx, int dy) =>
            Math.Abs(dx) <= Range && Math.Abs(dy) <= Range && _seen[At(dx, dy)];

        /// <summary>How light the world is drawn where a tile so far off, at such a height, is.</summary>
        public byte LightAt(int dx, int dy, int z = 0) =>
            _light[(dx + dy - Lift(z) + Half) * Side + dx - dy + Half];

        /// <summary>
        /// Looks around from <paramref name="x"/>, <paramref name="y"/>. <paramref name="tile"/>
        /// gives a tile of the world with its heights from the player's feet. What is light on the
        /// screen stays where it is in the world, and <see cref="Ease"/> brings the rest.
        /// </summary>
        public void Look(int x, int y, int facing, int cone, int near, Func<int, int, SightTile> tile)
        {
            for (int dy = -Range; dy <= Range; dy++)
            for (int dx = -Range; dx <= Range; dx++)
            {
                _tiles[At(dx, dy)] = tile(x + dx, y + dy);
            }

            for (int dy = -Range; dy <= Range; dy++)
            for (int dx = -Range; dx <= Range; dx++)
            {
                _seen[At(dx, dy)] = FieldOfView.Looks(facing, dx, dy, cone, near) && Clear(dx, dy);
            }

            Paint();

            if (_placed)
            {
                Shift(x - _x, y - _y);
            }
            else
            {
                _wanted.CopyTo(_light, 0);
                _placed = true;
            }

            (_x, _y) = (x, y);
        }

        /// <summary>
        /// Brings each texel nearer to what it should be, by at most <paramref name="step"/>.
        /// Returns whether any changed.
        /// </summary>
        public bool Ease(int step)
        {
            bool changed = false;

            for (int i = 0; i < _light.Length; i++)
            {
                int away = _wanted[i] - _light[i];

                if (away != 0)
                {
                    _light[i] = (byte) (_light[i] + Math.Clamp(away, -step, step));
                    changed = true;
                }
            }

            return changed;
        }

        /// <summary>Forgets where the player was, so that the next look is shown at once.</summary>
        public void Forget() => _placed = false;

        /// <summary>Whether nothing hides the tile so far off, from eye to eye.</summary>
        private bool Clear(int dx, int dy)
        {
            int steps = Math.Max(Math.Abs(dx), Math.Abs(dy));
            int rise = _tiles[At(dx, dy)].Ground;

            for (int i = 1; i < steps; i++)
            {
                int z = SightTile.Eyes + Part(rise, i, steps);

                if (_tiles[At(Part(dx, i, steps), Part(dy, i, steps))].Hides(z))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Sets what each texel should be from the tiles that are seen.</summary>
        private void Paint()
        {
            Array.Clear(_wanted);

            for (int down = -Half + 1; down < Half; down++)
            for (int across = -Half + 1; across < Half; across++)
            {
                // The tile drawn here is the one whose height brings it here. Twice is enough to
                // find it on all but a cliff.
                int sum = down;

                for (int again = 0; again < 2; again++)
                {
                    (int gx, int gy) = TileAt(across, sum);
                    sum = down + (Within(gx, gy) ? Lift(_tiles[At(gx, gy)].Ground) : 0);
                }

                (int dx, int dy) = TileAt(across, sum);

                if (Within(dx, dy) && _seen[At(dx, dy)])
                {
                    _wanted[(down + Half) * Side + across + Half] = 255;
                }
            }

            // A wall one sees is light up to its top, though the ground its art covers is not seen.
            for (int dy = -Range; dy <= Range; dy++)
            for (int dx = -Range; dx <= Range; dx++)
            {
                ref SightTile tile = ref _tiles[At(dx, dy)];

                if (!_seen[At(dx, dy)] || tile.Top <= tile.Ground)
                {
                    continue;
                }

                int foot = Math.Min(dx + dy - Lift(tile.Ground), Half - 1);
                int head = Math.Max(dx + dy - Lift(tile.Top) - 1, 1 - Half);

                for (int down = head; down <= foot; down++)
                {
                    int texel = (down + Half) * Side + dx - dy + Half;
                    _wanted[texel - 1] = _wanted[texel] = _wanted[texel + 1] = 255;
                }
            }
        }

        /// <summary>The player walked so many tiles: what is drawn stays over the same ground.</summary>
        private void Shift(int dx, int dy)
        {
            if (dx == 0 && dy == 0)
            {
                return;
            }

            int across = dx - dy, down = dx + dy;
            Array.Clear(_spare);

            for (int row = 0; row < Side; row++)
            for (int column = 0; column < Side; column++)
            {
                int fromRow = row + down, fromColumn = column + across;

                if (fromRow is >= 0 and < Side && fromColumn is >= 0 and < Side)
                {
                    _spare[row * Side + column] = _light[fromRow * Side + fromColumn];
                }
            }

            (_light, _spare) = (_spare, _light);
        }

        private static int At(int dx, int dy) => (dy + Range) * Row + dx + Range;

        private static bool Within(int dx, int dy) => Math.Abs(dx) <= Range && Math.Abs(dy) <= Range;

        /// <summary>The tile whose place is <c>x - y</c> across and <c>x + y</c> down.</summary>
        private static (int X, int Y) TileAt(int across, int down) =>
            ((across + down) >> 1, (down - across) >> 1);

        /// <summary>By how many texels a height moves what is drawn up, rounded.</summary>
        private static int Lift(int z) =>
            (int) Math.Round(z * HeightPixels / (double) TexelPixels, MidpointRounding.AwayFromZero);

        /// <summary><paramref name="whole"/> times <c>i / steps</c>, rounded.</summary>
        private static int Part(int whole, int i, int steps)
        {
            int twice = 2 * whole * i;

            return (twice >= 0 ? twice + steps : twice - steps) / (2 * steps);
        }
    }
}
