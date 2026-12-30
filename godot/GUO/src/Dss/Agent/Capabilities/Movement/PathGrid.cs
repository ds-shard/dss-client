// SPDX-License-Identifier: BSD-2-Clause

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using GUO.Assets;
using GUO.Configuration;
using GUO.Game;
using GUO.Game.Data;
using GUO.Game.GameObjects;
using GUO.Game.Managers;
using GUO.Game.Movement;
using GUO.Compat;
using Uohd.Movement;
using Uohd.WorldModels;

namespace GUO.Dss.Agent.Capabilities
{
    /// <summary>
    /// A copy of the map the planner can read from any thread.
    ///
    /// Route planning used to run on the game thread because every walkability question went to
    /// the live world - chunk tiles, the item list, the player's own Pathfinder - and only the game
    /// thread may touch those. That put a 60,000-node search on the frame loop: sliced into 50ms
    /// pieces so nothing froze outright, but 48 stretched frames in a row against an unreachable
    /// target (measured 2026-09-10, a fenced spawn pen). This class is what lets the search leave
    /// the frame: the game thread copies each chunk's tile objects into plain structs once
    /// (<see cref="Fill"/>), and the search reads the copies.
    ///
    /// What is copied is what the shared client movement solver
    /// (<see cref="ClientSurfaceSolver.EvaluateStep{TSource,TFootprints}"/>) inspects over
    /// <see cref="IColumnSource"/> - land, statics, items, house multis, mobiles, and the tiledata
    /// flags of each - so <see cref="Walkability"/> calls the exact same solver as
    /// <see cref="Pathfinder"/> over this snapshot instead of maintaining a private copy. This
    /// eliminates silent rule drift between agent planning and client walking while keeping route
    /// search off the game thread.
    ///
    /// Two layers, because they change on different clocks. Land and statics are build-time data
    /// (map0.mul / statics0.mul): a chunk's copy is made once, on the game thread, and kept, so a
    /// plan over ground already copied costs the game thread nothing for it. Only a shard that
    /// sends its land (<c>UltimaLive.cs</c>) changes it, and says so (<see cref="Forget"/>). Items, mobiles and house pieces do change, so they are not cached
    /// here at all: <see cref="DynamicSnapshot"/> copies them per plan straight out of the world's
    /// own lists (World.Items, World.Mobiles, HouseManager), which needs no chunk to be loaded and
    /// costs one linear pass over what the client tracks (~2,200 items in a town, well under a
    /// millisecond). Doors are handled per plan by <see cref="GridPathfinder.DoorIndex"/> as before.
    /// </summary>
    internal static class PathGrid
    {
        /// <summary>Everything the walkability port needs to know about one object on a tile.</summary>
        public readonly struct TileObj
        {
            public const byte KIND_LAND = 0, KIND_STATIC = 1, KIND_ITEM = 2, KIND_MULTI = 3, KIND_MOBILE = 4;

            public const ushort TD_IMPASSABLE = 1, TD_SURFACE = 2, TD_BRIDGE = 4, TD_WET = 8,
                                TD_NO_DIAGONAL = 16, TD_DOOR = 32, TD_INTERNAL = 64;

            public const ushort F_IS_MULTI = 1, F_IS_LOCKED = 2, F_CUSTOM = 4, F_GENERIC_INTERNAL = 8,
                                F_IGNORE_IN_RENDER = 16, F_HOUSE_PREVIEW = 32, F_MOB_DEAD = 64,
                                F_MOB_IGNORE_CHARS = 128, F_LAND_STRETCHED = 256;

            public TileObj(byte kind, ushort graphic, sbyte z, ushort tdFlags, byte height, byte weight,
                           ushort flags, sbyte landMinZ, sbyte landAvgZ, int yRight, int yBottom, int yLeft)
            {
                Kind = kind;
                Graphic = graphic;
                Z = z;
                TdFlags = tdFlags;
                Height = height;
                Weight = weight;
                Flags = flags;
                LandMinZ = landMinZ;
                LandAvgZ = landAvgZ;
                YRight = yRight;
                YBottom = yBottom;
                YLeft = yLeft;
            }

            public readonly byte Kind;
            public readonly ushort Graphic;
            public readonly sbyte Z;
            public readonly ushort TdFlags;
            public readonly byte Height;
            public readonly byte Weight;
            public readonly ushort Flags;
            public readonly sbyte LandMinZ;
            public readonly sbyte LandAvgZ;
            public readonly int YRight, YBottom, YLeft;

            public bool Has(ushort td) => (TdFlags & td) != 0;
            public bool Is(ushort f) => (Flags & f) != 0;
        }

