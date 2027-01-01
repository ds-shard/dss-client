// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using GUO.Assets;
using GUO.Dss.LiveMap;
using GUO.Dss.ShardUi;
using GUO.Game;
using GUO.Game.Data;
using GUO.Game.GameObjects;
using GUO.Utility;
using GUO.Utility.Logging;
using Microsoft.Win32.SafeHandles;

namespace GUO.Dss.Ui
{
    /// <summary>
    /// The land of a map as pieces of a picture (<see cref="LandPicture"/>), drawn in the background: first the
    /// piece in the middle of what is looked at, and again each piece whose land the shard changed
    /// (<see cref="ExploredLand"/>). It holds one map at a time, so what it shows is never another's.
    /// It also reads and writes the marker files shared with the classic <c>WorldMapGump</c>.
    /// </summary>
    internal sealed class MapSurface
    {
        /// <summary>Pieces drawn in one go: as many as fill a large window at twice the size of a tile.</summary>
        private const int AtOnce = 32;

        private static readonly string MapFilesPath = Path.Combine(CUOEnviroment.ExecutablePath, "Data", "Client");
        private static readonly string UserMarkersFilePath = Path.Combine(MapFilesPath, "userMarkers.usr");

        private sealed class Piece
        {
            public ImageTexture Texture;
            public int Stamp = -1;
        }

        private readonly record struct Order(int X, int Y, int Stamp, IndexMap[] Blocks);

        private readonly record struct Drawn(int Turn, int X, int Y, int Stamp, uint[] Picture);

        private readonly Dictionary<(int X, int Y), Piece> _pieces = new();
        private readonly ConcurrentQueue<Drawn> _drawn = new();
        private MapLoader _maps;
        private volatile int _turn;
        private Task _work = Task.CompletedTask;

        /// <summary>Which map the pieces are of, or -1.</summary>
        public int Map { get; private set; } = -1;

        /// <summary>Whether there are pieces still to come of what was last looked at.</summary>
        public bool IsLoading { get; private set; }

        /// <summary>The pieces there are, by the tile of their upper left corner. Each is <see cref="LandPicture.Size"/> tiles wide and high.</summary>
        public IEnumerable<(Vector2 At, Texture2D Texture)> Pieces =>
            _pieces.Where(p => p.Value.Texture != null)
                .Select(p => (new Vector2(p.Key.X, p.Key.Y) * LandPicture.Size, (Texture2D) p.Value.Texture));

        /// <summary>
        /// Says what is looked at: all within <paramref name="reach"/> tiles of a point of a map. Draws what is missing
        /// or has changed there, and takes in what is done. True when there is something new to show.
        /// </summary>
        public bool Look(World world, int map, float x, float y, float reach)
        {
            MapLoader maps = Client.Game?.UO?.FileManager?.Maps;
            if (world is not { InGame: true } || maps == null || map < 0 || map >= MapLoader.MAPS_COUNT)
                return false;
            bool turned = map != Map || maps != _maps;
            if (turned)
            {
                Clear();
                Map = map;
                _maps = maps;
                maps.LoadMap(map, world.ClientFeatures.Flags.HasFlag(CharacterListFlags.CLF_UNLOCK_FELUCCA_AREAS));
            }
            bool news = Poll() || turned;
            int wide = maps.MapBlocksSize[map, 0], high = maps.MapBlocksSize[map, 1];
            IndexMap[] blocks = maps.BlockData[map];
            string land = maps.GetMapFile(map)?.FilePath, statics = maps.GetStaticFile(map)?.FilePath;
            if (blocks == null || land == null || statics == null)
            {
                IsLoading = false;
                return news;
            }
            List<(int X, int Y)> wanted = LandPicture.Around(x, y, reach, wide * 8, high * 8)
                .Where(at => !_pieces.TryGetValue(at, out Piece piece) || piece.Stamp != ExploredLand.Here.Stamp(map, at.X, at.Y))
                .ToList();
            IsLoading = wanted.Count > 0;
            if (IsLoading && _work.IsCompleted)
            {
                int turn = _turn;
                List<Order> orders = wanted.Take(AtOnce)
                    .Select(at => new Order(at.X, at.Y, ExploredLand.Here.Stamp(map, at.X, at.Y), Copy(blocks, map, at, wide, high)))
                    .ToList();
                _work = Task.Run(() => Draw(world, turn, orders, land, statics));
            }
            return news;
        }

