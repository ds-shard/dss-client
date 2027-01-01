// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml;
using GUO.Dss.Ui.Kit;

namespace GUO.Dss.Ui
{
    /// <summary>Which side tab of the map page is open.</summary>
    internal enum MapTab { Markers, Party, Options }

    /// <summary>A named point on a facet: from the player's own file or from a marker pack.</summary>
    internal readonly record struct MapMarker(
        string Name,
        int X,
        int Y,
        int MapId,
        string Source,
        string ColorName = "blue",
        bool Editable = false,
        int ZoomIndex = 3);

    /// <summary>A party companion or guildmate shown on the map and in the group tab.</summary>
    internal readonly record struct MapCompanion(
        uint Serial,
        string Name,
        int X,
        int Y,
        int MapId,
        int HealthPercent,
        bool IsLeader = false,
        bool IsGuild = false,
        bool HasPosition = true);

    /// <summary>A nearby mobile drawn as a dot on the map canvas.</summary>
    internal readonly record struct MapDot(int X, int Y, byte Notoriety);

    /// <summary>
    /// State and pure math of the map page: zoom, camera center, coordinate projection, edge clamping,
    /// marker parsing and filtering, and companion listing. Pure: no Godot and no World, so
    /// <c>tools/dss_tests</c> checks all of it.
    /// </summary>
    internal sealed class MapModel
    {
        /// <summary>The ten zoom steps of the classic world map, from overview to tile grid.</summary>
        public static readonly float[] Zooms = { 0.125f, 0.25f, 0.5f, 0.75f, 1f, 1.5f, 2f, 4f, 6f, 8f };

        /// <summary>Default zoom index (100%).</summary>
        public const int DefaultZoomIndex = 4;

        /// <summary>Color choices for player markers: wire/file name, Portuguese caption, and hex RGB.</summary>
        public static readonly (string Key, string Label, string Hex)[] MarkerColors =
        {
            ("blue", "Azul", "4ea1f5"),
            ("red", "Vermelho", "e05246"),
            ("green", "Verde", "58c46a"),
            ("yellow", "Amarelo", "f2c14e"),
            ("purple", "Roxo", "b77df0"),
            ("white", "Branco", "eeeade"),
        };

        private static readonly float Cos45 = MathF.Sqrt(2f) * 0.5f;

        private readonly List<MapMarker> _packMarkers = new();
        private readonly List<MapMarker> _userMarkers = new();
        private readonly List<MapCompanion> _companions = new();
        private readonly List<MapDot> _mobiles = new();

        public int PlayerX { get; private set; }
        public int PlayerY { get; private set; }
        public int PlayerZ { get; private set; }
        public int PlayerMap { get; private set; }
        public string PlayerName { get; private set; } = "";
        public string SextantText { get; private set; } = "";

        public int ViewMap { get; private set; }
        public int MapWidth { get; private set; } = 6144;
        public int MapHeight { get; private set; } = 4096;

        public float CenterX { get; private set; }
        public float CenterY { get; private set; }
        public bool Following { get; private set; } = true;

        public int ZoomIndex { get; private set; } = DefaultZoomIndex;
        public float Zoom => Zooms[ZoomIndex];

        public bool FlipMap { get; set; } = true;
        public bool ShowMarkers { get; set; } = true;
        public bool ShowMarkerNames { get; set; } = true;
        public bool ShowParty { get; set; } = true;
        public bool ShowMobiles { get; set; } = true;
        public bool ShowCoordinates { get; set; } = true;
        public bool ShowGrid { get; set; } = true;

        public MapTab Tab { get; set; } = MapTab.Markers;
        public string Search { get; set; } = "";
        public MapMarker? SelectedMarker { get; set; }
        public uint? SelectedCompanion { get; set; }
        public bool IsSample { get; private set; }

        /// <summary>Whether the shard has maps of its own, and not those of the client's files.</summary>
        public bool OwnLand { get; set; }

