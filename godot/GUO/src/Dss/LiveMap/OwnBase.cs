// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using GUO.IO;
using GUO.Dss.Capabilities;
using GUO.Utility.Logging;

namespace GUO.Dss.LiveMap
{
    /// <summary>
    /// The land a client's copy of a shard's maps starts from (dss-client #39, dss RFC-0017 §3).
    /// A shard with land of its own names, for each map, the one tile it is made of before anybody
    /// has been there: the sea round an island, the rock round a floor. The copy is filled with
    /// it, and the maps of the install are not read. The shard then sends the land around the
    /// player, as it does over any copy. The hooks are in <c>Game/UltimaLive.cs</c> and
    /// <c>Network/PacketHandlers.cs</c>.
    /// </summary>
    internal static class OwnBase
    {
        /// <summary><c>0xBF</c> subcommand, server to client.</summary>
        public const ushort Subcommand = 0x4E5D;

        /// <summary>One map in it: its number, the land tile (big-endian) and the height.</summary>
        public const int EntryLength = 4;

        /// <summary>A block of a map file: a header and 8x8 cells of a tile and a height.</summary>
        private const int BlockBytes = 196;

        /// <summary>A block in the index of the statics: where they are, how long, and more.</summary>
        private const int IndexBytes = 12;

        /// <summary>What a map is made of.</summary>
        public readonly record struct Land(ushort Tile, sbyte Z);

        private static Dictionary<int, Land> _maps = new();

        /// <summary>Handles the shard's word, from the hook in <c>PacketHandlers</c>.</summary>
        public static void OnUpdate(ref StackDataReader p)
        {
            if (!CapabilityHandshake.Has(Capability.MapDefs))
            {
                Log.Warn("Ignored the land of the shard's maps: the server never accepted map_defs");

                return;
            }

            if (!TryRead(ref p, out var maps))
            {
                Log.Warn("Ignored a malformed packet with the land of the shard's maps");

                return;
            }

            Take(maps);
        }

        /// <summary>Takes the land of the shard's maps as named, as a rehearsal without a shard does.</summary>
        internal static void Take(Dictionary<int, Land> maps) => _maps = maps;

        /// <summary>Reads the packet; <paramref name="p"/> sits after the subcommand.</summary>
        public static bool TryRead(ref StackDataReader p, out Dictionary<int, Land> maps)
        {
            maps = new Dictionary<int, Land>();

            if (p.Remaining % EntryLength != 0)
            {
                return false;
            }

            while (p.Remaining > 0)
            {
                int map = p.ReadUInt8();
                maps[map] = new Land(p.ReadUInt16BE(), p.ReadInt8());
            }

            return true;
        }

        /// <summary>Whether the shard named the land of <paramref name="map"/>.</summary>
        public static bool Names(int map) => _maps.ContainsKey(map);

        /// <summary>Forgets the shard's word, for a new connection.</summary>
        public static void Reset() => _maps = new();

        /// <summary>
        /// Makes the files of <paramref name="map"/> in <paramref name="folder"/>, unless they are
        /// there already, made of the same land and as large. False when the shard named no land
        /// for it, or the files cannot be written: then the maps of the install do, as before.
        /// </summary>
        public static bool Make(string folder, int map, int blocksWide, int blocksHigh)
        {
            if (!_maps.TryGetValue(map, out Land land) || blocksWide <= 0 || blocksHigh <= 0)
            {
                return false;
            }

            string Of(string name) => Path.Combine(folder, name);
            string cells = Of($"map{map}.mul"), index = Of($"staidx{map}.mul"), statics = Of($"statics{map}.mul");

            // Says what the files were made of. It is written last, so a copy that was cut short,
            // and one that began as the install's, are made anew.
            string made = Of($"map{map}.base");
            string base_ = $"{blocksWide} {blocksHigh} {land.Tile} {land.Z}";
            long blocks = (long) blocksWide * blocksHigh;

            try
            {
                if (File.Exists(made) && File.ReadAllText(made) == base_ && File.Exists(statics)
                    && Length(cells) == blocks * BlockBytes && Length(index) == blocks * IndexBytes)
                {
                    return true;
                }

                File.Delete(made);
                Fill(cells, Block(land), blocks);
                Fill(index, NoStatics(), blocks);
                Fill(statics, [], 0);
                File.WriteAllText(made, base_);
                Log.Info($"Made map {map} of the shard: {blocksWide}x{blocksHigh} blocks of land 0x{land.Tile:X4} at {land.Z}");

                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log.Error($"Could not make map {map} of the shard: {ex.Message}");

                return false;
            }
        }

        private static long Length(string path) => File.Exists(path) ? new FileInfo(path).Length : -1;

        private static byte[] Block(Land land)
        {
            byte[] block = new byte[BlockBytes];

            for (int at = 4; at < BlockBytes; at += 3)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(block.AsSpan(at), land.Tile);
                block[at + 2] = (byte) land.Z;
            }

            return block;
        }

        private static byte[] NoStatics()
        {
            byte[] entry = new byte[IndexBytes];
            entry.AsSpan(0, 4).Fill(0xFF);

            return entry;
        }

        /// <summary>A file of <paramref name="count"/> times <paramref name="piece"/>, whole or not at all.</summary>
        private static void Fill(string path, byte[] piece, long count)
        {
            const int AtOnce = 4096;
            string half = path + ".making";
            byte[] many = new byte[piece.Length * AtOnce];

            for (int i = 0; i < AtOnce; i++)
            {
                piece.CopyTo(many, i * piece.Length);
            }

            try
            {
                using (var file = File.Create(half))
                {
                    for (long left = count; left > 0; left -= AtOnce)
                    {
                        file.Write(many, 0, (int) Math.Min(left, AtOnce) * piece.Length);
                    }
                }

                File.Move(half, path, true);
            }
            finally
            {
                File.Delete(half);
            }
        }
    }
}
