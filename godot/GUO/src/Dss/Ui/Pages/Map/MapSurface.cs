// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using GUO.Assets;
using GUO.Configuration;
using GUO.Dss.LiveMap;
using GUO.Dss.ShardUi;
using GUO.Game;
using GUO.Game.Data;
using GUO.Game.GameObjects;
using GUO.IO;
using GUO.Utility;
using GUO.Utility.Logging;

namespace GUO.Dss.Ui
{
    /// <summary>
    /// Renders and caches the world map image on top of <see cref="MapPicture"/>, and reads/writes
    /// the marker files shared with classic <c>WorldMapGump</c>.
    /// </summary>
    internal sealed class MapSurface
    {
        /// <summary>Border pixels around the rendered map image, matching classic <c>WorldMapGump</c>.</summary>
        public const int PixelOffset = 1;

        private const int BorderPixels = PixelOffset * 2;

        private static readonly string MapFilesPath = Path.Combine(CUOEnviroment.ExecutablePath, "Data", "Client");
        private static readonly string MapsCachePath = Path.Combine(MapFilesPath, "MapsCache");
        private static readonly string UserMarkersFilePath = Path.Combine(MapFilesPath, "userMarkers.usr");

        private readonly object _gate = new();
        private PendingImage _pending;
        private int _loadedMap = -1;
        private int _requestedMap = -1;
        private int _generation;
        private bool _loading;

        private ImageTexture _worldTexture;
        private ImageTexture _sampleTexture;

        private sealed record PendingImage(int Generation, int MapId, int Width, int Height, byte[] Rgba);

        public ImageTexture Texture => _worldTexture;
        public int LoadedMap => _loadedMap;
        public bool IsLoading
        {
            get
            {
                lock (_gate)
                    return _loading;
            }
        }

        /// <summary>Uploads a completed background render to a Godot texture on the main thread.</summary>
        public bool Poll()
        {
            PendingImage ready;
            lock (_gate)
            {
                ready = _pending;
                _pending = null;
                if (ready == null || ready.Generation != _generation)
                    return false;
                _loading = false;
            }
            using Image image = Image.CreateFromData(ready.Width, ready.Height, false, Image.Format.Rgba8, ready.Rgba);
            _worldTexture = ImageTexture.CreateFromImage(image);
            _loadedMap = ready.MapId;
            return true;
        }

        /// <summary>Starts loading or rendering <paramref name="mapIndex"/> when not already current.</summary>
        public void Ensure(World world, int mapIndex, bool force = false)
        {
            if (world is not { InGame: true })
                return;
            MapLoader maps = Client.Game?.UO?.FileManager?.Maps;
            if (maps == null || mapIndex < 0 || mapIndex >= MapLoader.MAPS_COUNT)
                return;
            lock (_gate)
            {
                if (!force && (_loadedMap == mapIndex || (_loading && _requestedMap == mapIndex)))
                    return;
            }

            maps.LoadMap(mapIndex, world.ClientFeatures.Flags.HasFlag(CharacterListFlags.CLF_UNLOCK_FELUCCA_AREAS));
            var snapshot = new Game.Map.Map(world, mapIndex);
            int realWidth = maps.MapsDefaultSize[mapIndex, 0];
            int realHeight = maps.MapsDefaultSize[mapIndex, 1];
            int fixedWidth = maps.MapBlocksSize[mapIndex, 0];
            int fixedHeight = maps.MapBlocksSize[mapIndex, 1];
            FileReader mapFile = maps.GetMapFile(mapIndex);
            FileReader staticFile = maps.GetStaticFile(mapIndex);
            if (mapFile == null || staticFile == null || realWidth <= 0 || realHeight <= 0)
                return;

            string mapPath = mapFile.FilePath;
            string staticPath = staticFile.FilePath;
            int generation;
            lock (_gate)
            {
                generation = ++_generation;
                _requestedMap = mapIndex;
                _loading = true;
                _pending = null;
                if (force)
                    _loadedMap = -1;
            }

            Task.Run(() => BuildOrLoad(generation, world, snapshot, mapIndex, mapPath, staticPath, realWidth, realHeight, fixedWidth, fixedHeight, force));
        }

