// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;

namespace GUO.Dss.LiveMap
{
    /// <summary>
    /// What a picture of the map must know of the land the shard sends (dss-client #188): which pieces of the
    /// picture are of land that has changed since they were drawn, and where the player has been on a floor of
    /// the Labyrinth. A shard that names the land of its maps (<see cref="OwnBase"/>) digs each floor anew every
    /// cycle, and the client's copy still holds the old one, so of a floor only what the shard has asked about
    /// since the player came to it is land to be shown: it puts right all it asks about. The hooks are in
    /// <c>Game/UltimaLive.cs</c>. No engine and no world in it; all of it runs on the main thread.
    /// </summary>
    internal sealed class ExploredLand
    {
        /// <summary>Blocks of 8x8 tiles along a side of a piece of the picture.</summary>
        public const int Side = 32;

        /// <summary>Blocks to each side of the one a question names that it asks about too.</summary>
        private const int Reach = 2;

        /// <summary>The map the city stands on. Every cycle ends there, and it is not dug anew.</summary>
        private const int City = 0;

        public static readonly ExploredLand Here = new(OwnBase.Names);

        private sealed class Map
        {
            public readonly HashSet<(int X, int Y)> Asked = new();
            public readonly HashSet<(int X, int Y)> Known = new();
            public readonly Dictionary<(int X, int Y), int> Pieces = new();
            public int All;
        }

        private readonly Func<int, bool> _own;
        private readonly Dictionary<int, Map> _maps = new();
        private int _at = -1;
        private int _news;

        /// <param name="own">Whether the shard named the land of a map.</param>
        public ExploredLand(Func<int, bool> own) => _own = own;

        /// <summary>Whether a map is a floor, which is shown only where the player has been.</summary>
        public bool IsFloor(int map) => map != City && _own(map);

        /// <summary>Whether there is anything of a map to show.</summary>
        public bool Any(int map) => !IsFloor(map) || _maps.TryGetValue(map, out Map known) && known.Known.Count > 0;

        /// <summary>Whether a block is to be shown.</summary>
        public bool Knows(int map, int x, int y) => !IsFloor(map) || _maps.TryGetValue(map, out Map known) && known.Known.Contains((x, y));

        /// <summary>A number that is another one when a piece of a map's picture is to be drawn again.</summary>
        public int Stamp(int map, int pieceX, int pieceY) =>
            _maps.TryGetValue(map, out Map it) ? Math.Max(it.All, it.Pieces.GetValueOrDefault((pieceX, pieceY))) : 0;

        /// <summary>
        /// The shard asks what the client has around a block. It asks about each place once while the player
        /// stays on a map, so the same question again means that the map was dug anew under them.
        /// </summary>
        public void Asked(int map, int x, int y)
        {
            bool came = _at != map;
            _at = map;
            if (came && map == City)
                foreach (int floor in new List<int>(_maps.Keys))
                    if (IsFloor(floor))
                        Forget(floor);
            if (!IsFloor(map))
                return;
            if (came || Of(map).Asked.Contains((x, y)))
                Forget(map);
            Map it = Of(map);
            it.Asked.Add((x, y));
            for (int by = y - Reach; by <= y + Reach; by++)
                for (int bx = x - Reach; bx <= x + Reach; bx++)
                    if (bx >= 0 && by >= 0 && it.Known.Add((bx, by)))
                        Changed(map, bx, by);
        }

        /// <summary>A block is not what it was. The shadow of the land to its north and northeast falls by its heights.</summary>
        public void Changed(int map, int x, int y)
        {
            Map it = Of(map);
            _news++;
            it.Pieces[(x / Side, y / Side)] = _news;
            if (y > 0)
            {
                it.Pieces[(x / Side, (y - 1) / Side)] = _news;
                it.Pieces[((x + 1) / Side, (y - 1) / Side)] = _news;
            }
        }

        /// <summary>Nothing is known of any shard's land any more, for a new connection.</summary>
        public void Reset()
        {
            _at = -1;
            foreach (int map in new List<int>(_maps.Keys))
                Forget(map);
        }

        private void Forget(int map)
        {
            Map it = Of(map);
            it.Asked.Clear();
            it.Known.Clear();
            it.Pieces.Clear();
            it.All = ++_news;
        }

        private Map Of(int map) => _maps.TryGetValue(map, out Map it) ? it : _maps[map] = new Map();
    }
}