        /// <summary>Takes in the pieces that were drawn since. True when there was one.</summary>
        public bool Poll()
        {
            bool news = false;
            while (_drawn.TryDequeue(out Drawn done))
            {
                if (done.Turn != _turn)
                    continue;
                Put(done.X, done.Y, done.Stamp, done.Picture);
                news = true;
            }
            return news;
        }

        private void Put(int x, int y, int stamp, uint[] picture)
        {
            if (!_pieces.TryGetValue((x, y), out Piece piece))
                _pieces[(x, y)] = piece = new Piece();
            piece.Stamp = stamp;
            if (picture == null)
            {
                piece.Texture = null;
                return;
            }
            using Image image = Image.CreateFromData(LandPicture.Size, LandPicture.Size, false, Image.Format.Rgba8,
                MemoryMarshal.AsBytes<uint>(picture).ToArray());
            if (piece.Texture == null)
                piece.Texture = ImageTexture.CreateFromImage(image);
            else
                piece.Texture.Update(image);
        }

        private void Clear()
        {
            _turn++;
            _pieces.Clear();
        }

        /// <summary>
        /// Where the land of a piece is in the files, with the blocks to its west and south, as it is now: the shard
        /// may change it while the piece is drawn. What the player has not seen of a floor is left out.
        /// </summary>
        private static IndexMap[] Copy(IndexMap[] blocks, int map, (int X, int Y) piece, int wide, int high)
        {
            const int Across = ExploredLand.Side + 1;
            var copy = new IndexMap[Across * Across];
            for (int i = 0; i < copy.Length; i++)
            {
                int x = piece.X * ExploredLand.Side - 1 + i % Across, y = piece.Y * ExploredLand.Side + i / Across;
                int block = x * high + y;
                copy[i] = x >= 0 && x < wide && y < high && block < blocks.Length && ExploredLand.Here.Knows(map, x, y)
                    ? blocks[block]
                    : IndexMap.Invalid;
            }
            return copy;
        }

        private void Draw(World world, int turn, List<Order> orders, string land, string statics)
        {
            try
            {
                using SafeFileHandle cells = File.OpenHandle(land, FileMode.Open, System.IO.FileAccess.Read, FileShare.ReadWrite);
                using SafeFileHandle things = File.OpenHandle(statics, FileMode.Open, System.IO.FileAccess.Read, FileShare.ReadWrite);
                foreach (Order order in orders)
                {
                    if (turn != _turn)
                        return;
                    uint[] picture = LandPicture.Draw((x, y, colors, heights) => Read(world, cells, things,
                        order.Blocks[(y - order.Y * ExploredLand.Side) * (ExploredLand.Side + 1) + x - order.X * ExploredLand.Side + 1],
                        colors, heights), order.X, order.Y);
                    _drawn.Enqueue(new Drawn(turn, order.X, order.Y, order.Stamp, picture));
                }
            }
            catch (Exception e)
            {
                Log.Warn($"map: could not draw the land of '{land}': {e.Message}");
                // Not tried again until it changes, or the map would try for ever.
                foreach (Order order in orders)
                    _drawn.Enqueue(new Drawn(turn, order.X, order.Y, order.Stamp, null));
            }
        }

