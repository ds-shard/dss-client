// SPDX-License-Identifier: AGPL-3.0-or-later

using GUO.Dss.Bim;
using GUO.Dss.Capabilities;

namespace DssTests;

/// <summary>What the player sees of a server building: cut storeys, smoke, fallen walls and holes (#182).</summary>
internal static class BimVisualTests
{
    private const uint House = 0x80000001u, Cellar = 0x80000002u, Loft = 0x80000003u, Wall = 0x80000004u,
        LoftWall = 0x80000005u, Door = 0x8000000Au, Hole = 0x8000000Fu;

    public static void Run(Action<bool, string> check)
    {
        Storeys(check);
        CutChanges(check);
        Smoke(check);
        FallenWalls(check);
        Breaches(check);
        NewConnection(check);
    }

    // A house of two storeys of 20 Z on a hill at Z 40, as dss builds them: 8 by 4 tiles from (1000, 1000).
    private static BimStructureStore AHouse(uint wallHp = 2400, uint loftWallHp = 2400, params BimPortal[] portals)
    {
        var store = new BimStructureStore();
        store.Apply(Snapshot(wallHp, loftWallHp, portals));
        return store;
    }

    private static BimWireMessage Snapshot(uint wallHp, uint loftWallHp, params BimPortal[] portals) => new()
    {
        Kind = BimMessageKind.Snapshot,
        StructureSerial = House,
        Facet = 1,
        OriginX = 1000,
        OriginY = 1000,
        OriginZ = 40,
        Cells = new List<BimCell>
        {
            new(Cellar, 0, 4000, 4000, 4032, 4016, 0, BimEnclosure.Indoor, true, 7),
            new(Loft, 1, 4000, 4000, 4032, 4016, 2000, BimEnclosure.Indoor, true, 8)
        },
        Walls = new List<BimWall>
        {
            new(Wall, 0, 4000, 4000, 4032, 4000, 250, 3500, 1, wallHp, 2400),
            new(LoftWall, 1, 4000, 4000, 4032, 4000, 250, 3500, 1, loftWallHp, 2400)
        },
        Portals = new List<BimPortal>(portals)
    };

    private static List<BimDrawCommand> Drawn(BimStructureStore store, int playerX = 900, int playerZ = 40)
    {
        var draws = new List<BimDrawCommand>();
        BimRenderPlanner.BuildFrame(store, 1, playerX, 1001, playerZ, 990, 990, 1050, 1050, draws, new List<BimAtmosphereOverlay>());
        return draws;
    }

    private static int[] TilesAt(List<BimDrawCommand> draws, int z) =>
        draws.Where(d => d.TileZ == z).Select(d => d.TileX - 1000).Order().ToArray();

    private static void Storeys(Action<bool, string> check)
    {
        BimStructureStore store = AHouse();
        bool Cut(int playerZ, int objZ, int objX = 1002, int objY = 1002) =>
            store.ShouldCutObject(1, 1002, 1002, playerZ, objX, objY, objZ, isRoof: false);

        check(store.TryGetCutawayGroupAt(1, 1002, 1002, 40, out _, out ushort below, out _) && below == 7,
            "the ground floor of a house on a hill is found from the hill's height");
        check(store.TryGetCutawayGroupAt(1, 1002, 1002, 60, out _, out ushort above, out _) && above == 8,
            "and so is the storey over it");
        check(Cut(40, 60), "from the ground floor, what stands on the floor above is cut away");
        check(!Cut(40, 40) && !Cut(40, 55), "and what stands or hangs in the player's own storey is not");
        check(!Cut(60, 60) && !Cut(60, 40), "from the storey above, both are seen");
        check(Cut(60, 84), "over the top storey, the roof is cut");
        check(!Cut(40, 60, objX: 1012) && !Cut(40, 60, objY: 1010), "the house next door keeps its storeys");
        check(!store.ShouldCutObject(1, 990, 1002, 40, 1002, 1002, 60, isRoof: false), "from the street, nothing is cut");
        check(!new BimStructureStore().ShouldCutObject(1, 1002, 1002, 40, 1002, 1002, 60, isRoof: true),
            "with no building from the server, nothing is ever cut");
    }

    private static void CutChanges(Action<bool, string> check)
    {
        BimStructureStore store = AHouse();
        int At(int x, int z) => store.CutRevision(1, x, 1002, z);

        int street = At(990, 40);
        check(At(991, 40) == street, "a step on the street changes no cut");
        int inside = At(1001, 40);
        check(inside != street, "going in does");
        check(At(1002, 40) == inside, "a step in the same storey does not");
        store.Apply(Air(12_000, 90_000));
        check(At(1002, 40) == inside, "nor does the smoke, which the server tells of every tick");
        int loft = At(1002, 60);
        check(loft != inside, "going upstairs does");
        store.Apply(Snapshot(2400, 2400));
        check(At(1002, 60) == loft, "the same building told again does not");
        store.Clear();
        check(At(1002, 60) != loft, "losing the building does");
    }

    private static BimWireMessage Air(uint smoke, int heat) => new()
    {
        Kind = BimMessageKind.CellAtmosphere,
        StructureSerial = House,
        Atmospheres = new List<BimCellAtmosphere> { new(Cellar, smoke, heat) }
    };