        private static readonly ConcurrentDictionary<long, TileObj[][]> _static = new();
        private static readonly TileObj[] _empty = Array.Empty<TileObj>();

        public static long ChunkKey(int map, int cx, int cy) => ((long)map << 40) | ((long)cx << 20) | (uint)cy;

        /// <summary>
        /// The land and statics on tile (x, y) of map <paramref name="map"/>, or null when that
        /// chunk has not been copied yet. A null means "ask the game thread to <see cref="Fill"/>
        /// it", never "blocked". Any thread.
        /// </summary>
        public static TileObj[] TryGetStatic(int map, int x, int y)
        {
            if (x < 0 || y < 0)
            {
                return _empty;
            }

            return _static.TryGetValue(ChunkKey(map, x >> 3, y >> 3), out var tiles)
                ? tiles[(x & 7) | ((y & 7) << 3)]
                : null;
        }

        /// <summary>True when the chunk holding (x, y) has been copied. Any thread.</summary>
        public static bool IsResident(int map, int x, int y) =>
            x < 0 || y < 0 || _static.ContainsKey(ChunkKey(map, x >> 3, y >> 3));

        /// <summary>
        /// Drops the copies a new block of land or statics makes wrong: its own, and those around
        /// it, whose edges slope to it. The next plan copies them again. Any thread.
        /// </summary>
        public static void Forget(int map, int cx, int cy)
        {
            for (int x = cx - 1; x <= cx + 1; x++)
            {
                for (int y = cy - 1; y <= cy + 1; y++)
                {
                    if (x >= 0 && y >= 0)
                    {
                        _static.TryRemove(ChunkKey(map, x, y), out _);
                    }
                }
            }
        }

        /// <summary>Drops every copy. Any thread. Not needed on a map change - the key carries the map.</summary>
        public static void Clear() => _static.Clear();

        /// <summary>How many chunks are copied, for diagnostics.</summary>
        public static int ChunkCount => _static.Count;

        /// <summary>
        /// Copies one chunk's land and statics out of the live world. Game thread only. Loads the
        /// chunk if it is not resident - the one moment planning still costs the game thread a
        /// disk read, and it happens once per chunk per session. A no-op for a chunk already copied.
        /// </summary>
        public static void Fill(World world, int cx, int cy)
        {
            var map = world?.Map;

            if (map == null)
            {
                return;
            }

            long key = ChunkKey(map.Index, cx, cy);

            if (_static.ContainsKey(key))
            {
                return;
            }

            var chunk = map.GetChunk2(cx, cy, true);
            var tiles = new TileObj[64][];
            var scratch = new List<TileObj>(16);

            for (int ty = 0; ty < 8; ty++)
            {
                for (int tx = 0; tx < 8; tx++)
                {
                    scratch.Clear();

                    if (chunk != null && !chunk.IsDestroyed)
                    {
                        for (var obj = chunk.GetHeadObject(tx, ty); obj != null; obj = obj.TNext)
                        {
                            if (obj is Land or Static && TryCopy(obj, out var copy))
                            {
                                scratch.Add(copy);
                            }
                        }
                    }

                    tiles[tx | (ty << 3)] = scratch.Count == 0 ? _empty : scratch.ToArray();
                }
            }

            _static[key] = tiles;
        }

