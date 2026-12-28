// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;

namespace GUO.Dss.Bim
{
    /// <summary>Live client-side representation of one BIM-lite building.</summary>
    internal sealed class BimStructureState
    {
        public uint Serial { get; }
        public byte Facet { get; }
        public ushort OriginX { get; }
        public ushort OriginY { get; }
        public sbyte OriginZ { get; }
        public byte Rotation { get; }
        public List<BimCell> Cells { get; }
        public Dictionary<uint, BimWall> Walls { get; } = new();
        public Dictionary<uint, BimPortal> Portals { get; } = new();
        public Dictionary<uint, BimCellAtmosphere> Atmospheres { get; } = new();
        public Dictionary<uint, BimStair> Stairs { get; } = new();

        public BimStructureState(BimWireMessage snapshot)
        {
            Serial = snapshot.StructureSerial;
            Facet = snapshot.Facet;
            OriginX = snapshot.OriginX;
            OriginY = snapshot.OriginY;
            OriginZ = snapshot.OriginZ;
            Rotation = snapshot.Rotation;
            Cells = snapshot.Cells ?? new List<BimCell>();
            if (snapshot.Walls != null)
            {
                foreach (BimWall wall in snapshot.Walls)
                {
                    Walls[wall.Serial] = wall;
                }
            }
            if (snapshot.Portals != null)
            {
                foreach (BimPortal portal in snapshot.Portals)
                {
                    Portals[portal.Serial] = portal;
                }
            }
        }
    }

    /// <summary>
    /// Authoritative client store for server-streamed BIM-lite buildings (<c>0xBF 0x4E5B</c>).
    /// Feeds roof/room cutaway membership directly from server <c>cutaway_group</c> ids.
    /// </summary>
    internal sealed class BimStructureStore
    {
        public const int TileQ = 4;

        public static BimStructureStore Shared { get; } = new();

        private readonly Dictionary<uint, BimStructureState> _structures = new();

        public int Count => _structures.Count;

        /// <summary>Monotonically incremented on every store mutation so render/cutaway caches stay in sync.</summary>
        public int Revision { get; private set; }

        public IEnumerable<BimStructureState> Structures => _structures.Values;

        public void Clear()
        {
            if (_structures.Count > 0)
            {
                _structures.Clear();
                Revision++;
            }
        }

        public bool TryGet(uint serial, out BimStructureState structure) =>
            _structures.TryGetValue(serial, out structure);

        public bool Apply(BimWireMessage message)
        {
            if (message == null)
            {
                return false;
            }

            bool applied = ApplyInternal(message);
            if (applied)
            {
                Revision++;
            }
            return applied;
        }

        private bool ApplyInternal(BimWireMessage message)
        {
            switch (message.Kind)
            {
                case BimMessageKind.Snapshot:
                    _structures[message.StructureSerial] = new BimStructureState(message);
                    return true;

                case BimMessageKind.PortalState:
                    if (_structures.TryGetValue(message.StructureSerial, out BimStructureState st)
                        && st.Portals.TryGetValue(message.PortalSerial, out BimPortal portal))
                    {
                        portal.State = message.PortalState;
                        return true;
                    }
                    return false;

                case BimMessageKind.WallBreach:
                    if (_structures.TryGetValue(message.StructureSerial, out BimStructureState wb)
                        && wb.Walls.TryGetValue(message.WallSerial, out BimWall wall))
                    {
                        wall.Hp = message.WallHp;
                        if (message.Breach != null)
                        {
                            wb.Portals[message.Breach.Serial] = message.Breach;
                        }
                        return true;
                    }
                    return false;

                case BimMessageKind.WallRepaired:
                    if (_structures.TryGetValue(message.StructureSerial, out BimStructureState wr)
                        && wr.Walls.TryGetValue(message.WallSerial, out BimWall repairedWall))
                    {
                        repairedWall.Hp = message.WallHp;
                        if (message.RemovedBreaches != null)
                        {
                            foreach (uint breachSerial in message.RemovedBreaches)
                            {
                                wr.Portals.Remove(breachSerial);
                            }
                        }
                        return true;
                    }
                    return false;

                case BimMessageKind.StructureRemoved:
                    return _structures.Remove(message.StructureSerial);

                case BimMessageKind.CellAtmosphere:
                    if (_structures.TryGetValue(message.StructureSerial, out BimStructureState atm))
                    {
                        atm.Atmospheres.Clear();
                        if (message.Atmospheres != null)
                        {
                            foreach (BimCellAtmosphere entry in message.Atmospheres)
                            {
                                atm.Atmospheres[entry.Cell] = entry;
                            }
                        }
                        return true;
                    }
                    return false;

                case BimMessageKind.StairsSync:
                    if (_structures.TryGetValue(message.StructureSerial, out BimStructureState sts))
                    {
                        sts.Stairs.Clear();
                        if (message.Stairs != null)
                        {
                            foreach (BimStair stair in message.Stairs)
                            {
                                sts.Stairs[stair.Serial] = stair;
                            }
                        }
                        return true;
                    }
                    return false;

                default:
                    return false;
            }
        }