    private static void Smoke(Action<bool, string> check)
    {
        BimStructureStore store = AHouse();
        List<BimAtmosphereOverlay> Seen(long now)
        {
            var air = new List<BimAtmosphereOverlay>();
            BimRenderPlanner.BuildFrame(store, 1, 900, 1001, 40, 990, 990, 1050, 1050, new List<BimDrawCommand>(), air, now);
            return air;
        }

        store.Apply(Air(20_000, 250_000), 10_000);
        List<BimAtmosphereOverlay> thick = Seen(10_050);
        check(thick.Count == 32 && thick.All(it => it.TileZ == 40), "the heat fills every tile of the room, on its own floor");
        check(thick[^1].SmokeAlpha == 255 && thick.All(it => it.HeatGlowAlpha == 255), "as thick and as hot as the server says");
        check(thick.All(it => (it.SmokeAlpha == 0) == (it.TileY == 1000)), "and the smoke all but those where a wall stands");

        store.Apply(Air(20_000, 250_000), 12_000);
        check(Seen(12_500)[^1].SmokeAlpha == 255, "it stays while the server tells of it");
        byte thin = Seen(14_000)[^1].SmokeAlpha;
        check(thin is > 0 and < 255, "it thins out once the server says no more");
        check(Seen(15_000).Count == 0, "and then it is gone");
        store.TryGet(House, out BimStructureState house);
        store.ClearStaleAir(14_000);
        check(house.Atmospheres.Count == 1, "smoke that is thinning is still known");
        store.ClearStaleAir(15_000);
        check(house.Atmospheres.Count == 0, "smoke that is gone is forgotten, so the map loses it too");
    }

    private static void FallenWalls(Action<bool, string> check)
    {
        int[] whole = Enumerable.Range(0, 8).ToArray();
        List<BimDrawCommand> standing = Drawn(AHouse());
        check(TilesAt(standing, 40).SequenceEqual(whole) && TilesAt(standing, 55).SequenceEqual(whole),
            "a wall that stands reaches the ceiling");
        check(TilesAt(Drawn(AHouse(wallHp: 1)), 55).SequenceEqual(whole), "a wall about to fall still does");

        List<BimDrawCommand> fallen = Drawn(AHouse(wallHp: 0));
        check(TilesAt(fallen, 55).Length == 0, "a wall with nothing left came down from the top");
        check(TilesAt(fallen, 40).SequenceEqual(whole), "a low ruin stays where the server still lets nobody through");
        check(fallen.Where(d => d.TileZ == 40).All(d => d.Graphic is >= 0x0277 and <= 0x027A && d.Hue == 0),
            "and it looks like a ruin, not like the wall that stood there");
        check(fallen.Where(d => d.TileZ == 60).All(d => d.Graphic is 0x001A or 0x001B), "the storey over it does not");
        check(TilesAt(fallen, 60).SequenceEqual(whole), "the wall over it stands until the server says it fell");
        check(TilesAt(Drawn(AHouse(wallHp: 0, loftWallHp: 0)), 75).Length == 0, "and then it comes down too");
    }

    private static void Breaches(Action<bool, string> check)
    {
        // dss's hole_in: the middle of the widest free stretch, 4 to 6 quarters wide.
        var hole = new BimPortal(Hole, Wall, 13, 6, 0, 2000, BimPortalKind.Breach, BimPortalState.Open);
        BimStructureStore store = AHouse();
        store.Apply(new BimWireMessage
        {
            Kind = BimMessageKind.WallBreach, StructureSerial = House, WallSerial = Wall, WallHp = 0, Breach = hole
        });
        check(TilesAt(Drawn(store), 40).SequenceEqual(new[] { 0, 1, 2, 5, 6, 7 }),
            "a breach opens each tile that the server lets people through");

        store.Apply(new BimWireMessage
        {
            Kind = BimMessageKind.WallRepaired, StructureSerial = House, WallSerial = Wall, WallHp = 2400,
            RemovedBreaches = new List<uint> { Hole }
        });
        check(TilesAt(Drawn(store), 40).Length == 8 && TilesAt(Drawn(store), 55).Length == 8, "a repaired wall is whole again");

        BimPortal ADoor(BimPortalState state) => new(Door, Wall, 8, 4, 0, 2100, BimPortalKind.Door, state);
        List<BimDrawCommand> shut = Drawn(AHouse(portals: new[] { ADoor(BimPortalState.Closed) }));
        check(shut.Count(d => d.IsPortal && d.TileX == 1002) == 1 && TilesAt(shut, 55).Contains(2), "a shut door has its leaf and its lintel");
        List<BimDrawCommand> forced = Drawn(AHouse(wallHp: 0, portals: new[] { ADoor(BimPortalState.Destroyed) }));
        check(TilesAt(forced, 40).SequenceEqual(new[] { 0, 1, 3, 4, 5, 6, 7 }) && !TilesAt(forced, 55).Contains(2),
            "a door that fell with its wall leaves a way through and no lintel in the air");
    }

    private static void NewConnection(Action<bool, string> check)
    {
        BimStructureStore.Shared.Apply(Snapshot(2400, 2400));
        CapabilityHandshake.StartAnnouncement();
        check(BimStructureStore.Shared.Count == 0, "a new connection starts with no building of the last one");
    }
}