        public IReadOnlyList<MapMarker> PackMarkers => _packMarkers;
        public IReadOnlyList<MapMarker> UserMarkers => _userMarkers;
        public IReadOnlyList<MapCompanion> Companions => _companions;
        public IReadOnlyList<MapDot> Mobiles => _mobiles;

        public bool ShouldDrawGrid => ShowGrid && Zoom >= 4f;

        // --- player & map updates -----------------------------------------------------------------------

        public void SetPlayer(int x, int y, int z, int mapId, string name, string sextant, int mapWidth, int mapHeight)
        {
            IsSample = false;
            PlayerX = x;
            PlayerY = y;
            PlayerZ = z;
            PlayerName = name ?? "";
            SextantText = sextant ?? "";
            bool mapChanged = PlayerMap != mapId;
            PlayerMap = mapId;
            // Whoever goes through a portal wants to see where they came out, wherever they were looking.
            Following |= mapChanged;
            if (Following)
            {
                ViewMap = mapId;
                SetMapBounds(mapWidth, mapHeight);
                CenterX = Clamp(x, 0, MapWidth);
                CenterY = Clamp(y, 0, MapHeight);
            }
            else if (ViewMap == mapId)
            {
                SetMapBounds(mapWidth, mapHeight);
            }
        }

        public void SetMapBounds(int width, int height)
        {
            MapWidth = Math.Max(64, width);
            MapHeight = Math.Max(64, height);
            CenterX = Clamp(CenterX, 0, MapWidth);
            CenterY = Clamp(CenterY, 0, MapHeight);
        }

        public void SwitchViewMap(int mapId, int mapWidth, int mapHeight)
        {
            ViewMap = mapId;
            MapWidth = Math.Max(64, mapWidth);
            MapHeight = Math.Max(64, mapHeight);
            if (mapId == PlayerMap)
            {
                CenterOnPlayer();
            }
            else
            {
                Following = false;
                CenterX = MapWidth * 0.5f;
                CenterY = MapHeight * 0.5f;
            }
        }

        public void SetCompanions(IEnumerable<MapCompanion> companions)
        {
            _companions.Clear();
            _companions.AddRange(companions);
        }

        public void SetMobiles(IEnumerable<MapDot> mobiles)
        {
            _mobiles.Clear();
            _mobiles.AddRange(mobiles);
        }

        public void SetMarkers(IEnumerable<MapMarker> userMarkers, IEnumerable<MapMarker> packMarkers)
        {
            _userMarkers.Clear();
            _userMarkers.AddRange(userMarkers);
            _packMarkers.Clear();
            _packMarkers.AddRange(packMarkers);
        }

        // --- camera controls ----------------------------------------------------------------------------

        public bool SetZoomIndex(int index)
        {
            int next = Math.Clamp(index, 0, Zooms.Length - 1);
            if (next == ZoomIndex)
                return false;
            ZoomIndex = next;
            return true;
        }

        public bool StepZoom(int delta) => SetZoomIndex(ZoomIndex + delta);

        public void CenterOnPlayer()
        {
            Following = true;
            ViewMap = PlayerMap;
            CenterX = Clamp(PlayerX, 0, MapWidth);
            CenterY = Clamp(PlayerY, 0, MapHeight);
        }

        public void FocusPoint(float worldX, float worldY, int? mapId = null)
        {
            if (mapId is int target && target != ViewMap)
                ViewMap = target;
            Following = false;
            CenterX = Clamp(worldX, 0, MapWidth);
            CenterY = Clamp(worldY, 0, MapHeight);
        }

        /// <summary>
        /// Pans the camera by a drag delta in canvas pixels: dragging right moves the map right,
        /// which shifts the camera center left in canvas space.
        /// </summary>
        public void PanByCanvasDelta(float deltaCanvasX, float deltaCanvasY)
        {
            if (deltaCanvasX == 0f && deltaCanvasY == 0f)
                return;
            Following = false;
            float dx = -deltaCanvasX / Zoom;
            float dy = -deltaCanvasY / Zoom;
            if (FlipMap)
            {
                float wx = (dx + dy) * Cos45;
                float wy = (dy - dx) * Cos45;
                dx = wx;
                dy = wy;
            }
            CenterX = Clamp(CenterX + dx, 0, MapWidth);
            CenterY = Clamp(CenterY + dy, 0, MapHeight);
        }