        /// <summary>Fills every chunk a 3x3 tile neighbourhood of (x, y) touches. Game thread only.</summary>
        public static void FillAround(World world, int x, int y)
        {
            int minCx = Math.Max(0, (x - 1) >> 3), maxCx = (x + 1) >> 3;
            int minCy = Math.Max(0, (y - 1) >> 3), maxCy = (y + 1) >> 3;

            for (int cx = minCx; cx <= maxCx; cx++)
            {
                for (int cy = minCy; cy <= maxCy; cy++)
                {
                    Fill(world, cx, cy);
                }
            }
        }

        /// <summary>
        /// Everything on the map that moves, copied once per plan on the game thread: items
        /// (including multi items), mobiles (the player included - the engine's tile walk includes
        /// it too), and every house component. Keyed by tile. Any thread may read it afterwards.
        /// </summary>
        public sealed class DynamicSnapshot
        {
            private readonly Dictionary<int, List<TileObj>> _byTile = new();
            private static readonly TileObj[] _none = Array.Empty<TileObj>();

            public static int TileKey(int x, int y) => (x << 16) | (y & 0xFFFF);

            /// <summary>Game thread only.</summary>
            public static DynamicSnapshot Capture(World world)
            {
                var snap = new DynamicSnapshot();

                foreach (var item in world.Items.Values)
                {
                    if (!item.IsDestroyed && item.OnGround && TryCopy(item, out var copy))
                    {
                        snap.Add(item.X, item.Y, copy);
                    }
                }

                foreach (var mobile in world.Mobiles.Values)
                {
                    if (!mobile.IsDestroyed && !Sight.SightFades.Lost(mobile.Serial) && TryCopy(mobile, out var copy))
                    {
                        snap.Add(mobile.X, mobile.Y, copy);
                    }
                }

                if (world.HouseManager != null)
                {
                    foreach (var house in world.HouseManager.Houses)
                    {
                        foreach (var multi in house.Components)
                        {
                            if (!multi.IsDestroyed && TryCopy(multi, out var copy))
                            {
                                snap.Add(multi.X, multi.Y, copy);
                            }
                        }
                    }
                }

                return snap;
            }

            private void Add(int x, int y, in TileObj obj)
            {
                int key = TileKey(x, y);

                if (!_byTile.TryGetValue(key, out var list))
                {
                    list = new List<TileObj>(2);
                    _byTile[key] = list;
                }

                list.Add(obj);
            }

            public ReadOnlySpan<TileObj> At(int x, int y) =>
                _byTile.TryGetValue(TileKey(x, y), out var list)
                    ? System.Runtime.InteropServices.CollectionsMarshal.AsSpan(list)
                    : _none;
        }

