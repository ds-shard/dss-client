// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;

namespace GUO.Dss.Bim
{
    /// <summary>One isometric wall, portal, or stair draw command emitted by <see cref="BimRenderPlanner"/>.</summary>
    internal readonly struct BimDrawCommand
    {
        public uint StructureSerial { get; }
        public int TileX { get; }
        public int TileY { get; }
        public int TileZ { get; }
        public ushort Graphic { get; }
        public ushort Hue { get; }
        public ushort AssemblyId { get; }
        public BimJunctionKind Junction { get; }
        public bool IsPortal { get; }
        public bool IsStair { get; }
        public float DepthZ { get; }

        public BimDrawCommand(
            uint structureSerial,
            int tileX,
            int tileY,
            int tileZ,
            ushort graphic,
            ushort hue,
            ushort assemblyId,
            BimJunctionKind junction,
            bool isPortal,
            bool isStair)
        {
            StructureSerial = structureSerial;
            TileX = tileX;
            TileY = tileY;
            TileZ = tileZ;
            Graphic = graphic;
            Hue = hue;
            AssemblyId = assemblyId;
            Junction = junction;
            IsPortal = isPortal;
            IsStair = isStair;
            DepthZ = BimRenderPlanner.CalculateTileDepthZ(tileX, tileY, tileZ);
        }
    }

    /// <summary>One smoke/heat atmosphere tile overlay emitted by <see cref="BimRenderPlanner"/>.</summary>
    internal readonly struct BimAtmosphereOverlay
    {
        public uint StructureSerial { get; }
        public int TileX { get; }
        public int TileY { get; }
        public int TileZ { get; }
        public byte SmokeAlpha { get; }
        public byte HeatGlowAlpha { get; }

        public BimAtmosphereOverlay(uint structureSerial, int tileX, int tileY, int tileZ, byte smokeAlpha, byte heatGlowAlpha)
        {
            StructureSerial = structureSerial;
            TileX = tileX;
            TileY = tileY;
            TileZ = tileZ;
            SmokeAlpha = smokeAlpha;
            HeatGlowAlpha = heatGlowAlpha;
        }
    }

    /// <summary>
    /// Pure, engine-independent BIM-lite frame planner that projects <see cref="BimStructureStore"/>
    /// walls, portals, breaches, and active smoke/heat overlays into deterministic isometric draw lists.
    /// </summary>
    internal static class BimRenderPlanner
    {
        public const int WallPieceHeightZ = 20;
        private const int DefaultStoreyStepZ = 35; // 3500 mm / 100 mm per UO Z
        private const ushort DamagedWallHue = 0x0386;

        /// <summary>
        /// Computes the stacked wall-course Z elevations needed to fill <paramref name="heightMm"/>
        /// starting at <paramref name="baseZ"/> with <see cref="WallPieceHeightZ"/>-tall art pieces
        /// (100 mm = 1 Z), leaving no vertical gap and never overshooting the storey top (#132).
        /// </summary>
        public static void CollectWallCourseZs(int baseZ, uint heightMm, List<int> outZs)
        {
            outZs.Clear();
            outZs.Add(baseZ);
            int wallHeightZ = Math.Max(WallPieceHeightZ, (int) (heightMm / 100));
            int topZ = baseZ + wallHeightZ;
            int lastZ = baseZ;
            while (lastZ + WallPieceHeightZ < topZ)
            {
                int nextZ = Math.Min(lastZ + WallPieceHeightZ, topZ - WallPieceHeightZ);
                if (nextZ <= lastZ)
                    break;
                outZs.Add(nextZ);
                lastZ = nextZ;
            }
        }

        /// <summary>
        /// Exact GUO isometric tile depth matching <c>GameObject.CalculateDepthZ() + 0.5f</c> so BIM
        /// walls, portals, and stairs occlude and sort cleanly against players and world statics.
        /// </summary>
        public static float CalculateTileDepthZ(int tileX, int tileY, int tileZ) =>
            (tileX + tileY) + (127 + tileZ) * 0.01f + 0.5f;

