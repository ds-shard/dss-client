// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using GUO.Dss.Bim;

namespace GUO.Dss.Map
{
    internal enum DssMapMode : byte
    {
        Minimap = 0,
        Fullscreen = 1
    }

    internal enum DssMapPinKind : byte
    {
        Waypoint = 0,
        BluePortal = 1,
        RedPortal = 2,
        District = 3,
        Party = 4
    }

    internal readonly struct DssMapPin
    {
        public int TileX { get; }
        public int TileY { get; }
        public short Floor { get; }
        public string Label { get; }
        public DssMapPinKind Kind { get; }

        public DssMapPin(int tileX, int tileY, short floor, string label, DssMapPinKind kind)
        {
            TileX = tileX;
            TileY = tileY;
            Floor = floor;
            Label = label ?? string.Empty;
            Kind = kind;
        }
    }

    internal readonly struct DssMapCellOverlay
    {
        public int MinTileX { get; }
        public int MinTileY { get; }
        public int MaxTileX { get; }
        public int MaxTileY { get; }
        public short Level { get; }
        public BimEnclosure Enclosure { get; }
        public byte SmokeAlpha { get; }
        public byte HeatGlowAlpha { get; }

        public DssMapCellOverlay(
            int minTileX,
            int minTileY,
            int maxTileX,
            int maxTileY,
            short level,
            BimEnclosure enclosure,
            byte smokeAlpha,
            byte heatGlowAlpha)
        {
            MinTileX = minTileX;
            MinTileY = minTileY;
            MaxTileX = maxTileX;
            MaxTileY = maxTileY;
            Level = level;
            Enclosure = enclosure;
            SmokeAlpha = smokeAlpha;
            HeatGlowAlpha = heatGlowAlpha;
        }
    }

    internal readonly struct DssMapWallOverlay
    {
        public float X0 { get; }
        public float Y0 { get; }
        public float X1 { get; }
        public float Y1 { get; }
        public bool IsDamaged { get; }

        public DssMapWallOverlay(float x0, float y0, float x1, float y1, bool isDamaged)
        {
            X0 = x0;
            Y0 = y0;
            X1 = x1;
            Y1 = y1;
            IsDamaged = isDamaged;
        }
    }

    internal readonly struct DssMapPortalOverlay
    {
        public float TileX { get; }
        public float TileY { get; }
        public BimPortalKind Kind { get; }
        public BimPortalState State { get; }

        public DssMapPortalOverlay(float tileX, float tileY, BimPortalKind kind, BimPortalState state)
        {
            TileX = tileX;
            TileY = tileY;
            Kind = kind;
            State = state;
        }
    }

    internal readonly struct DssMapStairOverlay
    {
        public float TileX { get; }
        public float TileY { get; }
        public bool Ascending { get; }

        public DssMapStairOverlay(float tileX, float tileY, bool ascending)
        {
            TileX = tileX;
            TileY = tileY;
            Ascending = ascending;
        }
    }

    internal sealed class DssMapOverlayFrame
    {
        public List<DssMapCellOverlay> Cells { get; } = new();
        public List<DssMapWallOverlay> Walls { get; } = new();
        public List<DssMapPortalOverlay> Portals { get; } = new();
        public List<DssMapStairOverlay> Stairs { get; } = new();
        public List<DssMapPin> Pins { get; } = new();

        public void Clear()
        {
            Cells.Clear();
            Walls.Clear();
            Portals.Clear();
            Stairs.Clear();
            Pins.Clear();
        }
    }

    /// <summary>
    /// Engine-independent state, coordinate projection, fog-of-war tracker, and live
    /// <see cref="BimStructureStore"/> overlay builder for <c>DssMapControl</c>.
    /// Automatically compiled into <c>tools/dss_tests</c> via the <c>*Model.cs</c> glob.
    /// </summary>
    internal sealed class DssMapModel
    {
        public const float MinZoom = 0.5f;
        public const float MaxZoom = 6.0f;
        public const float BasePixelsPerTile = 4.0f;
        public const int FogChunkShift = 3; // 8x8 tiles per explored block

        private readonly HashSet<long> _exploredChunks = new();
        private readonly List<DssMapPin> _pins = new();