        private static bool TryCopy(GameObject obj, out TileObj copy)
        {
            copy = default;

            switch (obj)
            {
                case Land land:
                {
                    ref var td = ref land.TileData;
                    ushort f = 0;

                    if (td.IsImpassable) f |= TileObj.TD_IMPASSABLE;
                    if (td.IsWet) f |= TileObj.TD_WET;
                    if (td.IsNoDiagonal) f |= TileObj.TD_NO_DIAGONAL;

                    copy = new TileObj(TileObj.KIND_LAND, land.Graphic, land.Z, f, 0, 0,
                        land.IsStretched ? TileObj.F_LAND_STRETCHED : (ushort)0,
                        land.MinZ, land.AverageZ,
                        land.YOffsets.Right, land.YOffsets.Bottom, land.YOffsets.Left);

                    return true;
                }

                case GameEffect:
                    return false;

                case Mobile mobile:
                {
                    ushort f = 0;

                    if (mobile.IsDead) f |= TileObj.F_MOB_DEAD;
                    if (mobile.IgnoreCharacters) f |= TileObj.F_MOB_IGNORE_CHARS;

                    copy = new TileObj(TileObj.KIND_MOBILE, mobile.Graphic, mobile.Z, 0, 0, 0, f, 0, 0, 0, 0, 0);

                    return true;
                }

                case Static st:
                    copy = new TileObj(TileObj.KIND_STATIC, st.Graphic, st.Z, TdFlags(ref st.ItemData),
                        st.ItemData.Height, (byte)Math.Min(255, (int)st.ItemData.Weight), 0, 0, 0, 0, 0, 0);

                    return true;

                case Multi multi:
                {
                    ushort f = 0;

                    if (multi.IsCustom) f |= TileObj.F_CUSTOM;
                    if ((multi.State & CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_GENERIC_INTERNAL) != 0) f |= TileObj.F_GENERIC_INTERNAL;
                    if ((multi.State & CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_IGNORE_IN_RENDER) != 0) f |= TileObj.F_IGNORE_IN_RENDER;
                    if (multi.IsHousePreview) f |= TileObj.F_HOUSE_PREVIEW;

                    copy = new TileObj(TileObj.KIND_MULTI, multi.Graphic, multi.Z, TdFlags(ref multi.ItemData),
                        multi.ItemData.Height, (byte)Math.Min(255, (int)multi.ItemData.Weight), f, 0, 0, 0, 0, 0);

                    return true;
                }

                case Item item:
                {
                    if (item.IsDestroyed)
                    {
                        return false;
                    }

                    // The engine reads a multi item's flags through its MultiGraphic, not its own.
                    ushort graphic = item.IsMulti ? item.MultiGraphic : item.Graphic;
                    ref var td = ref Client.Game.UO.FileManager.TileData.StaticData[graphic];
                    ushort f = 0;

                    if (item.IsMulti) f |= TileObj.F_IS_MULTI;
                    if (item.IsLocked) f |= TileObj.F_IS_LOCKED;

                    copy = new TileObj(TileObj.KIND_ITEM, graphic, item.Z, TdFlags(ref td),
                        td.Height, (byte)Math.Min(255, (int)td.Weight), f, 0, 0, 0, 0, 0);

                    return true;
                }

                default:
                    return false;
            }
        }

        private static ushort TdFlags(ref StaticTiles td)
        {
            ushort f = 0;

            if (td.IsImpassable) f |= TileObj.TD_IMPASSABLE;
            if (td.IsSurface) f |= TileObj.TD_SURFACE;
            if (td.IsBridge) f |= TileObj.TD_BRIDGE;
            if (td.IsWet) f |= TileObj.TD_WET;
            if (td.IsNoDiagonal) f |= TileObj.TD_NO_DIAGONAL;
            if (td.IsDoor) f |= TileObj.TD_DOOR;
            if (td.IsInternal) f |= TileObj.TD_INTERNAL;

            return f;
        }
    }