        public static void BuildFrame(
            BimStructureStore store,
            byte facet,
            int playerX,
            int playerY,
            int playerZ,
            int minTileX,
            int minTileY,
            int maxTileX,
            int maxTileY,
            List<BimDrawCommand> drawCommands,
            List<BimAtmosphereOverlay> atmosphereOverlays,
            long nowMs = 0)
        {
            drawCommands.Clear();
            atmosphereOverlays.Clear();
            if (store == null || store.Count == 0)
            {
                return;
            }

            uint activeStructure = 0;
            short activeLevel = short.MaxValue;
            if (store.TryGetCutawayGroupAt(facet, playerX, playerY, playerZ, out uint cutStruct, out _, out short cutLevel))
            {
                activeStructure = cutStruct;
                activeLevel = cutLevel;
            }

            foreach (BimStructureState structure in store.Structures)
            {
                if (structure.Facet != facet)
                {
                    continue;
                }

                int firstCommand = drawCommands.Count;

                // Build per-level floor Z lookup from cells.
                var levelZ = new Dictionary<short, int>();
                foreach (BimCell cell in structure.Cells)
                {
                    if (!levelZ.ContainsKey(cell.Level))
                    {
                        levelZ[cell.Level] = structure.OriginZ + cell.FloorZMm / 100;
                    }
                }

                // Index portals by hosting wall.
                var portalsByWall = new Dictionary<uint, List<BimPortal>>();
                foreach (BimPortal portal in structure.Portals.Values)
                {
                    if (!portalsByWall.TryGetValue(portal.Wall, out List<BimPortal> list))
                    {
                        list = new List<BimPortal>();
                        portalsByWall[portal.Wall] = list;
                    }
                    list.Add(portal);
                }

                // 1. Project walls & hosted portals.
                foreach (BimWall wall in structure.Walls.Values)
                {
                    if (BimStructureStore.IsWallCutAtLevel(structure.Serial, wall.Level, activeStructure, activeLevel))
                    {
                        continue;
                    }

                    if (!BimProjectionTable.TryGet(wall.Assembly, out BimAssemblyVisual visual))
                    {
                        continue;
                    }

                    bool horizontal = wall.P0QY == wall.P1QY;
                    int x0 = Math.Min(wall.P0QX, wall.P1QX) / BimStructureStore.TileQ;
                    int x1 = Math.Max(wall.P0QX, wall.P1QX) / BimStructureStore.TileQ;
                    int y0 = Math.Min(wall.P0QY, wall.P1QY) / BimStructureStore.TileQ;
                    int y1 = Math.Max(wall.P0QY, wall.P1QY) / BimStructureStore.TileQ;

                    if (x1 < minTileX || x0 > maxTileX || y1 < minTileY || y0 > maxTileY)
                    {
                        continue;
                    }

                    int tileZ = levelZ.TryGetValue(wall.Level, out int mappedZ)
                        ? mappedZ
                        : structure.OriginZ + wall.Level * DefaultStoreyStepZ;

                    ushort wallHue = (wall.MaxHp > 0 && wall.Hp < wall.MaxHp) ? DamagedWallHue : (ushort) 0;
                    portalsByWall.TryGetValue(wall.Serial, out List<BimPortal> wallPortals);
                    var courseZs = new List<int>(4);
                    CollectWallCourseZs(tileZ, wall.HeightMm, courseZs);
                    bool fallen = wall.MaxHp > 0 && wall.Hp == 0;
                    if (fallen)
                    {
                        // A wall with nothing left has come down to a low ruin, with the hole in it
                        // clear: the server still lets nobody through the rest.
                        courseZs.RemoveRange(1, courseZs.Count - 1);
                    }

                    if (horizontal)
                    {
                        int span = Math.Max(1, x1 - x0);
                        for (int i = 0; i < span; i++)
                        {
                            int tx = x0 + i;
                            int ty = y0;
                            if (tx < minTileX || tx > maxTileX || ty < minTileY || ty > maxTileY)
                            {
                                continue;
                            }
                            int offsetQ = i * BimStructureStore.TileQ;
                            EmitWallOrPortalTile(
                                structure.Serial, tx, ty, tileZ, courseZs, offsetQ,
                                isCorner: i == 0, horizontal: true,
                                visual, wallHue, fallen, wallPortals, drawCommands);
                        }
                    }
                    else
                    {
                        int span = Math.Max(1, y1 - y0);
                        for (int i = 0; i < span; i++)
                        {
                            int tx = x0;
                            int ty = y0 + i;
                            if (tx < minTileX || tx > maxTileX || ty < minTileY || ty > maxTileY)
                            {
                                continue;
                            }
                            int offsetQ = i * BimStructureStore.TileQ;
                            EmitWallOrPortalTile(
                                structure.Serial, tx, ty, tileZ, courseZs, offsetQ,
                                isCorner: i == 0, horizontal: false,
                                visual, wallHue, fallen, wallPortals, drawCommands);
                        }
                    }
                }

                // 1b. Project vertical stair links (StairsSync) at each connected visible cell center.
                if (structure.Stairs.Count > 0)
                {
                    var cellBySerial = new Dictionary<uint, BimCell>(structure.Cells.Count);
                    foreach (BimCell c in structure.Cells)
                    {
                        cellBySerial[c.Serial] = c;
                    }
                    foreach (BimStair stair in structure.Stairs.Values)
                    {
                        if (cellBySerial.TryGetValue(stair.FromCell, out BimCell fromCell)
                            && !BimStructureStore.IsWallCutAtLevel(structure.Serial, fromCell.Level, activeStructure, activeLevel))
                        {
                            int sx = (fromCell.MinQX + fromCell.MaxQX) / (2 * BimStructureStore.TileQ);
                            int sy = (fromCell.MinQY + fromCell.MaxQY) / (2 * BimStructureStore.TileQ);
                            if (sx >= minTileX && sx <= maxTileX && sy >= minTileY && sy <= maxTileY)
                            {
                                int sz = structure.OriginZ + fromCell.FloorZMm / 100;
                                drawCommands.Add(new BimDrawCommand(
                                    structure.Serial, sx, sy, sz,
                                    BimProjectionTable.ResolveStairGraphic(ascending: true),
                                    0, 0, BimJunctionKind.I, isPortal: false, isStair: true));
                            }
                        }
                    }
                }

                // 2. Project active cell smoke/heat overlays.
                float airLeft = BimStructureStore.AirLeft(structure, nowMs);
                if (structure.Atmospheres.Count > 0 && airLeft > 0f)
                {
                    // Where a wall stands no smoke hangs: it would show in front of the wall's top.
                    var walled = new HashSet<(int X, int Y, int Z)>();
                    for (int i = firstCommand; i < drawCommands.Count; i++)
                    {
                        BimDrawCommand cmd = drawCommands[i];
                        if (cmd.AssemblyId != 0)
                        {
                            walled.Add((cmd.TileX, cmd.TileY, cmd.TileZ));
                        }
                    }
                    foreach (BimCell cell in structure.Cells)
                    {
                        if (BimStructureStore.IsWallCutAtLevel(structure.Serial, cell.Level, activeStructure, activeLevel))
                        {
                            continue;
                        }
                        if (!structure.Atmospheres.TryGetValue(cell.Serial, out BimCellAtmosphere atmo))
                        {
                            continue;
                        }
                        long smokeScaled = (long) atmo.Smoke * 255 / 20_000;
                        byte smokeAlpha = (byte) (smokeScaled < 0 ? 0 : (smokeScaled > 255 ? 255 : smokeScaled));
                        long heatDelta = (long) atmo.HeatMilliC - 35_000;
                        long heatScaled = heatDelta <= 0 ? 0 : heatDelta * 255 / 215_000;
                        byte heatAlpha = (byte) (heatScaled > 255 ? 255 : heatScaled);
                        smokeAlpha = (byte) (smokeAlpha * airLeft);
                        heatAlpha = (byte) (heatAlpha * airLeft);
                        if (smokeAlpha == 0 && heatAlpha == 0)
                        {
                            continue;
                        }

                        int cx0 = Math.Max(minTileX, cell.MinQX / BimStructureStore.TileQ);
                        int cy0 = Math.Max(minTileY, cell.MinQY / BimStructureStore.TileQ);
                        int cx1 = Math.Min(maxTileX, (cell.MaxQX - 1) / BimStructureStore.TileQ);
                        int cy1 = Math.Min(maxTileY, (cell.MaxQY - 1) / BimStructureStore.TileQ);
                        int tileZ = structure.OriginZ + cell.FloorZMm / 100;
                        for (int ty = cy0; ty <= cy1; ty++)
                        {
                            for (int tx = cx0; tx <= cx1; tx++)
                            {
                                atmosphereOverlays.Add(new BimAtmosphereOverlay(
                                    structure.Serial, tx, ty, tileZ,
                                    walled.Contains((tx, ty, tileZ)) ? (byte) 0 : smokeAlpha, heatAlpha));
                            }
                        }
                    }
                }
            }

            // Deterministic isometric painter's order (x + y, then z, then x).
            drawCommands.Sort(static (a, b) =>
            {
                int da = a.TileX + a.TileY;
                int db = b.TileX + b.TileY;
                int cmp = da.CompareTo(db);
                if (cmp != 0) return cmp;
                cmp = a.TileZ.CompareTo(b.TileZ);
                if (cmp != 0) return cmp;
                return a.TileX.CompareTo(b.TileX);
            });
        }