        /// <summary>A block as the classic map shows it: the radar's colour of whatever is on top on each tile.</summary>
        private static bool Read(World world, SafeFileHandle land, SafeFileHandle statics, in IndexMap block, Span<uint> colors, Span<sbyte> heights)
        {
            if (!block.IsValid())
                return false;
            MapBlock cells = default;
            if (RandomAccess.Read(land, MemoryMarshal.AsBytes(new Span<MapBlock>(ref cells)), (long) block.MapAddress) < Marshal.SizeOf<MapBlock>())
                return false;
            HuesLoader hues = Client.Game.UO.FileManager.Hues;
            static uint Solid(ushort color) => HuesHelper.Color16To32((ushort) (0x8000 | color)) | 0xFF_00_00_00;
            for (int i = 0; i < colors.Length; i++)
            {
                colors[i] = Solid(hues.GetRadarColorData(cells.Cells[i].TileID & 0x3FFF));
                heights[i] = cells.Cells[i].Z;
            }
            if (block.StaticCount == 0)
                return true;
            var things = new StaticsBlock[block.StaticCount];
            int there = RandomAccess.Read(statics, MemoryMarshal.AsBytes(things.AsSpan()), (long) block.StaticAddress) / Marshal.SizeOf<StaticsBlock>();
            foreach (ref StaticsBlock thing in things.AsSpan(0, there))
            {
                if (thing.Color is 0 or 0xFFFF || thing.X >= 8 || thing.Y >= 8 || !GameObject.CanBeDrawn(world, thing.Color))
                    continue;
                int at = thing.Y * 8 + thing.X;
                if (thing.Z < heights[at])
                    continue;
                colors[at] = Solid(thing.Hue != 0 ? hues.GetColor16(16384, thing.Hue) : hues.GetRadarColorData(thing.Color + 0x4000));
                heights[at] = thing.Z;
            }
            return true;
        }

        // --- made-up land for tools/dss_ui cards --------------------------------------------------------

        /// <summary>Draws made-up land at once, in place of a map's: <paramref name="blocks"/> blocks wide and high.</summary>
        public void Stage(int map, LandPicture.Reader land, int blocks)
        {
            if (map != Map)
                Clear();
            Map = map;
            int across = (blocks + ExploredLand.Side - 1) / ExploredLand.Side;
            for (int y = 0; y < across; y++)
                for (int x = 0; x < across; x++)
                    if (!_pieces.TryGetValue((x, y), out Piece piece) || piece.Stamp != ExploredLand.Here.Stamp(map, x, y))
                        Put(x, y, ExploredLand.Here.Stamp(map, x, y), LandPicture.Draw(Known, x, y));
            bool Known(int x, int y, Span<uint> colors, Span<sbyte> heights) =>
                ExploredLand.Here.Knows(map, x, y) && land(x, y, colors, heights);
        }