        public DssMapMode Mode { get; private set; } = DssMapMode.Minimap;
        public float Zoom { get; private set; } = 1.5f;
        public float CenterX { get; private set; }
        public float CenterY { get; private set; }
        public bool FollowPlayer { get; private set; } = true;
        public bool FollowPlayerFloor { get; private set; } = true;
        public short ActiveFloor { get; private set; }
        public byte RotationSteps { get; private set; } // 0=0°, 1=90° CW, 2=180°, 3=270° CW
        public bool ShowBimOverlay { get; set; } = true;
        public bool ShowAtmosphereOverlay { get; set; } = true;
        public bool ShowFogOfWar { get; set; } = true;

        public byte Facet { get; private set; }
        public int PlayerX { get; private set; }
        public int PlayerY { get; private set; }
        public int PlayerZ { get; private set; }
        public byte PlayerDirection { get; private set; }

        public int ExploredChunkCount => _exploredChunks.Count;
        public IReadOnlyList<DssMapPin> Pins => _pins;
        public float PixelsPerTile => BasePixelsPerTile * Zoom;

        public void SetMode(DssMapMode mode)
        {
            Mode = mode;
            if (mode == DssMapMode.Minimap)
            {
                FollowPlayer = true;
                CenterX = PlayerX;
                CenterY = PlayerY;
            }
        }

        public void ToggleFullscreen()
        {
            SetMode(Mode == DssMapMode.Minimap ? DssMapMode.Fullscreen : DssMapMode.Minimap);
        }

        public void SetZoom(float zoom)
        {
            if (float.IsNaN(zoom) || float.IsInfinity(zoom))
            {
                return;
            }
            Zoom = Math.Clamp(zoom, MinZoom, MaxZoom);
        }

        public void ZoomIn() => SetZoom(Zoom * 1.25f);

        public void ZoomOut() => SetZoom(Zoom / 1.25f);

        public void RotateClockwise() => RotationSteps = (byte) ((RotationSteps + 1) & 3);

        public void RotateCounterClockwise() => RotationSteps = (byte) ((RotationSteps + 3) & 3);

        public void SetRotationSteps(byte steps) => RotationSteps = (byte) (steps & 3);

        public void StepFloor(int delta)
        {
            FollowPlayerFloor = false;
            int next = ActiveFloor + delta;
            ActiveFloor = (short) Math.Clamp(next, -16, 32);
        }

        public void ResetFloorFollow()
        {
            FollowPlayerFloor = true;
        }

        public void RecenterOnPlayer()
        {
            FollowPlayer = true;
            CenterX = PlayerX;
            CenterY = PlayerY;
        }

        public void PanByPixels(float dxScreen, float dyScreen)
        {
            float scale = PixelsPerTile;
            if (scale <= 0f)
            {
                return;
            }
            FollowPlayer = false;
            // Convert screen drag delta into rotated world delta (dragging right moves map right => center moves left).
            float rx = -dxScreen / scale;
            float ry = -dyScreen / scale;
            UnrotateDelta(rx, ry, RotationSteps, out float wx, out float wy);
            CenterX += wx;
            CenterY += wy;
        }

        public void UpdatePlayer(byte facet, int x, int y, int z, byte direction, BimStructureStore store)
        {
            Facet = facet;
            PlayerX = x;
            PlayerY = y;
            PlayerZ = z;
            PlayerDirection = (byte) (direction & 0x07);

            if (FollowPlayer)
            {
                CenterX = x;
                CenterY = y;
            }

            if (FollowPlayerFloor && store != null)
            {
                if (store.TryGetCutawayGroupAt(facet, x, y, z, out _, out _, out short level))
                {
                    ActiveFloor = level;
                }
                else
                {
                    ActiveFloor = 0;
                }
            }

            MarkExplored(facet, x, y, radiusChunks: 1);
        }

        public void MarkExplored(byte facet, int tileX, int tileY, int radiusChunks = 1)
        {
            int cx = tileX >> FogChunkShift;
            int cy = tileY >> FogChunkShift;
            for (int dy = -radiusChunks; dy <= radiusChunks; dy++)
            {
                for (int dx = -radiusChunks; dx <= radiusChunks; dx++)
                {
                    _exploredChunks.Add(PackChunkKey(facet, cx + dx, cy + dy));
                }
            }
        }

        public bool IsExplored(byte facet, int tileX, int tileY) =>
            _exploredChunks.Contains(PackChunkKey(facet, tileX >> FogChunkShift, tileY >> FogChunkShift));

