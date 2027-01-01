// SPDX-License-Identifier: AGPL-3.0-or-later

using GUO.Dss.LiveMap;
using GUO.Dss.Ui;

namespace DssTests.Ui;

/// <summary>The land on the map: what is shown of it, which piece is drawn again, and how one is drawn.</summary>
internal static class LandTests
{
    public static void Run(Action<bool, string> check)
    {
        const int City = 0, First = 1, Second = 2, Elsewhere = 5;
        var land = new ExploredLand(map => map <= Second);

        // The city, and the maps of a shard that names no land, are shown whole.
        check(land.Any(City) && land.Knows(City, 400, 3) && land.Any(Elsewhere) && land.Knows(Elsewhere, 1, 1),
            "what is no floor is shown whole");
        check(!land.Any(First) && !land.Knows(First, 234, 20), "a floor nobody went down to shows nothing");

        // A block that changes has its piece drawn again, and no other.
        int before = land.Stamp(City, 1, 1), far = land.Stamp(City, 3, 3);
        land.Changed(City, 40, 40);
        check(land.Stamp(City, 1, 1) != before && land.Stamp(City, 3, 3) == far && land.Stamp(First, 1, 1) == 0,
            "land that came draws its own piece again, and no other");
        // The slopes of the tiles to the north and northeast are lit by the height of this block.
        int north = land.Stamp(City, 1, 0), northeast = land.Stamp(City, 2, 0), west = land.Stamp(City, 0, 1);
        land.Changed(City, 63, 32);
        check(land.Stamp(City, 1, 0) != north && land.Stamp(City, 2, 0) != northeast && land.Stamp(City, 0, 1) == west,
            "land at an edge draws the pieces it lights too");

        // A floor shows what the shard asked about, and grows as the player walks.
        land.Asked(City, 200, 200);
        land.Asked(First, 234, 20);
        check(land.Any(First) && land.Knows(First, 232, 18) && land.Knows(First, 236, 22) && !land.Knows(First, 237, 20),
            "a floor shows the blocks the shard asked about");
        int drawn = land.Stamp(First, 7, 0);
        land.Asked(First, 239, 20);
        check(land.Knows(First, 241, 20) && land.Knows(First, 232, 18) && land.Stamp(First, 7, 0) != drawn,
            "walking on adds to the floor and draws it again");
        land.Asked(First, 1, 1);
        check(land.Knows(First, 0, 0) && !land.Knows(First, -1, 0), "nothing lies past the edge of a map");

        // The same question again: the floor was dug anew under the player.
        drawn = land.Stamp(First, 0, 0);
        land.Asked(First, 234, 20);
        check(land.Knows(First, 234, 20) && !land.Knows(First, 239, 20) && !land.Knows(First, 0, 0) && land.Stamp(First, 0, 0) != drawn,
            "nothing is left of a floor that was dug anew");

        // Down to the next, and back to the square: the cycle is over, and the floors with it.
        land.Asked(Second, 50, 50);
        check(land.Knows(First, 234, 20) && land.Knows(Second, 50, 50), "the floor above can still be looked at from the one below");
        land.Asked(City, 200, 200);
        check(!land.Any(First) && !land.Any(Second) && land.Any(City), "back in the city there is nothing left of the floors");
        land.Asked(First, 300, 20);
        check(!land.Knows(First, 234, 20) && land.Knows(First, 300, 20), "the next time down starts a new map");
        drawn = land.Stamp(City, 9, 9);
        land.Reset();
        check(!land.Any(First) && land.Stamp(City, 9, 9) != drawn, "another connection starts afresh");

        // One piece: 32 blocks a side, flat but for one raised tile.
        const uint Grass = 0xFF_40_80_40;
        int raised = 9;
        bool Flat(int x, int y, Span<uint> colors, Span<sbyte> heights)
        {
            if (x >= 40)
                return false;
            colors.Fill(Grass);
            heights.Clear();
            if (x == 1 && y == 1)
                heights[0] = (sbyte) raised;
            return true;
        }
        uint[] picture = LandPicture.Draw(Flat, 0, 0);
        uint At(int x, int y) => picture[y * LandPicture.Size + x];
        check(picture.Length == 256 * 256 && At(0, 0) == Grass && At(100, 100) == Grass, "flat land is its own colour");
        check(At(8, 8) == 0xFF_50_A0_50 && At(9, 7) == 0xFF_33_66_33, "a raised tile is lit, and throws its shadow to the northeast");
        raised = 0;
        check(LandPicture.Draw(Flat, 0, 0).All(c => c == Grass), "drawn again it is flat");
        picture = LandPicture.Draw(Flat, 1, 0);
        check(At(0, 0) == Grass && At(63, 9) == Grass && At(64, 9) == 0, "where there is no land there is nothing drawn");
        check(LandPicture.Draw(Flat, 2, 0) == null, "and a piece with none is no picture");

        // Slopes are the same over the edge of a piece as inside it.
        bool Steps(int x, int y, Span<uint> colors, Span<sbyte> heights)
        {
            colors.Fill(Grass);
            heights.Fill((sbyte) ((x * 7 + y * 3) % 20));
            return true;
        }
        uint[] left = LandPicture.Draw(Steps, 0, 0), right = LandPicture.Draw(Steps, 1, 0);
        uint Should(int x, int y)
        {
            int Height(int tx, int ty) => (tx / 8 * 7 + ty / 8 * 3) % 20;
            int here = Height(x, y), southwest = x == 0 ? here : Height(x - 1, y + 1);
            return here == southwest ? Grass : here < southwest ? 0xFF_33_66_33 : 0xFF_50_A0_50;
        }
        check(Enumerable.Range(0, 256).All(y => left[y * 256 + 255] == Should(255, y) && right[y * 256] == Should(256, y))
            && Enumerable.Range(0, 256).All(x => left[255 * 256 + x] == Should(x, 255)),
            "no seam shows where two pieces meet");

        // Which pieces are in sight, the nearest first, and none past the edge.
        List<(int X, int Y)> around = LandPicture.Around(300, 300, 200, 7168, 4096);
        check(around[0] == (1, 1) && around.Count == 4 && around.Contains((0, 0)), "the piece in the middle is drawn first");
        check(LandPicture.Around(0, 0, 5000, 300, 200).SequenceEqual(new[] { (0, 0), (1, 0) }), "a map has no pieces past its edge");
        check(LandPicture.Around(0, 0, 10, 0, 0).Count == 0, "and one with no size has none");
    }
}
