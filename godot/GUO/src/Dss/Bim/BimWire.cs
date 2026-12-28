// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using GUO.IO;

namespace GUO.Dss.Bim
{
    internal enum BimEnclosure : byte
    {
        Indoor = 0,
        SemiOpen = 1,
        Outdoor = 2
    }

    internal enum BimPortalKind : byte
    {
        Door = 0,
        Window = 1,
        Archway = 2,
        Breach = 3
    }

    internal enum BimPortalState : byte
    {
        Open = 0,
        Closed = 1,
        Locked = 2,
        Barricaded = 3,
        Destroyed = 4
    }

    internal enum BimMessageKind : byte
    {
        Snapshot = 0x01,
        PortalState = 0x02,
        WallBreach = 0x03,
        WallRepaired = 0x04,
        StructureRemoved = 0x05,
        CellAtmosphere = 0x06,
        StairsSync = 0x07
    }

    internal readonly struct BimCell
    {
        public uint Serial { get; }
        public short Level { get; }
        public int MinQX { get; }
        public int MinQY { get; }
        public int MaxQX { get; }
        public int MaxQY { get; }
        public int FloorZMm { get; }
        public BimEnclosure Enclosure { get; }
        public bool Playable { get; }
        public ushort CutawayGroup { get; }

        public BimCell(uint serial, short level, int minQX, int minQY, int maxQX, int maxQY, int floorZMm, BimEnclosure enclosure, bool playable, ushort cutawayGroup)
        {
            Serial = serial;
            Level = level;
            MinQX = minQX;
            MinQY = minQY;
            MaxQX = maxQX;
            MaxQY = maxQY;
            FloorZMm = floorZMm;
            Enclosure = enclosure;
            Playable = playable;
            CutawayGroup = cutawayGroup;
        }
    }

    internal sealed class BimWall
    {
        public uint Serial { get; }
        public short Level { get; }
        public int P0QX { get; }
        public int P0QY { get; }
        public int P1QX { get; }
        public int P1QY { get; }
        public ushort ThicknessMm { get; }
        public uint HeightMm { get; }
        public ushort Assembly { get; }
        public uint Hp { get; set; }
        public uint MaxHp { get; }

        public BimWall(uint serial, short level, int p0QX, int p0QY, int p1QX, int p1QY, ushort thicknessMm, uint heightMm, ushort assembly, uint hp, uint maxHp)
        {
            Serial = serial;
            Level = level;
            P0QX = p0QX;
            P0QY = p0QY;
            P1QX = p1QX;
            P1QY = p1QY;
            ThicknessMm = thicknessMm;
            HeightMm = heightMm;
            Assembly = assembly;
            Hp = hp;
            MaxHp = maxHp;
        }
    }

    internal sealed class BimPortal
    {
        public uint Serial { get; }
        public uint Wall { get; }
        public ushort OffsetQ { get; }
        public ushort WidthQ { get; }
        public ushort SillMm { get; }
        public ushort HeadMm { get; }
        public BimPortalKind Kind { get; }
        public BimPortalState State { get; set; }

        public BimPortal(uint serial, uint wall, ushort offsetQ, ushort widthQ, ushort sillMm, ushort headMm, BimPortalKind kind, BimPortalState state)
        {
            Serial = serial;
            Wall = wall;
            OffsetQ = offsetQ;
            WidthQ = widthQ;
            SillMm = sillMm;
            HeadMm = headMm;
            Kind = kind;
            State = state;
        }
    }

    internal readonly struct BimCellAtmosphere
    {
        public uint Cell { get; }
        public uint Smoke { get; }
        public int HeatMilliC { get; }

        public BimCellAtmosphere(uint cell, uint smoke, int heatMilliC)
        {
            Cell = cell;
            Smoke = smoke;
            HeatMilliC = heatMilliC;
        }
    }

    internal readonly struct BimStair
    {
        public uint Serial { get; }
        public uint FromCell { get; }
        public uint ToCell { get; }
        public ushort WidthQ { get; }
        public uint ClearHeightMm { get; }

        public BimStair(uint serial, uint fromCell, uint toCell, ushort widthQ, uint clearHeightMm)
        {
            Serial = serial;
            FromCell = fromCell;
            ToCell = toCell;
            WidthQ = widthQ;
            ClearHeightMm = clearHeightMm;
        }
    }

    internal sealed class BimWireMessage
    {
        public BimMessageKind Kind { get; init; }
        public uint StructureSerial { get; init; }
        public byte Facet { get; init; }
        public ushort OriginX { get; init; }
        public ushort OriginY { get; init; }
        public sbyte OriginZ { get; init; }
        public byte Rotation { get; init; }
        public List<BimCell> Cells { get; init; }
        public List<BimWall> Walls { get; init; }
        public List<BimPortal> Portals { get; init; }
        public uint PortalSerial { get; init; }
        public BimPortalState PortalState { get; init; }
        public uint WallSerial { get; init; }
        public uint WallHp { get; init; }
        public BimPortal Breach { get; init; }
        public List<uint> RemovedBreaches { get; init; }
        public List<BimCellAtmosphere> Atmospheres { get; init; }
        public List<BimStair> Stairs { get; init; }
    }