        public void AddPin(DssMapPin pin) => _pins.Add(pin);

        public bool RemoveNearestPin(int tileX, int tileY, int maxRadiusTiles)
        {
            int bestIdx = -1;
            long bestDistSq = (long) maxRadiusTiles * maxRadiusTiles;
            for (int i = 0; i < _pins.Count; i++)
            {
                long dx = _pins[i].TileX - tileX;
                long dy = _pins[i].TileY - tileY;
                long d2 = dx * dx + dy * dy;
                if (d2 <= bestDistSq)
                {
                    bestDistSq = d2;
                    bestIdx = i;
                }
            }
            if (bestIdx >= 0)
            {
                _pins.RemoveAt(bestIdx);
                return true;
            }
            return false;
        }

        public void ClearPins() => _pins.Clear();

        public void WorldToScreen(float worldX, float worldY, float viewWidth, float viewHeight, out float sx, out float sy)
        {
            float dx = worldX - CenterX;
            float dy = worldY - CenterY;
            RotateDelta(dx, dy, RotationSteps, out float rx, out float ry);
            float scale = PixelsPerTile;
            sx = viewWidth * 0.5f + rx * scale;
            sy = viewHeight * 0.5f + ry * scale;
        }

        public void ScreenToWorld(float sx, float sy, float viewWidth, float viewHeight, out float worldX, out float worldY)
        {
            float scale = PixelsPerTile;
            float rx = (sx - viewWidth * 0.5f) / scale;
            float ry = (sy - viewHeight * 0.5f) / scale;
            UnrotateDelta(rx, ry, RotationSteps, out float dx, out float dy);
            worldX = CenterX + dx;
            worldY = CenterY + dy;
        }

