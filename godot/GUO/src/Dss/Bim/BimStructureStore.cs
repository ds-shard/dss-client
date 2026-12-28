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

        public void Clear() => _structures.Clear();

        public bool TryGet(uint serial, out BimStructureState structure) =>
            _structures.TryGetValue(serial, out structure);

        public bool Apply(BimWireMessage message)
        {
            if (message == null)
            {
                return false;
            }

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
            int qx = tileX * TileQ + TileQ / 2;
            int qy = tileY * TileQ + TileQ / 2;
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
                        structureSerial = structure.Serial;
                        cutawayGroup = cell.CutawayGroup;
                        return true;
                    }
                }
            }
            structureSerial = 0;
            cutawayGroup = 0;
            return false;
        }
    }
}