    /// <summary>
    /// Wire decoder for <c>0xBF 0x4E5B</c> BIM-lite structure packets (dss RFC-0065 §5).
    /// Engine-free so <c>tools/dss_tests</c> verifies parity directly against <c>uo-protocol</c>.
    /// </summary>
    internal static partial class BimWire
    {
        public const ushort Subcommand = 0x4E5B;
        public const int MaxCells = 256;
        public const int MaxWalls = 512;
        public const int MaxPortals = 512;
        public const int MaxRemovedBreaches = 64;

        private const int CellBytes = 30;
        private const int WallBytes = 36;
        private const int PortalBytes = 18;
        private const int AtmosphereBytes = 12;
        private const int StairBytes = 18;

        public static bool TryRead(ref StackDataReader p, out BimWireMessage message)
        {
            message = null;
            if (p.Remaining < 1)
            {
                return false;
            }

            byte kindByte = p.ReadUInt8();
            switch ((BimMessageKind) kindByte)
            {
                case BimMessageKind.Snapshot:
                    return TryReadSnapshot(ref p, out message);

                case BimMessageKind.PortalState:
                {
                    if (p.Remaining != 9)
                    {
                        return false;
                    }
                    uint structure = p.ReadUInt32BE();
                    uint portal = p.ReadUInt32BE();
                    byte stateByte = p.ReadUInt8();
                    if (stateByte > (byte) BimPortalState.Destroyed)
                    {
                        return false;
                    }
                    message = new BimWireMessage
                    {
                        Kind = BimMessageKind.PortalState,
                        StructureSerial = structure,
                        PortalSerial = portal,
                        PortalState = (BimPortalState) stateByte
                    };
                    return true;
                }

                case BimMessageKind.WallBreach:
                {
                    if (p.Remaining < 13)
                    {
                        return false;
                    }
                    uint structure = p.ReadUInt32BE();
                    uint wall = p.ReadUInt32BE();
                    uint hp = p.ReadUInt32BE();
                    byte hasBreach = p.ReadUInt8();
                    if (hasBreach > 1)
                    {
                        return false;
                    }
                    BimPortal breach = null;
                    if (hasBreach == 1)
                    {
                        if (!TryReadPortal(ref p, out breach))
                        {
                            return false;
                        }
                    }
                    if (p.Remaining != 0)
                    {
                        return false;
                    }
                    message = new BimWireMessage
                    {
                        Kind = BimMessageKind.WallBreach,
                        StructureSerial = structure,
                        WallSerial = wall,
                        WallHp = hp,
                        Breach = breach
                    };
                    return true;
                }

                case BimMessageKind.WallRepaired:
                {
                    if (p.Remaining < 14)
                    {
                        return false;
                    }
                    uint structure = p.ReadUInt32BE();
                    uint wall = p.ReadUInt32BE();
                    uint hp = p.ReadUInt32BE();
                    ushort count = p.ReadUInt16BE();
                    if (count > MaxRemovedBreaches || p.Remaining != count * 4)
                    {
                        return false;
                    }
                    var removed = new List<uint>(count);
                    for (int i = 0; i < count; i++)
                    {
                        removed.Add(p.ReadUInt32BE());
                    }
                    message = new BimWireMessage
                    {
                        Kind = BimMessageKind.WallRepaired,
                        StructureSerial = structure,
                        WallSerial = wall,
                        WallHp = hp,
                        RemovedBreaches = removed
                    };
                    return true;
                }

                case BimMessageKind.StructureRemoved:
                {
                    if (p.Remaining != 4)
                    {
                        return false;
                    }
                    message = new BimWireMessage
                    {
                        Kind = BimMessageKind.StructureRemoved,
                        StructureSerial = p.ReadUInt32BE()
                    };
                    return true;
                }

                case BimMessageKind.CellAtmosphere:
                {
                    if (p.Remaining < 6)
                    {
                        return false;
                    }
                    uint structure = p.ReadUInt32BE();
                    ushort count = p.ReadUInt16BE();
                    if (count > MaxCells || p.Remaining != count * AtmosphereBytes)
                    {
                        return false;
                    }
                    var list = new List<BimCellAtmosphere>(count);
                    for (int i = 0; i < count; i++)
                    {
                        uint cell = p.ReadUInt32BE();
                        uint smoke = p.ReadUInt32BE();
                        int heatMilliC = p.ReadInt32BE();
                        list.Add(new BimCellAtmosphere(cell, smoke, heatMilliC));
                    }
                    message = new BimWireMessage
                    {
                        Kind = BimMessageKind.CellAtmosphere,
                        StructureSerial = structure,
                        Atmospheres = list
                    };
                    return true;
                }

                case BimMessageKind.StairsSync:
                {
                    if (p.Remaining < 6)
                    {
                        return false;
                    }
                    uint structure = p.ReadUInt32BE();
                    ushort count = p.ReadUInt16BE();
                    if (count > MaxPortals || p.Remaining != count * StairBytes)
                    {
                        return false;
                    }
                    var list = new List<BimStair>(count);
                    for (int i = 0; i < count; i++)
                    {
                        uint stairSerial = p.ReadUInt32BE();
                        uint fromCell = p.ReadUInt32BE();
                        uint toCell = p.ReadUInt32BE();
                        ushort widthQ = p.ReadUInt16BE();
                        uint clearHeightMm = p.ReadUInt32BE();
                        list.Add(new BimStair(stairSerial, fromCell, toCell, widthQ, clearHeightMm));
                    }
                    message = new BimWireMessage
                    {
                        Kind = BimMessageKind.StairsSync,
                        StructureSerial = structure,
                        Stairs = list
                    };
                    return true;
                }

                default:
                    return false;
            }
        }