    /// <summary>
    /// The player-side facts <see cref="Pathfinder.CalculateNewZ"/> consults, captured once per
    /// plan on the game thread so the search can run without it.
    /// </summary>
    internal readonly struct PlanContext
    {
        public const int PSS_NORMAL = 0, PSS_DEAD_OR_GM = 1, PSS_ON_SEA_HORSE = 2, PSS_FLYING = 3;

        public readonly int StepState;
        public readonly bool IgnoreGameCharacters;
        public readonly bool IsGM;
        public readonly bool SmoothDoors;
        public readonly bool InCustomHouse;
        public readonly Rectangle CustomHouseRect;
        public readonly int PlayerX, PlayerY;
        public readonly sbyte PlayerZ;
        public readonly int Map;

        private PlanContext(int stepState, bool ignoreChars, bool isGM, bool smoothDoors, bool inHouse,
                            Rectangle rect, int px, int py, sbyte pz, int map)
        {
            Map = map;
            StepState = stepState;
            IgnoreGameCharacters = ignoreChars;
            IsGM = isGM;
            SmoothDoors = smoothDoors;
            InCustomHouse = inHouse;
            CustomHouseRect = rect;
            PlayerX = px;
            PlayerY = py;
            PlayerZ = pz;
        }

        /// <summary>Game thread only. Mirrors the capability facts captured by Pathfinder.</summary>
        public static PlanContext Capture(World world)
        {
            var p = world.Player;
            int stepState = PSS_NORMAL;

            if (p.IsDead || p.Graphic == 0x03DB)
            {
                stepState = PSS_DEAD_OR_GM;
            }
            else if (p.IsGargoyle && p.IsFlying)
            {
                stepState = PSS_FLYING;
            }
            else
            {
                var mount = p.FindItemByLayer(Layer.Mount);

                if (mount != null && mount.Graphic == 0x3EB3)
                {
                    stepState = PSS_ON_SEA_HORSE;
                }
            }

            var profile = ProfileManager.CurrentProfile;

            bool ignoreChars = (profile?.IgnoreStaminaCheck ?? false) || stepState == PSS_DEAD_OR_GM ||
                               p.IgnoreCharacters || !(p.Stamina < p.StaminaMax && world.Map.Index == 0);

            bool inHouse = world.CustomHouseManager != null;
            var rect = inHouse
                ? new Rectangle(world.CustomHouseManager.StartPos.X, world.CustomHouseManager.StartPos.Y,
                                world.CustomHouseManager.EndPos.X, world.CustomHouseManager.EndPos.Y)
                : Rectangle.Empty;

            return new PlanContext(stepState, ignoreChars, p.Graphic == 0x03DB,
                profile?.SmoothDoors ?? false, inHouse, rect, p.X, p.Y, p.Z, world.Map.Index);
        }
    }

    /// <summary>
    /// Runs the shared <see cref="ClientSurfaceSolver.EvaluateStep{TSource,TFootprints}"/> over
    /// <see cref="PathGrid"/>'s immutable static/dynamic snapshots so agent planning shares the
    /// exact same walkability rules as <see cref="Pathfinder"/> on a stock connection without
    /// touching live world state. Any thread.
    /// </summary>
    internal static class Walkability
    {
        public enum Probe
        {
            Ok,
            Blocked,
            /// <summary>A chunk the answer depends on is not copied; fill it and ask again.</summary>
            Missing
        }

        [ThreadStatic] private static ClientSurfaceWorkspace _workspace;

        private struct EmptyFootprints : IFootprintSource
        {
            public int WalkOverhangTiles => 0;
            public bool ModelsLoaded => false;
            public bool TryGetModel(int graphic, out CompiledWorldModel model)
            {
                model = null;
                return false;
            }
            public uint[] GetCollisionRows(int graphic) => null;
        }

        private struct PathGridColumnSource : IColumnSource
        {
            private readonly int _map;
            private readonly PathGrid.DynamicSnapshot _dyn;
            private readonly bool _deadOrGm;
            private readonly bool _gm;
            private readonly bool _houseEditing;
            public bool MissingChunk;

            public PathGridColumnSource(int map, PathGrid.DynamicSnapshot dyn, bool deadOrGm, bool gm, bool houseEditing)
            {
                _map = map;
                _dyn = dyn;
                _deadOrGm = deadOrGm;
                _gm = gm;
                _houseEditing = houseEditing;
                MissingChunk = false;
            }

            public bool TryGetColumn(int x, int y, out TileColumn column)
            {
                PathGrid.TileObj[] statics = PathGrid.TryGetStatic(_map, x, y);
                if (statics == null)
                {
                    MissingChunk = true;
                    column = default;
                    return false;
                }

                for (int i = 0; i < statics.Length; i++)
                {
                    ref readonly PathGrid.TileObj o = ref statics[i];
                    if (o.Kind != PathGrid.TileObj.KIND_LAND)
                        continue;

                    LandFlags flags = LandFlags.Available | LandFlags.HasLand;
                    if (ClientColumnSource.IsIgnoredLand(o.Graphic)) flags |= LandFlags.Ignored;
                    if (o.Is(PathGrid.TileObj.F_LAND_STRETCHED)) flags |= LandFlags.Stretched;
                    if (o.Has(PathGrid.TileObj.TD_IMPASSABLE)) flags |= LandFlags.Impassable;
                    if (o.Has(PathGrid.TileObj.TD_WET)) flags |= LandFlags.Wet;
                    if (o.Has(PathGrid.TileObj.TD_NO_DIAGONAL)) flags |= LandFlags.NoDiagonal;

                    int right = o.YRight >> 2;
                    int bottom = o.YBottom >> 2;
                    int left = o.YLeft >> 2;
                    int top = Math.Max(Math.Max(o.Z, right), Math.Max(bottom, left));
                    column = new TileColumn(x, y, flags, o.Graphic, o.Z, o.LandMinZ, o.LandAvgZ, top, right, bottom, left);
                    return true;
                }

                column = new TileColumn(x, y);
                return true;
            }