        private void BuildOrLoad(
            int generation,
            World world,
            Game.Map.Map map,
            int mapIndex,
            string mapPath,
            string staticPath,
            int realWidth,
            int realHeight,
            int fixedWidth,
            int fixedHeight,
            bool force)
        {
            try
            {
                string cacheFile = CachePathFor(mapIndex, mapPath, staticPath);
                if (!force && cacheFile != null && File.Exists(cacheFile))
                {
                    using var cached = new Image();
                    if (cached.LoadPngFromBuffer(File.ReadAllBytes(cacheFile)) == Error.Ok)
                    {
                        if (cached.GetFormat() != Image.Format.Rgba8)
                            cached.Convert(Image.Format.Rgba8);
                        Publish(new PendingImage(generation, mapIndex, cached.GetWidth(), cached.GetHeight(), cached.GetData()));
                        return;
                    }
                }

                (int width, int height, byte[] rgba) = RenderMapPixels(world, map, realWidth, realHeight, fixedWidth, fixedHeight);
                if (!IsCurrent(generation))
                    return;

                // Show the freshly rendered map immediately before encoding and writing the PNG cache.
                Publish(new PendingImage(generation, mapIndex, width, height, rgba));

                if (cacheFile != null)
                {
                    using Image toSave = Image.CreateFromData(width, height, false, Image.Format.Rgba8, rgba);
                    try
                    {
                        MapPicture.Keep(cacheFile, mapIndex, path => toSave.SavePng(path) == Error.Ok);
                    }
                    catch (Exception e)
                    {
                        Log.Warn($"map: cannot save cache '{cacheFile}': {e.Message}");
                    }
                }
            }
            catch (Exception e)
            {
                Log.Warn($"map: failed to load map {mapIndex}: {e.Message}");
                lock (_gate)
                {
                    if (generation == _generation)
                        _loading = false;
                }
            }
        }

        private bool IsCurrent(int generation)
        {
            lock (_gate)
                return generation == _generation;
        }

        private void Publish(PendingImage image)
        {
            lock (_gate)
            {
                if (image.Generation == _generation)
                    _pending = image;
            }
        }

        /// <summary>Matches the MD5 cache file naming used by <c>WorldMapGump</c> and <see cref="MapPicture"/>.</summary>
        private static string CachePathFor(int mapIndex, string mapPath, string staticPath)
        {
            try
            {
                using FileStream mapStream = File.Open(mapPath, FileMode.Open, System.IO.FileAccess.Read, FileShare.ReadWrite);
                using FileStream staticStream = File.Open(staticPath, FileMode.Open, System.IO.FileAccess.Read, FileShare.ReadWrite);
                string combined = MapPicture.Sum(mapStream) + MapPicture.Sum(staticStream);
                string hash = Convert.ToHexString(MD5.HashData(MemoryMarshal.AsBytes<char>(combined))).ToLowerInvariant();
                return Path.Combine(MapsCachePath, $"map{mapIndex}_{hash}.png");
            }
            catch (IOException)
            {
                return null;
            }
        }