        /// <summary>Pans by one keyboard step in screen direction (-1/0/+1).</summary>
        public void PanStep(int screenDirX, int screenDirY, float pixels = 64f)
        {
            // Moving the camera toward screenDir means the map content shifts in the opposite direction.
            PanByCanvasDelta(-screenDirX * pixels, -screenDirY * pixels);
        }

        /// <summary>How many tiles from the middle a corner of the canvas is.</summary>
        public float Reach(float canvasWidth, float canvasHeight) =>
            MathF.Sqrt(canvasWidth * canvasWidth + canvasHeight * canvasHeight) * 0.5f / Zoom + 4f;

        // --- coordinate projection ----------------------------------------------------------------------

        /// <summary>Projects a world tile into local canvas pixels.</summary>
        public (float X, float Y) WorldToCanvas(float worldX, float worldY, float canvasWidth, float canvasHeight)
        {
            float sx = (worldX - CenterX) * Zoom;
            float sy = (worldY - CenterY) * Zoom;
            if (FlipMap)
            {
                float rx = (sx - sy) * Cos45;
                float ry = (sx + sy) * Cos45;
                sx = rx;
                sy = ry;
            }
            return (canvasWidth * 0.5f + sx, canvasHeight * 0.5f + sy);
        }

        /// <summary>Converts a local canvas pixel into world tile coordinates (exact inverse of <see cref="WorldToCanvas"/>).</summary>
        public (int X, int Y) CanvasToWorld(float canvasX, float canvasY, float canvasWidth, float canvasHeight)
        {
            float rx = canvasX - canvasWidth * 0.5f;
            float ry = canvasY - canvasHeight * 0.5f;
            float sx, sy;
            if (FlipMap)
            {
                sx = (rx + ry) * Cos45;
                sy = (ry - rx) * Cos45;
            }
            else
            {
                sx = rx;
                sy = ry;
            }
            int wx = (int) MathF.Round(CenterX + sx / Zoom);
            int wy = (int) MathF.Round(CenterY + sy / Zoom);
            return (wx, wy);
        }

        /// <summary>
        /// Keeps a projected point inside the canvas bounds with <paramref name="margin"/> pixels of room,
        /// sliding it along the ray from the canvas center so off-screen companions point the right way.
        /// </summary>
        public static (float X, float Y, bool Clamped) ClampToEdge(float x, float y, float canvasWidth, float canvasHeight, float margin = 10f)
        {
            float cx = canvasWidth * 0.5f;
            float cy = canvasHeight * 0.5f;
            float maxHalfW = MathF.Max(1f, cx - margin);
            float maxHalfH = MathF.Max(1f, cy - margin);
            float dx = x - cx;
            float dy = y - cy;
            if (MathF.Abs(dx) <= maxHalfW && MathF.Abs(dy) <= maxHalfH)
                return (x, y, false);
            float scaleX = dx != 0f ? maxHalfW / MathF.Abs(dx) : float.PositiveInfinity;
            float scaleY = dy != 0f ? maxHalfH / MathF.Abs(dy) : float.PositiveInfinity;
            float scale = MathF.Min(scaleX, scaleY);
            return (cx + dx * scale, cy + dy * scale, true);
        }

        // --- markers & companions queries ---------------------------------------------------------------

        /// <summary>All markers on the viewed facet (user markers first, then packs).</summary>
        public IEnumerable<MapMarker> VisibleMapMarkers()
        {
            foreach (MapMarker marker in _userMarkers)
                if (marker.MapId == ViewMap)
                    yield return marker;
            foreach (MapMarker marker in _packMarkers)
                if (marker.MapId == ViewMap)
                    yield return marker;
        }

