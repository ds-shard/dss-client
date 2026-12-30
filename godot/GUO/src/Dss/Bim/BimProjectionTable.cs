// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;

namespace GUO.Dss.Bim
{
    /// <summary>Corner junction shapes supported by <c>blueprints/projection.toml</c>.</summary>
    internal enum BimJunctionKind : byte
    {
        I = 0,
        L = 1,
        T = 2,
        X = 3
    }

    /// <summary>Client projection entry for one server assembly id (<c>blueprints/projection.toml</c>).</summary>
    internal readonly struct BimAssemblyVisual
    {
        public ushort AssemblyId { get; }
        public string Name { get; }
        public bool IsRoof { get; }
        public ushort StraightGraphic { get; }
        public ushort CornerGraphic { get; }

        public BimAssemblyVisual(ushort assemblyId, string name, bool isRoof, ushort straightGraphic, ushort cornerGraphic)
        {
            AssemblyId = assemblyId;
            Name = name;
            IsRoof = isRoof;
            StraightGraphic = straightGraphic;
            CornerGraphic = cornerGraphic;
        }
    }

    /// <summary>
    /// Authoritative client projection table matching <c>blueprints/projection.toml</c>
    /// (<c>schema_version = 1</c>): <c>ext_stone_wall = 1</c>, <c>int_timber_partition = 2</c>,
    /// <c>timber_roof = 3</c>.
    /// </summary>
    internal static class BimProjectionTable
    {
        public const int SchemaVersion = 1;
        public const ushort ExtStoneWall = 1;
        public const ushort IntTimberPartition = 2;
        public const ushort TimberRoof = 3;

        private static readonly Dictionary<ushort, BimAssemblyVisual> ById = new()
        {
            [ExtStoneWall] = new BimAssemblyVisual(ExtStoneWall, "ext_stone_wall", false, 0x001A, 0x001B),
            [IntTimberPartition] = new BimAssemblyVisual(IntTimberPartition, "int_timber_partition", false, 0x0007, 0x0008),
            [TimberRoof] = new BimAssemblyVisual(TimberRoof, "timber_roof", true, 0x0597, 0x0597)
        };

        public static bool TryGet(ushort assemblyId, out BimAssemblyVisual visual) =>
            ById.TryGetValue(assemblyId, out visual);

        /// <summary>
        /// Resolves the fallback UO art graphic for a BIM-lite portal according to its kind,
        /// live state, and wall orientation. Returns <c>0</c> when the opening should be left clear
        /// (open archway, open door, breach, or destroyed portal). Open windows keep their sill and
        /// lintel graphic because the server never treats a window as passable (#131).
        /// </summary>
        public static ushort ResolvePortalGraphic(BimPortalKind kind, BimPortalState state, bool horizontal)
        {
            if (kind == BimPortalKind.Archway || kind == BimPortalKind.Breach
                || state == BimPortalState.Destroyed)
            {
                return 0;
            }

            if (kind == BimPortalKind.Window)
            {
                return horizontal ? (ushort) 0x001E : (ushort) 0x001F;
            }

            if (state == BimPortalState.Open)
            {
                return 0;
            }

            // Closed / Locked / Barricaded door leaf (swap with 88x88 sprite atlas when ready).
            return horizontal ? (ushort) 0x06A5 : (ushort) 0x06A7;
        }

        /// <summary>
        /// UO art graphic for a tile of a wall that has come down, whatever it was of: one of the four
        /// low ruined walls that dss itself builds ruins of (<c>RUINS</c> in its palette), so that a
        /// row of them does not repeat. They stand in the way, as what is left of the wall does.
        /// </summary>
        public static ushort ResolveFallenGraphic(int tileX, int tileY) =>
            (ushort) (0x0277 + ((tileX + tileY) & 3));

        /// <summary>Fallback UO art graphic for vertical stair links (<c>StairsSync</c>).</summary>
        public static ushort ResolveStairGraphic(bool ascending) =>
            ascending ? (ushort) 0x0721 : (ushort) 0x0722;

        /// <summary>Optional 88x88 isometric sprite asset override for an assembly + junction shape.</summary>
        private static readonly Dictionary<(ushort AssemblyId, BimJunctionKind Junction), string> SpriteOverrides88 = new();

        public static void RegisterSpriteOverride(ushort assemblyId, BimJunctionKind junction, string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath))
            {
                SpriteOverrides88.Remove((assemblyId, junction));
                return;
            }
            SpriteOverrides88[(assemblyId, junction)] = assetPath;
        }

        public static bool TryGetSpriteOverride(ushort assemblyId, BimJunctionKind junction, out string assetPath) =>
            SpriteOverrides88.TryGetValue((assemblyId, junction), out assetPath);

        /// <summary>
        /// Classifies a wall vertex from its 4-way cardinal incidence mask
        /// (bit 0 = N, bit 1 = E, bit 2 = S, bit 3 = W) into <c>I</c>, <c>L</c>, <c>T</c>, or <c>X</c>.
        /// </summary>
        public static BimJunctionKind ClassifyJunction(byte cardinalMask)
        {
            int count = ((cardinalMask >> 0) & 1)
                + ((cardinalMask >> 1) & 1)
                + ((cardinalMask >> 2) & 1)
                + ((cardinalMask >> 3) & 1);

            if (count >= 4)
            {
                return BimJunctionKind.X;
            }

            if (count == 3)
            {
                return BimJunctionKind.T;
            }

            if (count == 2)
            {
                bool straight = cardinalMask == 0b0101 || cardinalMask == 0b1010;
                return straight ? BimJunctionKind.I : BimJunctionKind.L;
            }

            return BimJunctionKind.I;
        }
    }
}