        /// <summary>
        /// Resolves the authoritative <c>cutaway_group</c> for a player standing on tile
        /// <paramref name="tileX"/>, <paramref name="tileY"/> of <paramref name="facet"/>,
        /// so <c>RoofCutaway</c> / <c>RoomPeeling</c> can peel the exact server room group.
        /// </summary>
        public bool TryGetCutawayGroupAt(byte facet, int tileX, int tileY, out uint structureSerial, out ushort cutawayGroup)
        {
            return TryGetCutawayGroupAt(facet, tileX, tileY, 0, out structureSerial, out cutawayGroup, out _);
        }

        /// <summary>
        /// 3D elevation-aware cutaway resolution for multi-storey buildings (1 UO Z = 100 mm).
        /// Selects the cell whose floor elevation is highest without exceeding <paramref name="tileZ"/>.
        /// </summary>
        public bool TryGetCutawayGroupAt(byte facet, int tileX, int tileY, int tileZ, out uint structureSerial, out ushort cutawayGroup, out short level)
        {
            if (TryFindCellAt(facet, tileX, tileY, tileZ, out BimStructureState structure, out BimCell cell))
            {
                structureSerial = structure.Serial;
                cutawayGroup = cell.CutawayGroup;
                level = cell.Level;
                return true;
            }
            structureSerial = 0;
            cutawayGroup = 0;
            level = 0;
            return false;
        }

        /// <summary>
        /// Reads live smoke/heat values and deterministic visual overlay alpha intensities (<c>0..=255</c>)
        /// for the room containing the given tile and elevation.
        /// </summary>
        public bool TryGetAtmosphereAt(byte facet, int tileX, int tileY, int tileZ, out uint smoke, out int heatMilliC, out byte smokeOverlayAlpha, out byte heatGlowAlpha)
        {
            if (TryFindCellAt(facet, tileX, tileY, tileZ, out BimStructureState structure, out BimCell cell)
                && structure.Atmospheres.TryGetValue(cell.Serial, out BimCellAtmosphere entry))
            {
                smoke = entry.Smoke;
                heatMilliC = entry.HeatMilliC;
                long smokeScaled = (long) entry.Smoke * 255 / 20_000;
                smokeOverlayAlpha = (byte) (smokeScaled < 0 ? 0 : (smokeScaled > 255 ? 255 : smokeScaled));
                long heatDelta = (long) entry.HeatMilliC - 35_000;
                long heatScaled = heatDelta <= 0 ? 0 : heatDelta * 255 / 215_000;
                heatGlowAlpha = (byte) (heatScaled > 255 ? 255 : heatScaled);
                return true;
            }
            smoke = 0;
            heatMilliC = 20_000;
            smokeOverlayAlpha = 0;
            heatGlowAlpha = 0;
            return false;
        }