        /// <summary>Markers shown in the sidebar list: on the viewed facet, matching search, nearest first.</summary>
        public List<MapMarker> ListedMarkers()
        {
            bool sameFacet = ViewMap == PlayerMap;
            return VisibleMapMarkers()
                .Where(m => Words.Has(m.Name, Search) || Words.Has(m.Source, Search))
                .OrderByDescending(m => m.Editable)
                .ThenBy(m => sameFacet ? DistanceTiles(m.X, m.Y, PlayerX, PlayerY) : 0)
                .ThenBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        /// <summary>Companions shown in the group tab, matching search, same facet and nearest first.</summary>
        public List<MapCompanion> ListedCompanions()
        {
            return _companions
                .Where(c => Words.Has(c.Name, Search))
                .OrderByDescending(c => c.HasPosition && c.MapId == ViewMap)
                .ThenBy(c => c.HasPosition ? DistanceTiles(c.X, c.Y, PlayerX, PlayerY) : int.MaxValue)
                .ThenBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        public MapMarker? AddUserMarker(string name, int x, int y, int mapId, string colorName = "blue")
        {
            string clean = CleanMarkerName(name);
            if (clean.Length == 0)
                return null;
            string color = NormalizeColor(colorName);
            var marker = new MapMarker(
                clean,
                Math.Clamp(x, 0, MapWidth),
                Math.Clamp(y, 0, MapHeight),
                mapId,
                "Pessoal",
                color,
                Editable: true,
                ZoomIndex: 1);
            _userMarkers.Add(marker);
            SelectedMarker = marker;
            return marker;
        }

        public bool RemoveUserMarker(MapMarker marker)
        {
            if (!marker.Editable)
                return false;
            int at = _userMarkers.FindIndex(m =>
                m.Editable && m.X == marker.X && m.Y == marker.Y && m.MapId == marker.MapId
                && string.Equals(m.Name, marker.Name, StringComparison.Ordinal));
            if (at < 0)
                return false;
            _userMarkers.RemoveAt(at);
            if (SelectedMarker == marker)
                SelectedMarker = null;
            return true;
        }

        // --- formatting & parsers -----------------------------------------------------------------------

        public static string CleanMarkerName(string raw)
        {
            string trimmed = (raw ?? "").Replace(",", " ").Replace("\r", " ").Replace("\n", " ").Trim();
            return trimmed.Length > 25 ? trimmed[..25].TrimEnd() : trimmed;
        }

        public static string NormalizeColor(string name)
        {
            string lower = (name ?? "").Trim().ToLowerInvariant();
            return MarkerColors.Any(c => c.Key == lower) ? lower : "blue";
        }

        public static string ColorHex(string colorName)
        {
            string lower = (colorName ?? "").Trim().ToLowerInvariant();
            foreach ((string key, _, string hex) in MarkerColors)
                if (key == lower)
                    return hex;
            return lower switch
            {
                "black" => "2a2620",
                "none" => "e0b050",
                _ => "eeeade",
            };
        }

        public static string ColorLabel(string colorName)
        {
            string key = NormalizeColor(colorName);
            foreach ((string k, string label, _) in MarkerColors)
                if (k == key)
                    return label;
            return "Azul";
        }

        public static string NextColor(string colorName)
        {
            string key = NormalizeColor(colorName);
            for (int i = 0; i < MarkerColors.Length; i++)
                if (MarkerColors[i].Key == key)
                    return MarkerColors[(i + 1) % MarkerColors.Length].Key;
            return MarkerColors[0].Key;
        }

        public static int DistanceTiles(int x1, int y1, int x2, int y2) =>
            Math.Max(Math.Abs(x1 - x2), Math.Abs(y1 - y2));

        public static string DistanceText(int tiles) => tiles switch
        {
            <= 0 => "aqui",
            1 => "a 1 passo",
            _ => $"a {Words.Number(tiles)} passos",
        };

        public static string ZoomText(float zoom) =>
            $"{(int) MathF.Round(zoom * 100f)}%";

        /// <summary>What a map is called here.</summary>
        public string NameOf(int mapId) => OwnLand ? OwnName(mapId) : FacetName(mapId);

        /// <summary>The maps of a shard with its own land: the city, and under it the floors of the Labyrinth.</summary>
        public static string OwnName(int mapId) => mapId == 0 ? "Rafdonia" : $"{mapId}º andar do Labirinto";

        /// <summary>The maps of the client's files.</summary>
        public static string FacetName(int mapId) => mapId switch
        {
            0 => "Felucca",
            1 => "Trammel",
            2 => "Ilshenar",
            3 => "Malas",
            4 => "Tokuno",
            5 => "Ter Mur",
            _ => $"Mapa {mapId}",
        };

        public static string CoordinatesText(int x, int y) => $"{Words.Number(x)}, {Words.Number(y)}";

        /// <summary>Serializes a player marker in the exact CSV format of classic <c>userMarkers.usr</c>.</summary>
        public static string FormatUserMarkerLine(MapMarker marker) =>
            $"{marker.X},{marker.Y},{marker.MapId},{CleanMarkerName(marker.Name)},,{NormalizeColor(marker.ColorName)},{marker.ZoomIndex}";

        /// <summary>Parses a <c>.usr</c> or <c>.csv</c> marker file (<c>x,y,map,name,icon,color[,zoom]</c>).</summary>
        public static List<MapMarker> ParseCsvMarkers(string content, string source, bool editable)
        {
            var result = new List<MapMarker>();
            if (string.IsNullOrWhiteSpace(content))
                return result;
            foreach (string rawLine in content.Split('\n'))
            {
                string line = rawLine.Trim();
                if (line.Length == 0)
                    continue;
                string[] parts = line.Split(',');
                if (parts.Length < 4)
                    continue;
                if (!int.TryParse(parts[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int x)
                    || !int.TryParse(parts[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int y)
                    || !int.TryParse(parts[2].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int mapId))
                    continue;
                string name = parts[3].Trim();
                if (name.Length == 0)
                    continue;
                string color = parts.Length >= 6 ? parts[5].Trim().ToLowerInvariant() : "white";
                int zoom = parts.Length >= 7 && int.TryParse(parts[6].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int z) ? z : 3;
                result.Add(new MapMarker(name, x, y, mapId, source, color, editable, zoom));
            }
            return result;
        }

        /// <summary>Parses a UOAM <c>.map</c> marker file (<c>+ICON: x y map name</c>).</summary>
        public static List<MapMarker> ParseUoamMarkers(string content, string source)
        {
            var result = new List<MapMarker>();
            if (string.IsNullOrWhiteSpace(content))
                return result;
            foreach (string rawLine in content.Split('\n'))
            {
                string line = rawLine.Trim();
                if (line.Length < 4 || (line[0] != '+' && line[0] != '-'))
                    continue;
                int colon = line.IndexOf(':');
                if (colon < 1 || colon + 1 >= line.Length)
                    continue;
                string[] parts = line[(colon + 1)..].Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 4)
                    continue;
                if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int x)
                    || !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int y)
                    || !int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int mapId))
                    continue;
                string name = string.Join(" ", parts, 3, parts.Length - 3).Trim();
                if (name.Length == 0)
                    continue;
                result.Add(new MapMarker(name, x, y, mapId, source, "white", Editable: false, ZoomIndex: 3));
            }
            return result;
        }