        private static void EmitWallOrPortalTile(
            uint structureSerial,
            int tx,
            int ty,
            int tileZ,
            List<int> courseZs,
            int offsetQ,
            bool isCorner,
            bool horizontal,
            BimAssemblyVisual visual,
            ushort wallHue,
            bool fallen,
            List<BimPortal> wallPortals,
            List<BimDrawCommand> drawCommands)
        {
            BimJunctionKind junction = isCorner ? BimJunctionKind.L : BimJunctionKind.I;
            ushort wallGraphic = isCorner ? visual.CornerGraphic : visual.StraightGraphic;
            ushort wallAssembly = visual.AssemblyId;
            if (fallen)
            {
                // The ruin is no piece of the assembly: it takes neither its sprites nor the damaged hue.
                (wallGraphic, wallHue, wallAssembly) = (BimProjectionTable.ResolveFallenGraphic(tx, ty), 0, 0);
            }

            if (wallPortals != null)
            {
                for (int p = 0; p < wallPortals.Count; p++)
                {
                    BimPortal portal = wallPortals[p];
                    int pStart = portal.OffsetQ;
                    int pEnd = portal.OffsetQ + Math.Max(BimStructureStore.TileQ, (int) portal.WidthQ);
                    // The server asks what is at the middle of a tile, and a breach starts anywhere.
                    int middleQ = offsetQ + BimStructureStore.TileQ / 2;
                    if (middleQ >= pStart && middleQ < pEnd)
                    {
                        ushort portalGraphic = BimProjectionTable.ResolvePortalGraphic(portal.Kind, portal.State, horizontal);
                        if (portalGraphic != 0)
                        {
                            drawCommands.Add(new BimDrawCommand(
                                structureSerial, tx, ty, tileZ, portalGraphic, 0,
                                visual.AssemblyId, BimJunctionKind.I, isPortal: true, isStair: false));
                        }
                        // Keep upper lintel courses above the opening up to the next storey (#132).
                        for (int c = 0; c < courseZs.Count; c++)
                        {
                            if (courseZs[c] > tileZ)
                            {
                                drawCommands.Add(new BimDrawCommand(
                                    structureSerial, tx, ty, courseZs[c], wallGraphic, wallHue,
                                    visual.AssemblyId, junction, isPortal: false, isStair: false));
                            }
                        }
                        return;
                    }
                }
            }

            for (int c = 0; c < courseZs.Count; c++)
            {
                drawCommands.Add(new BimDrawCommand(
                    structureSerial, tx, ty, courseZs[c], wallGraphic, wallHue,
                    wallAssembly, junction, isPortal: false, isStair: false));
            }
        }
    }
}