            public void Visit<TVisitor>(in TileColumn column, ColumnPass pass, ref TVisitor visitor)
                where TVisitor : struct, ITileVisitor
            {
                PathGrid.TileObj[] statics = PathGrid.TryGetStatic(_map, column.X, column.Y);
                if (statics == null)
                {
                    MissingChunk = true;
                    return;
                }

                if (!VisitSpan(statics, pass, ref visitor))
                    return;

                VisitSpan(_dyn.At(column.X, column.Y), pass, ref visitor);
            }

            private bool VisitSpan<TVisitor>(ReadOnlySpan<PathGrid.TileObj> objs, ColumnPass pass, ref TVisitor visitor)
                where TVisitor : struct, ITileVisitor
            {
                for (int i = 0; i < objs.Length; i++)
                {
                    ref readonly PathGrid.TileObj o = ref objs[i];
                    if (o.Kind == PathGrid.TileObj.KIND_LAND)
                        continue;

                    if (o.Kind == PathGrid.TileObj.KIND_MOBILE)
                    {
                        if (pass != ColumnPass.MobileBlocking && pass != ColumnPass.WetLanding)
                            continue;

                        TileItemFlags mobFlags = o.Is(PathGrid.TileObj.F_MOB_DEAD) || o.Is(PathGrid.TileObj.F_MOB_IGNORE_CHARS)
                            ? TileItemFlags.IgnoreMobile
                            : TileItemFlags.None;
                        if (!visitor.Visit(new TileItemSample(TileItemKind.Mobile, o.Graphic, o.Z,
                                Constants.DEFAULT_CHARACTER_HEIGHT, mobFlags)))
                            return false;
                        continue;
                    }

                    if (pass == ColumnPass.MobileBlocking)
                        continue;

                    if (!visitor.Visit(Convert(in o, pass)))
                        return false;
                }

                return true;
            }