        /// <summary>
        /// Authoritative 3D cutaway check for <c>RoofCutaway</c> and <c>RoomPeeling</c>.
        /// Returns <c>true</c> when the player stands inside a BIM-lite room and the candidate
        /// world object belongs to an upper storey or roof over that active building/group.
        /// Returns <c>false</c> when the player is outside any BIM-lite building (preserving classic heuristics).
        /// </summary>
        public bool ShouldCutObject(
            byte facet,
            int playerX,
            int playerY,
            int playerZ,
            int objX,
            int objY,
            int objZ,
            bool isRoof)
        {
            if (_structures.Count == 0
                || !TryFindCellAt(facet, playerX, playerY, playerZ, out BimStructureState active, out BimCell playerCell))
            {
                return false;
            }

            if (!TileWithinBuildingFootprint(active, objX, objY, marginTiles: 1))
            {
                return false;
            }

            int floorZ = active.OriginZ + playerCell.FloorZMm / 100;
            int ceilingCutZ = floorZ + 24;
            if (objZ >= ceilingCutZ)
            {
                return true;
            }

            if (isRoof && objZ > floorZ)
            {
                if (!TryFindCellAt(facet, objX, objY, objZ, out BimStructureState objStruct, out BimCell objCell))
                {
                    return true;
                }
                return objStruct.Serial == active.Serial
                    && (objCell.CutawayGroup == playerCell.CutawayGroup || objCell.Level >= playerCell.Level);
            }

            return false;
        }

        /// <summary>
        /// Returns <c>true</c> when a BIM wall on <paramref name="wallLevel"/> of
        /// <paramref name="structureSerial"/> should be hidden because the player is inside that
        /// building on a lower storey (<paramref name="activeLevel"/>).
        /// </summary>
        public static bool IsWallCutAtLevel(uint structureSerial, short wallLevel, uint activeStructure, short activeLevel) =>
            activeStructure != 0 && activeStructure == structureSerial && wallLevel > activeLevel;

        private static bool TileWithinBuildingFootprint(BimStructureState structure, int tileX, int tileY, int marginTiles)
        {
            int minX = int.MaxValue;
            int minY = int.MaxValue;
            int maxX = int.MinValue;
            int maxY = int.MinValue;
            foreach (BimCell cell in structure.Cells)
            {
                int cx0 = cell.MinQX / TileQ;
                int cy0 = cell.MinQY / TileQ;
                int cx1 = (cell.MaxQX - 1) / TileQ;
                int cy1 = (cell.MaxQY - 1) / TileQ;
                if (cx0 < minX) minX = cx0;
                if (cy0 < minY) minY = cy0;
                if (cx1 > maxX) maxX = cx1;
                if (cy1 > maxY) maxY = cy1;
            }
            if (minX > maxX)
            {
                return false;
            }
            return tileX >= minX - marginTiles
                && tileX <= maxX + marginTiles
                && tileY >= minY - marginTiles
                && tileY <= maxY + marginTiles;
        }

        /// <summary>
        /// Returns all vertical stair links connected to the cell at the given 3D tile position.
        /// </summary>
        public bool TryGetStairsAt(byte facet, int tileX, int tileY, int tileZ, out List<BimStair> stairs)
        {
            stairs = new List<BimStair>();
            if (!TryFindCellAt(facet, tileX, tileY, tileZ, out BimStructureState structure, out BimCell cell))
            {
                return false;
            }
            foreach (BimStair stair in structure.Stairs.Values)
            {
                if (stair.FromCell == cell.Serial || stair.ToCell == cell.Serial)
                {
                    stairs.Add(stair);
                }
            }
            return stairs.Count > 0;
        }

        private bool TryFindCellAt(byte facet, int tileX, int tileY, int tileZ, out BimStructureState foundStructure, out BimCell foundCell)
        {
            int qx = tileX * TileQ + TileQ / 2;
            int qy = tileY * TileQ + TileQ / 2;
            int zMm = tileZ * 100;
            foundStructure = null;
            foundCell = default;
            bool matched = false;
            int bestFloorZ = int.MinValue;

            foreach (BimStructureState structure in _structures.Values)
            {
                if (structure.Facet != facet)
                {
                    continue;
                }
                foreach (BimCell cell in structure.Cells)
                {
                    if (cell.MinQX <= qx && qx < cell.MaxQX && cell.MinQY <= qy && qy < cell.MaxQY)
                    {
                        bool inSpan = cell.FloorZMm <= zMm;
                        if (!matched || (inSpan && cell.FloorZMm >= bestFloorZ))
                        {
                            foundStructure = structure;
                            foundCell = cell;
                            matched = true;
                            if (inSpan)
                            {
                                bestFloorZ = cell.FloorZMm;
                            }
                        }
                    }
                }
            }
            return matched;
        }
    }
}