        /// <summary>Parses an Ultima Mapper <c>.xml</c> marker file.</summary>
        public static List<MapMarker> ParseXmlMarkers(string content, string source)
        {
            var result = new List<MapMarker>();
            if (string.IsNullOrWhiteSpace(content))
                return result;
            try
            {
                using var reader = XmlReader.Create(new System.IO.StringReader(content));
                while (reader.Read())
                {
                    if (reader.NodeType != XmlNodeType.Element || reader.Name != "Marker")
                        continue;
                    if (!int.TryParse(reader.GetAttribute("X"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int x)
                        || !int.TryParse(reader.GetAttribute("Y"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int y)
                        || !int.TryParse(reader.GetAttribute("Facet"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int mapId))
                        continue;
                    string name = (reader.GetAttribute("Name") ?? "").Trim();
                    if (name.Length == 0)
                        continue;
                    result.Add(new MapMarker(name, x, y, mapId, source, "white", Editable: false, ZoomIndex: 3));
                }
            }
            catch (XmlException)
            {
                // Ignore malformed marker XML rather than breaking the map page.
            }
            return result;
        }

        // --- sample data for tools/dss_ui cards ---------------------------------------------------------

        /// <summary>Fills the model with realistic Portuguese sample data, including long names and edge cases.</summary>
        public void FillSample()
        {
            IsSample = true;
            MapWidth = 512;
            MapHeight = 512;
            PlayerMap = 1;
            ViewMap = 1;
            PlayerX = 256;
            PlayerY = 256;
            PlayerZ = 12;
            PlayerName = "Joana";
            SextantText = "12° 34'S, 28° 15'E";
            CenterX = 256;
            CenterY = 256;
            Following = true;
            ZoomIndex = 5; // 150%
            FlipMap = true;
            ShowMarkers = true;
            ShowMarkerNames = true;
            ShowParty = true;
            ShowMobiles = true;
            ShowCoordinates = true;
            ShowGrid = true;

            _userMarkers.Clear();
            _userMarkers.AddRange(new[]
            {
                new MapMarker("Casa da Alquimia", 232, 240, 1, "Pessoal", "blue", Editable: true, ZoomIndex: 1),
                new MapMarker("Portão da Lua — Pântano", 304, 214, 1, "Pessoal", "purple", Editable: true, ZoomIndex: 1),
                new MapMarker("Mina de Ferro do Norte", 198, 288, 1, "Pessoal", "yellow", Editable: true, ZoomIndex: 1),
            });

            _packMarkers.Clear();
            _packMarkers.AddRange(new[]
            {
                new MapMarker("Banco de Britain", 272, 268, 1, "Cidades", "yellow", Editable: false, ZoomIndex: 2),
                new MapMarker("Estábulo de Cônego Álvares", 244, 294, 1, "Cidades", "green", Editable: false, ZoomIndex: 2),
                new MapMarker("Torre Abandonada do Alquimista das Brumas", 336, 282, 1, "Masmorras", "red", Editable: false, ZoomIndex: 2),
                new MapMarker("Curandeiro da Estrada", 210, 222, 1, "Cidades", "white", Editable: false, ZoomIndex: 2),
                new MapMarker("Docas de Vesper", 148, 174, 1, "Cidades", "blue", Editable: false, ZoomIndex: 2),
                new MapMarker("Santuário da Compaixão", 390, 160, 1, "Santuários", "purple", Editable: false, ZoomIndex: 2),
                new MapMarker("Ruínas de Felucca", 260, 260, 0, "Masmorras", "red", Editable: false, ZoomIndex: 2),
            });

            _companions.Clear();
            _companions.AddRange(new[]
            {
                new MapCompanion(101, "Marta", 282, 246, 1, 92, IsLeader: true, IsGuild: false, HasPosition: true),
                new MapCompanion(102, "Sebastião de Alcântara", 222, 274, 1, 38, IsLeader: false, IsGuild: false, HasPosition: true),
                new MapCompanion(103, "Inês do Forte", 448, 112, 1, 74, IsLeader: false, IsGuild: false, HasPosition: true),
                new MapCompanion(104, "Bento", 268, 290, 1, 100, IsLeader: false, IsGuild: true, HasPosition: true),
                new MapCompanion(105, "Tomé", 120, 120, 0, 65, IsLeader: false, IsGuild: false, HasPosition: true),
            });

            _mobiles.Clear();
            _mobiles.AddRange(new[]
            {
                new MapDot(264, 248, 1),
                new MapDot(248, 262, 6),
                new MapDot(276, 276, 3),
                new MapDot(238, 250, 4),
            });
        }

        private static float Clamp(float value, float min, float max) =>
            MathF.Max(min, MathF.Min(max, value));
    }
}