            private TileItemSample Convert(in PathGrid.TileObj o, ColumnPass pass)
            {
                TileItemKind kind;
                TileItemFlags flags = TileItemFlags.None;

                switch (o.Kind)
                {
                    case PathGrid.TileObj.KIND_ITEM:
                        if (o.Is(PathGrid.TileObj.F_IS_MULTI))
                        {
                            bool structure = pass == ColumnPass.Support || pass == ColumnPass.Clearance;
                            kind = structure ? TileItemKind.Multi : TileItemKind.Item;
                            flags |= TileItemFlags.Visible;
                            if (!structure)
                                flags |= TileItemFlags.MultiRoot;
                        }
                        else
                        {
                            kind = TileItemKind.Item;
                            flags |= TileItemFlags.Visible;
                            if (!o.Has(PathGrid.TileObj.TD_INTERNAL) && _deadOrGm
                                && (o.Has(PathGrid.TileObj.TD_DOOR) || o.Weight <= 0x5A
                                    || (_gm && !o.Is(PathGrid.TileObj.F_IS_LOCKED))))
                                flags |= TileItemFlags.PassableDoor;
                        }
                        break;

                    case PathGrid.TileObj.KIND_MULTI:
                        kind = TileItemKind.Multi;
                        if (pass == ColumnPass.Support
                            && ((_houseEditing && o.Is(PathGrid.TileObj.F_CUSTOM) && !o.Is(PathGrid.TileObj.F_GENERIC_INTERNAL))
                                || o.Is(PathGrid.TileObj.F_HOUSE_PREVIEW)))
                            flags |= TileItemFlags.Ignored;
                        if (o.Is(PathGrid.TileObj.F_IGNORE_IN_RENDER))
                            flags |= TileItemFlags.PassableDoor;
                        break;

                    default:
                        kind = TileItemKind.Static;
                        break;
                }

                if (o.Has(PathGrid.TileObj.TD_SURFACE)) flags |= TileItemFlags.Surface;
                if (o.Has(PathGrid.TileObj.TD_IMPASSABLE)) flags |= TileItemFlags.Impassable;
                if (o.Has(PathGrid.TileObj.TD_BRIDGE)) flags |= TileItemFlags.Bridge;
                if (o.Has(PathGrid.TileObj.TD_WET)) flags |= TileItemFlags.Wet;
                if (o.Has(PathGrid.TileObj.TD_DOOR)) flags |= TileItemFlags.Door;
                if (o.Has(PathGrid.TileObj.TD_NO_DIAGONAL)) flags |= TileItemFlags.NoDiagonal;

                return new TileItemSample(kind, o.Graphic, o.Z, o.Height, flags);
            }
        }

        /// <summary>
        /// Evaluates stepping onto (<paramref name="x"/>, <paramref name="y"/>) arriving from
        /// <paramref name="direction"/> using the shared <see cref="ClientSurfaceSolver"/> over
        /// <see cref="PathGrid"/> snapshots. Any thread.
        /// </summary>
        public static Probe CalculateNewZ(int x, int y, ref sbyte z, int direction, in PlanContext c,
                                          PathGrid.DynamicSnapshot dyn)
        {
            int sx = x;
            int sy = y;
            Pathfinder.GetNewXY((byte)((direction & 7) ^ 4), ref sx, ref sy);

            if (PathGrid.TryGetStatic(c.Map, sx, sy) == null || PathGrid.TryGetStatic(c.Map, x, y) == null)
                return Probe.Missing;

            bool deadOrGm = c.StepState == PlanContext.PSS_DEAD_OR_GM;
            var source = new PathGridColumnSource(c.Map, dyn, deadOrGm, c.IsGM, c.InCustomHouse);
            var footprints = new EmptyFootprints();
            ClientSurfaceWorkspace scratch = _workspace ??= new ClientSurfaceWorkspace();

            ClientHouseBounds house = c.InCustomHouse
                ? new ClientHouseBounds(
                    c.CustomHouseRect.X,
                    c.CustomHouseRect.Y,
                    c.CustomHouseRect.X + c.CustomHouseRect.Width,
                    c.CustomHouseRect.Y + c.CustomHouseRect.Height,
                    c.PlayerZ)
                : default;

            var caps = new WalkerCapabilities(
                MoveProfile.ClientStock,
                stepHeight: Pathfinder.MaxStepHeight,
                personHeight: Constants.DEFAULT_BLOCK_HEIGHT,
                swimState: default,
                ignoreSpellFields: true,
                inFelucca: false,
                checkMobiles: !c.IgnoreGameCharacters,
                isFlying: c.StepState == PlanContext.PSS_FLYING,
                isDeadOrGhost: deadOrGm,
                onSeaHorse: c.StepState == PlanContext.PSS_ON_SEA_HORSE,
                smoothDoors: c.SmoothDoors,
                house: house);

            var request = new MoveRequest(sx, sy, z, direction, false, FineTarget.None, scratch);
            MoveEvalResult result = ClientSurfaceSolver.EvaluateStep(ref source, ref footprints, request, caps);

            if (source.MissingChunk)
                return Probe.Missing;
            if (!result.Success)
                return Probe.Blocked;

            z = (sbyte)result.StandingZ;
            return Probe.Ok;
        }
    }
}