        public void BuildOverlay(BimStructureStore store, byte facet, float viewWidth, float viewHeight, DssMapOverlayFrame frame)
        {
            frame.Clear();
            float halfSpan = Math.Max(viewWidth, viewHeight) / (2.0f * PixelsPerTile) + 8.0f;
            float minVisX = CenterX - halfSpan;
            float maxVisX = CenterX + halfSpan;
            float minVisY = CenterY - halfSpan;
            float maxVisY = CenterY + halfSpan;

            for (int i = 0; i < _pins.Count; i++)
            {
                DssMapPin pin = _pins[i];
                if (pin.TileX >= minVisX && pin.TileX <= maxVisX && pin.TileY >= minVisY && pin.TileY <= maxVisY)
                {
                    frame.Pins.Add(pin);
                }
            }

            if (!ShowBimOverlay || store == null || store.Count == 0)
            {
                return;
            }

            foreach (BimStructureState structure in store.Structures)
            {
                if (structure.Facet != facet)
                {
                    continue;
                }

                var cellBySerial = new Dictionary<uint, BimCell>(structure.Cells.Count);
                for (int i = 0; i < structure.Cells.Count; i++)
                {
                    BimCell cell = structure.Cells[i];
                    cellBySerial[cell.Serial] = cell;
                    if (cell.Level != ActiveFloor)
                    {
                        continue;
                    }

                    int cMinX = cell.MinQX / BimStructureStore.TileQ;
                    int cMinY = cell.MinQY / BimStructureStore.TileQ;
                    int cMaxX = cell.MaxQX / BimStructureStore.TileQ;
                    int cMaxY = cell.MaxQY / BimStructureStore.TileQ;
                    if (cMaxX < minVisX || cMinX > maxVisX || cMaxY < minVisY || cMinY > maxVisY)
                    {
                        continue;
                    }

                    byte smokeAlpha = 0;
                    byte heatAlpha = 0;
                    if (ShowAtmosphereOverlay && structure.Atmospheres.TryGetValue(cell.Serial, out BimCellAtmosphere atmo))
                    {
                        long smokeScaled = (long) atmo.Smoke * 255 / 20_000;
                        smokeAlpha = (byte) Math.Clamp(smokeScaled, 0, 255);
                        long heatDelta = (long) atmo.HeatMilliC - 35_000;
                        long heatScaled = heatDelta <= 0 ? 0 : heatDelta * 255 / 215_000;
                        heatAlpha = (byte) Math.Clamp(heatScaled, 0, 255);
                    }

                    frame.Cells.Add(new DssMapCellOverlay(
                        cMinX, cMinY, cMaxX, cMaxY, cell.Level, cell.Enclosure, smokeAlpha, heatAlpha));
                }

                // Index walls by serial so portals inherit their host wall's floor and position.
                foreach (BimWall wall in structure.Walls.Values)
                {
                    if (wall.Level != ActiveFloor)
                    {
                        continue;
                    }

                    float x0 = wall.P0QX / (float) BimStructureStore.TileQ;
                    float y0 = wall.P0QY / (float) BimStructureStore.TileQ;
                    float x1 = wall.P1QX / (float) BimStructureStore.TileQ;
                    float y1 = wall.P1QY / (float) BimStructureStore.TileQ;
                    if (Math.Max(x0, x1) < minVisX || Math.Min(x0, x1) > maxVisX
                        || Math.Max(y0, y1) < minVisY || Math.Min(y0, y1) > maxVisY)
                    {
                        continue;
                    }

                    bool damaged = wall.MaxHp > 0 && wall.Hp < wall.MaxHp;
                    frame.Walls.Add(new DssMapWallOverlay(x0, y0, x1, y1, damaged));
                }

                foreach (BimPortal portal in structure.Portals.Values)
                {
                    if (!structure.Walls.TryGetValue(portal.Wall, out BimWall host) || host.Level != ActiveFloor)
                    {
                        continue;
                    }

                    bool horizontal = host.P0QY == host.P1QY;
                    float baseX = Math.Min(host.P0QX, host.P1QX) / (float) BimStructureStore.TileQ;
                    float baseY = Math.Min(host.P0QY, host.P1QY) / (float) BimStructureStore.TileQ;
                    float offsetTiles = (portal.OffsetQ + portal.WidthQ * 0.5f) / BimStructureStore.TileQ;
                    float px = horizontal ? baseX + offsetTiles : baseX;
                    float py = horizontal ? baseY : baseY + offsetTiles;
                    if (px < minVisX || px > maxVisX || py < minVisY || py > maxVisY)
                    {
                        continue;
                    }

                    frame.Portals.Add(new DssMapPortalOverlay(px, py, portal.Kind, portal.State));
                }

                foreach (BimStair stair in structure.Stairs.Values)
                {
                    if (cellBySerial.TryGetValue(stair.FromCell, out BimCell fromCell) && fromCell.Level == ActiveFloor)
                    {
                        float sx = (fromCell.MinQX + fromCell.MaxQX) / (2.0f * BimStructureStore.TileQ);
                        float sy = (fromCell.MinQY + fromCell.MaxQY) / (2.0f * BimStructureStore.TileQ);
                        if (sx >= minVisX && sx <= maxVisX && sy >= minVisY && sy <= maxVisY)
                        {
                            frame.Stairs.Add(new DssMapStairOverlay(sx, sy, ascending: true));
                        }
                    }

                    if (cellBySerial.TryGetValue(stair.ToCell, out BimCell toCell) && toCell.Level == ActiveFloor)
                    {
                        float sx = (toCell.MinQX + toCell.MaxQX) / (2.0f * BimStructureStore.TileQ);
                        float sy = (toCell.MinQY + toCell.MaxQY) / (2.0f * BimStructureStore.TileQ);
                        if (sx >= minVisX && sx <= maxVisX && sy >= minVisY && sy <= maxVisY)
                        {
                            frame.Stairs.Add(new DssMapStairOverlay(sx, sy, ascending: false));
                        }
                    }
                }
            }
        }

        private static long PackChunkKey(byte facet, int cx, int cy) =>
            ((long) facet << 48) | ((long) (cx & 0xFFFFFF) << 24) | (long) (cy & 0xFFFFFF);

        private static void RotateDelta(float dx, float dy, byte steps, out float rx, out float ry)
        {
            switch (steps & 3)
            {
                case 1: rx = -dy; ry = dx; break;
                case 2: rx = -dx; ry = -dy; break;
                case 3: rx = dy; ry = -dx; break;
                default: rx = dx; ry = dy; break;
            }
        }

        private static void UnrotateDelta(float rx, float ry, byte steps, out float dx, out float dy)
        {
            switch (steps & 3)
            {
                case 1: dx = ry; dy = -rx; break;
                case 2: dx = -rx; dy = -ry; break;
                case 3: dx = -ry; dy = rx; break;
                default: dx = rx; dy = ry; break;
            }
        }
    }
}