        private static bool TryReadSnapshot(ref StackDataReader p, out BimWireMessage message)
        {
            message = null;
            if (p.Remaining < 12)
            {
                return false;
            }
            uint serial = p.ReadUInt32BE();
            byte facet = p.ReadUInt8();
            ushort originX = p.ReadUInt16BE();
            ushort originY = p.ReadUInt16BE();
            sbyte originZ = p.ReadInt8();
            byte rotation = p.ReadUInt8();
            if (rotation > 3)
            {
                return false;
            }

            ushort cellCount = p.ReadUInt16BE();
            if (cellCount > MaxCells || p.Remaining < cellCount * CellBytes + 2)
            {
                return false;
            }
            var cells = new List<BimCell>(cellCount);
            for (int i = 0; i < cellCount; i++)
            {
                uint cSerial = p.ReadUInt32BE();
                short level = p.ReadInt16BE();
                int minQX = p.ReadInt32BE();
                int minQY = p.ReadInt32BE();
                int maxQX = p.ReadInt32BE();
                int maxQY = p.ReadInt32BE();
                int floorZMm = p.ReadInt32BE();
                byte enc = p.ReadUInt8();
                byte playable = p.ReadUInt8();
                ushort cutaway = p.ReadUInt16BE();
                if (enc > (byte) BimEnclosure.Outdoor || playable > 1)
                {
                    return false;
                }
                cells.Add(new BimCell(cSerial, level, minQX, minQY, maxQX, maxQY, floorZMm, (BimEnclosure) enc, playable == 1, cutaway));
            }

            ushort wallCount = p.ReadUInt16BE();
            if (wallCount > MaxWalls || p.Remaining < wallCount * WallBytes + 2)
            {
                return false;
            }
            var walls = new List<BimWall>(wallCount);
            for (int i = 0; i < wallCount; i++)
            {
                walls.Add(new BimWall(
                    p.ReadUInt32BE(),
                    p.ReadInt16BE(),
                    p.ReadInt32BE(),
                    p.ReadInt32BE(),
                    p.ReadInt32BE(),
                    p.ReadInt32BE(),
                    p.ReadUInt16BE(),
                    p.ReadUInt32BE(),
                    p.ReadUInt16BE(),
                    p.ReadUInt32BE(),
                    p.ReadUInt32BE()
                ));
            }

            ushort portalCount = p.ReadUInt16BE();
            if (portalCount > MaxPortals || p.Remaining != portalCount * PortalBytes)
            {
                return false;
            }
            var portals = new List<BimPortal>(portalCount);
            for (int i = 0; i < portalCount; i++)
            {
                if (!TryReadPortal(ref p, out BimPortal portal))
                {
                    return false;
                }
                portals.Add(portal);
            }

            message = new BimWireMessage
            {
                Kind = BimMessageKind.Snapshot,
                StructureSerial = serial,
                Facet = facet,
                OriginX = originX,
                OriginY = originY,
                OriginZ = originZ,
                Rotation = rotation,
                Cells = cells,
                Walls = walls,
                Portals = portals
            };
            return true;
        }

        private static bool TryReadPortal(ref StackDataReader p, out BimPortal portal)
        {
            portal = null;
            if (p.Remaining < PortalBytes)
            {
                return false;
            }
            uint serial = p.ReadUInt32BE();
            uint wall = p.ReadUInt32BE();
            ushort offsetQ = p.ReadUInt16BE();
            ushort widthQ = p.ReadUInt16BE();
            ushort sillMm = p.ReadUInt16BE();
            ushort headMm = p.ReadUInt16BE();
            byte kind = p.ReadUInt8();
            byte state = p.ReadUInt8();
            if (kind > (byte) BimPortalKind.Breach || state > (byte) BimPortalState.Destroyed)
            {
                return false;
            }
            portal = new BimPortal(serial, wall, offsetQ, widthQ, sillMm, headMm, (BimPortalKind) kind, (BimPortalState) state);
            return true;
        }
    }
}