        private static unsafe (int Width, int Height, byte[] Rgba) RenderMapPixels(
            World world,
            Game.Map.Map map,
            int realWidth,
            int realHeight,
            int fixedWidth,
            int fixedHeight)
        {
            int imgWidth = realWidth + BorderPixels;
            int imgHeight = realHeight + BorderPixels;
            var imgBuffer = new uint[imgWidth * imgHeight];
            var allZ = new sbyte[imgWidth * imgHeight];
            var staticBlocks = new StaticsBlock[32];
            HuesLoader huesLoader = Client.Game.UO.FileManager.Hues;

            UOFile fileMap = null;
            UOFile fileStatics = null;
            try
            {
                for (int bx = 0; bx < fixedWidth; ++bx)
                {
                    int mapX = bx << 3;
                    for (int by = 0; by < fixedHeight; ++by)
                    {
                        ref IndexMap indexMap = ref map.GetIndex(bx, by);
                        if (!indexMap.IsValid())
                            continue;

                        fileMap ??= new UOFile(indexMap.MapFile.FilePath);
                        fileMap.Seek((long) indexMap.MapAddress, SeekOrigin.Begin);
                        var cells = fileMap.Read<MapBlock>().Cells;
                        int mapY = by << 3;

                        for (int y = 0; y < 8; ++y)
                        {
                            int row = (mapY + y + PixelOffset) * imgWidth + mapX + PixelOffset;
                            int pos = y << 3;
                            for (int x = 0; x < 8; ++x, ++pos, ++row)
                            {
                                ushort color = (ushort) (0x8000 | huesLoader.GetRadarColorData(cells[pos].TileID & 0x3FFF));
                                imgBuffer[row] = HuesHelper.Color16To32(color) | 0xFF_00_00_00;
                                allZ[row] = cells[pos].Z;
                            }
                        }

                        if (indexMap.StaticCount == 0)
                            continue;

                        fileStatics ??= new UOFile(indexMap.StaticFile.FilePath);
                        fileStatics.Seek((long) indexMap.StaticAddress, SeekOrigin.Begin);
                        if (staticBlocks.Length < indexMap.StaticCount)
                            staticBlocks = new StaticsBlock[indexMap.StaticCount];
                        Span<StaticsBlock> staticsSpan = staticBlocks.AsSpan(0, (int) indexMap.StaticCount);
                        fileStatics.Read(MemoryMarshal.AsBytes(staticsSpan));

                        foreach (ref StaticsBlock sb in staticsSpan)
                        {
                            if (sb.Color == 0 || sb.Color == 0xFFFF || sb.X >= 8 || sb.Y >= 8 || !GameObject.CanBeDrawn(world, sb.Color))
                                continue;
                            int cell = (mapY + sb.Y + PixelOffset) * imgWidth + mapX + sb.X + PixelOffset;
                            if ((uint) cell >= (uint) imgBuffer.Length)
                                continue;
                            if (sb.Z >= allZ[cell])
                            {
                                ushort color = (ushort) (0x8000 | (sb.Hue != 0
                                    ? huesLoader.GetColor16(16384, sb.Hue)
                                    : huesLoader.GetRadarColorData(sb.Color + 0x4000)));
                                imgBuffer[cell] = HuesHelper.Color16To32(color) | 0xFF_00_00_00;
                                allZ[cell] = sb.Z;
                            }
                        }
                    }
                }
            }
            finally
            {
                fileMap?.Dispose();
                fileStatics?.Dispose();
            }

            // Elevation shading matching classic WorldMapGump so ridges and coastlines read cleanly.
            const float ShadeDown = 0.8f, ShadeUp = 1.25f;
            for (int y = 1; y < realHeight - 1; ++y)
            {
                int current = (y + PixelOffset) * imgWidth + PixelOffset;
                int next = (y + 1 + PixelOffset) * imgWidth + PixelOffset;
                for (int x = 1; x < realWidth - 1; ++x)
                {
                    sbyte z0 = allZ[++current];
                    sbyte z1 = allZ[next++];
                    if (z0 == z1)
                        continue;
                    uint cc = imgBuffer[current];
                    if (cc == 0)
                        continue;
                    byte r = (byte) (cc & 0xFF);
                    byte g = (byte) ((cc >> 8) & 0xFF);
                    byte b = (byte) ((cc >> 16) & 0xFF);
                    byte a = (byte) ((cc >> 24) & 0xFF);
                    if (r == 0 && g == 0 && b == 0)
                        continue;
                    float factor = z0 < z1 ? ShadeDown : ShadeUp;
                    r = (byte) Math.Min(255, (int) (r * factor));
                    g = (byte) Math.Min(255, (int) (g * factor));
                    b = (byte) Math.Min(255, (int) (b * factor));
                    imgBuffer[current] = (uint) (r | (g << 8) | (b << 16) | (a << 24));
                }
            }

            var bytes = new byte[imgBuffer.Length * sizeof(uint)];
            Buffer.BlockCopy(imgBuffer, 0, bytes, 0, bytes.Length);
            return (imgWidth, imgHeight, bytes);
        }

        // --- synthetic sample map for tools/dss_ui cards ------------------------------------------------

        /// <summary>Deterministic miniature fantasy island for <c>tools/dss_ui cards --page mapa</c>.</summary>
        public ImageTexture SampleTexture()
        {
            if (_sampleTexture != null)
                return _sampleTexture;

            const int Size = 512;
            int width = Size + BorderPixels;
            int height = Size + BorderPixels;
            var rgba = new byte[width * height * 4];

            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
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
                    int offset = ((y + PixelOffset) * width + (x + PixelOffset)) * 4;
                    rgba[offset] = (byte) Math.Clamp((int) (r * shade), 0, 255);
                    rgba[offset + 1] = (byte) Math.Clamp((int) (g * shade), 0, 255);
                    rgba[offset + 2] = (byte) Math.Clamp((int) (b * shade), 0, 255);
                    rgba[offset + 3] = 255;
                }
            }

            using Image image = Image.CreateFromData(width, height, false, Image.Format.Rgba8, rgba);
            return _sampleTexture = ImageTexture.CreateFromImage(image);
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
