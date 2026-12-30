// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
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

        /// <summary>When the server last said what the air in its rooms is like, in milliseconds.</summary>
        public long AirToldAt { get; set; }

        /// <summary>The Z of a room's floor in the world: the server measures it from the building's origin.</summary>
        public int FloorZ(BimCell cell) => OriginZ + cell.FloorZMm / 100;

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

        /// <summary>
        /// The server tells of smoke and heat every tick while there is any, and says nothing at all
        /// once the rooms are quiet. Air it has not spoken of for this long begins to clear.
        /// </summary>
        public const int AirStaleMs = 1_000;

        /// <summary>Air it has not spoken of for this long is clear.</summary>
        public const int AirClearMs = 3_000;

        /// <summary>How far over the player's floor the top storey is cut: nothing is above it to tell.</summary>
        private const int TopStoreyCutZ = 24;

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
                _roomsRevision++;
            }
        }

        /// <summary>
        /// How much of its smoke and heat <paramref name="structure"/> still shows at
        /// <paramref name="nowMs"/>: all of it while the server speaks of it, none once it has been
        /// silent for <see cref="AirClearMs"/>.
        /// </summary>
        public static float AirLeft(BimStructureState structure, long nowMs)
        {
            long silent = nowMs - structure.AirToldAt;
            return silent <= AirStaleMs ? 1f
                : silent >= AirClearMs ? 0f
                : (AirClearMs - silent) / (float) (AirClearMs - AirStaleMs);
        }

        /// <summary>Forgets the smoke and heat of the buildings whose air has cleared by <paramref name="nowMs"/>.</summary>
        public void ClearStaleAir(long nowMs)
        {
            foreach (BimStructureState structure in _structures.Values)
            {
                if (structure.Atmospheres.Count > 0 && AirLeft(structure, nowMs) <= 0f)
                {
                    structure.Atmospheres.Clear();
                    Revision++;
                }
            }
        }

        public bool TryGet(uint serial, out BimStructureState structure) =>
            _structures.TryGetValue(serial, out structure);

        public bool Apply(BimWireMessage message, long nowMs = 0)
        {
            if (message == null)
            {
                return false;
            }

            bool applied = ApplyInternal(message, nowMs);
            if (applied)
            {
                Revision++;
                if (message.Kind is BimMessageKind.Snapshot or BimMessageKind.StructureRemoved)
                {
                    _roomsRevision++;
                }
            }
            return applied;
        }

        private bool ApplyInternal(BimWireMessage message, long nowMs)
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
                        atm.AirToldAt = nowMs;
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
            StoreyCut cut = CutFor(facet, playerX, playerY, playerZ);
            if (cut.Structure == 0
                || objX < cut.MinX || objX > cut.MaxX || objY < cut.MinY || objY > cut.MaxY)
            {
                return false;
            }

            if (objZ >= cut.CutZ)
            {
                return true;
            }

            if (isRoof && objZ > cut.FloorZ)
            {
                if (!TryFindCellAt(facet, objX, objY, objZ, out BimStructureState objStruct, out BimCell objCell))
                {
                    return true;
                }
                return objStruct.Serial == cut.Structure
                    && (objCell.CutawayGroup == cut.Group || objCell.Level >= cut.Level);
            }

            return false;
        }

        /// <summary>
        /// A number that changes whenever <see cref="ShouldCutObject"/> starts to answer otherwise for a
        /// player standing there, so that what the scene keeps between frames is asked again. Steps
        /// within a storey leave it alone.
        /// </summary>
        public int CutRevision(byte facet, int playerX, int playerY, int playerZ)
        {
            CutFor(facet, playerX, playerY, playerZ);
            return _cutRevision;
        }

        /// <summary>What is cut away for one place to stand; <c>Structure</c> 0 cuts nothing.</summary>
        private readonly record struct StoreyCut(
            uint Structure, ushort Group, short Level, int FloorZ, int CutZ, int MinX, int MinY, int MaxX, int MaxY);

        // Asked for every object of every frame, so the last answer is kept until something moves it.
        private StoreyCut _cut;
        private int _cutRevision;
        private int _roomsRevision;
        private (byte Facet, int X, int Y, int Z, int Rooms)? _cutFrom;

        private StoreyCut CutFor(byte facet, int playerX, int playerY, int playerZ)
        {
            var stand = (facet, playerX, playerY, playerZ, _roomsRevision);
            if (_cutFrom == stand)
            {
                return _cut;
            }
            _cutFrom = stand;

            StoreyCut cut = default;
            if (_structures.Count > 0
                && TryFindCellAt(facet, playerX, playerY, playerZ, out BimStructureState active, out BimCell room))
            {
                cut = CutOf(active, room);
            }
            if (cut != _cut)
            {
                _cut = cut;
                _cutRevision++;
            }
            return _cut;
        }

        /// <summary>
        /// Everything of <paramref name="active"/> from the floor of the next storey up is cut for who
        /// stands in <paramref name="room"/>. Its walls run along the edge of its rooms, so one tile
        /// around them is its too.
        /// </summary>
        private static StoreyCut CutOf(BimStructureState active, BimCell room)
        {
            int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
            int above = int.MaxValue;
            foreach (BimCell cell in active.Cells)
            {
                minX = Math.Min(minX, cell.MinQX / TileQ);
                minY = Math.Min(minY, cell.MinQY / TileQ);
                maxX = Math.Max(maxX, (cell.MaxQX - 1) / TileQ);
                maxY = Math.Max(maxY, (cell.MaxQY - 1) / TileQ);
                if (cell.Level > room.Level)
                {
                    above = Math.Min(above, active.FloorZ(cell));
                }
            }
            int floorZ = active.FloorZ(room);
            return new StoreyCut(
                active.Serial, room.CutawayGroup, room.Level, floorZ,
                above == int.MaxValue ? floorZ + TopStoreyCutZ : above,
                minX - 1, minY - 1, maxX + 1, maxY + 1);
        }

        /// <summary>
        /// Returns <c>true</c> when a BIM wall on <paramref name="wallLevel"/> of
        /// <paramref name="structureSerial"/> should be hidden because the player is inside that
        /// building on a lower storey (<paramref name="activeLevel"/>).
        /// </summary>
        public static bool IsWallCutAtLevel(uint structureSerial, short wallLevel, uint activeStructure, short activeLevel) =>
            activeStructure != 0 && activeStructure == structureSerial && wallLevel > activeLevel;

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
                        int floorZ = structure.FloorZ(cell);
                        bool inSpan = floorZ <= tileZ;
                        if (!matched || (inSpan && floorZ >= bestFloorZ))
                        {
                            foundStructure = structure;
                            foundCell = cell;
                            matched = true;
                            if (inSpan)
                            {
                                bestFloorZ = floorZ;
                            }
                        }
                    }
                }
            }
            return matched;
        }
    }
}