        /// <summary>A small island of 64 blocks a side, always the same one.</summary>
        public static bool Island(int blockX, int blockY, Span<uint> colors, Span<sbyte> heights)
        {
            if (blockX >= 64 || blockY >= 64)
                return false;
            heights.Clear();
            for (int i = 0; i < colors.Length; i++)
            {
                int x = blockX * 8 + i % 8, y = blockY * 8 + i / 8;
                float nx = (x - 256f) / 190f;
                float ny = (y - 256f) / 190f;
                float dist = MathF.Sqrt(nx * nx + ny * ny);
                float ridge = 0.24f * MathF.Sin(x * 0.032f + y * 0.015f)
                    + 0.16f * MathF.Cos(x * 0.021f - y * 0.041f)
                    + 0.08f * MathF.Sin((x + y) * 0.065f);
                float elevation = 1.05f - dist + ridge;

                // A winding river and two stone roads crossing near the center.
                float riverDist = MathF.Abs((x - 256f) - MathF.Sin(y * 0.028f) * 34f - (y - 256f) * 0.35f);
                float roadEW = MathF.Abs((y - 258f) - MathF.Sin(x * 0.03f) * 14f);
                float roadNS = MathF.Abs((x - 262f) - MathF.Cos(y * 0.025f) * 12f);

                byte r, g, b;
                if (elevation < 0.02f)
                {
                    float depth = Math.Clamp(-elevation * 2.2f, 0f, 1f);
                    r = (byte) (30 - depth * 12);
                    g = (byte) (64 - depth * 22);
                    b = (byte) (102 - depth * 26);
                }
                else if (elevation < 0.08f)
                {
                    r = 186; g = 166; b = 122; // sandy coast
                }
                else if (riverDist < 5.5f && elevation < 0.72f)
                {
                    r = 46; g = 92; b = 132; // river
                }
                else if ((roadEW < 3.2f || roadNS < 3.2f) && elevation < 0.78f)
                {
                    r = 158; g = 138; b = 104; // stone road
                }
                else if (elevation > 0.82f)
                {
                    r = 126; g = 118; b = 108; // mountain ridge
                }
                else if (elevation > 0.52f && (MathF.Sin(x * 0.09f + MathF.Cos(y * 0.07f) * 1.4f) + MathF.Cos(y * 0.08f - MathF.Sin(x * 0.06f) * 1.2f)) > 0.35f)
                {
                    r = 56; g = 92; b = 52; // forest
                }
                else
                {
                    r = 96; g = 126; b = 70; // plains
                }

                // Light slope shading from northwest to southeast.
                float shade = 1f + MathF.Cos(x * 0.045f + y * 0.045f) * 0.08f;
                colors[i] = Part(r) | Part(g) << 8 | Part(b) << 16 | 0xFF_00_00_00;
                uint Part(byte c) => (uint) Math.Clamp((int) (c * shade), 0, 255);
            }
            return true;
        }

        // --- marker files (shared with classic WorldMapGump) --------------------------------------------

        public static (List<MapMarker> User, List<MapMarker> Packs) LoadMarkers()
        {
            var user = new List<MapMarker>();
            var packs = new List<MapMarker>();
            if (!Directory.Exists(MapFilesPath))
                return (user, packs);

            try
            {
                if (File.Exists(UserMarkersFilePath))
                    user.AddRange(MapModel.ParseCsvMarkers(File.ReadAllText(UserMarkersFilePath), "Pessoal", editable: true));
            }
            catch (IOException e)
            {
                Log.Warn($"map: cannot read {UserMarkersFilePath}: {e.Message}");
            }

            IEnumerable<string> files = Directory.GetFiles(MapFilesPath, "*.map")
                .Concat(Directory.GetFiles(MapFilesPath, "*.csv"))
                .Concat(Directory.GetFiles(MapFilesPath, "*.xml"))
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase);

            foreach (string path in files)
            {
                try
                {
                    string name = Path.GetFileNameWithoutExtension(path);
                    string content = File.ReadAllText(path);
                    string ext = Path.GetExtension(path).ToLowerInvariant();
                    List<MapMarker> parsed = ext switch
                    {
                        ".map" => MapModel.ParseUoamMarkers(content, name),
                        ".xml" => MapModel.ParseXmlMarkers(content, name),
                        _ => MapModel.ParseCsvMarkers(content, name, editable: false),
                    };
                    packs.AddRange(parsed);
                }
                catch (IOException e)
                {
                    Log.Warn($"map: cannot read markers '{path}': {e.Message}");
                }
            }

            return (user, packs);
        }

        public static void SaveUserMarkers(IReadOnlyList<MapMarker> markers)
        {
            if (ShardPane.Staged != null)
                return;
            try
            {
                Directory.CreateDirectory(MapFilesPath);
                var lines = new StringBuilder();
                foreach (MapMarker marker in markers)
                    if (marker.Editable)
                        lines.AppendLine(MapModel.FormatUserMarkerLine(marker));
                File.WriteAllText(UserMarkersFilePath, lines.ToString());
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Log.Warn($"map: cannot save {UserMarkersFilePath}: {e.Message}");
            }
        }
    }
}
