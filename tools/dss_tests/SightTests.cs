// SPDX-License-Identifier: AGPL-3.0-or-later

using GUO.Dss.Capabilities;
using GUO.Dss.Sight;
using GUO.IO;

namespace DssTests;

/// <summary>What the player sees and how dark the rest is drawn (dss RFC-0066).</summary>
internal static class SightTests
{
    private const int North = 0, East = 2, West = 6;

    public static void Run(Action<bool, string> check)
    {
        Wire(check);
        Looks(check);
        Walls(check);
        Heights(check);
        Easing(check);
        Leaving(check);
    }

    private static void Leaving(Action<bool, string> check)
    {
        const uint over = FieldOfView.Lingers + FieldOfView.Fades;
        check(FieldOfView.Opacity(0) == 255 && FieldOfView.Opacity(FieldOfView.Lingers) == 255, "who goes out of sight lingers as they were");
        check(FieldOfView.Opacity(FieldOfView.Lingers + FieldOfView.Fades / 2) is 127 or 128, "then fades little by little");
        check(FieldOfView.Opacity(over - 1) < 2 && FieldOfView.Opacity(over) == 0 && FieldOfView.Opacity(uint.MaxValue) == 0, "and is gone");
    }

    // The bytes of dss's a_field_of_view_is_0xbf_0x4e5c_and_no_wider_than_all_around.
    private static void Wire(Action<bool, string> check)
    {
        CapabilityHandshake.StartAnnouncement();
        var p = new StackDataReader(new byte[] { 0x4E, 0x5C, 0x00, 0x90, 0x07 });
        check(p.ReadUInt16BE() == FieldOfView.Subcommand, "the subcommand is the shard's");
        check(FieldOfView.TryRead(ref p, out int cone, out int near) && (cone, near) == (144, 7), "the cone and the circle are read");

        foreach (byte[] payload in new[] { new byte[] { }, new byte[] { 0, 144 }, new byte[] { 0, 144, 7, 0 }, new byte[] { 1, 105, 7 } })
        {
            var bad = new StackDataReader(payload);
            check(!FieldOfView.TryRead(ref bad, out _, out _), $"a field of view of [{string.Join(",", payload)}] is refused");
        }

        FieldOfView.Set(144, 7);
        check(!FieldOfView.Active, "nothing is dark before the server answers");
        CapabilityHandshake.Apply(Capability.FieldOfView);
        check(FieldOfView.Active, "it is once it did");
        FieldOfView.Set(0, 0);
        check(!FieldOfView.Active, "nor when the shard takes the rule off");
        FieldOfView.Set(144, 7);
        CapabilityHandshake.StartAnnouncement();
        CapabilityHandshake.Apply(Capability.FieldOfView);
        check(!FieldOfView.Active, "a new connection forgets it");
        CapabilityHandshake.Reset();
    }

    // The same cases as field_of_view.rs has.
    private static void Looks(Action<bool, string> check)
    {
        static bool Sees(int facing, int dx, int dy) => FieldOfView.Looks(facing, dx, dy, 144, 7);

        check(Sees(North, 0, -20) && !Sees(North, 0, 20), "one sees ahead and not behind");
        check(Sees(North, 20, -7) && !Sees(North, 20, -6), "the cone ends at 72 degrees");
        check(Sees(3, 20, 20) && Sees(3, 20, 0) && !Sees(3, 20, -20), "so it does when one looks between two sides");
        check(Sees(North, 0, 3) && Sees(North, 2, 2) && !Sees(North, 0, 4) && !Sees(North, 3, 3), "who is near is noticed all around");
        check(FieldOfView.Looks(North, 0, 20, 360, 0) && FieldOfView.Looks(North, 20, 1, 200, 0), "a cone may be wider than half the world");
    }

    private static void Walls(Action<bool, string> check)
    {
        // A wall runs north to south five tiles east, with a gap at the player's own row.
        SightTile Town(int x, int y)
        {
            SightTile tile = SightTile.Land(0);

            if (x == 105 && y != 100)
            {
                tile.Block(0, 20);
            }

            return tile;
        }

        var mask = new SightMask();
        mask.Look(100, 100, East, 144, 7, Town);
        check(mask.Sees(4, 2) && mask.Sees(5, 2) && !mask.Sees(6, 2) && !mask.Sees(20, 8), "a wall is seen and hides what is behind it");
        check(mask.Sees(6, 0) && mask.Sees(20, 0), "one sees through the gap");
        check(!mask.Sees(-10, 0) && mask.Sees(-3, 0), "and not behind one's back but for what is near");
        check(!mask.Sees(SightMask.Range + 1, 0), "nor further than the shard shows");
        check(mask.LightAt(4, 2) == 255 && mask.LightAt(20, 8) == 0, "what is seen is light and the rest is dark");
        check(mask.LightAt(5, 2, 20) == 255, "a wall one sees is light up to its top");

        // What only stands to the hip hides nobody, nor does a roof over the player's head.
        SightTile Low(int x, int y)
        {
            SightTile tile = SightTile.Land(0);
            tile.Block(x == 105 ? 0 : 40, 4);

            return tile;
        }

        mask.Look(100, 100, East, 144, 7, Low);
        check(mask.Sees(10, 0), "a table or a roof hides nobody");
    }

    private static void Heights(Action<bool, string> check)
    {
        // A hill four tiles east hides the valley behind it.
        static SightTile Hill(int x, int y) => SightTile.Land(x == 104 ? 30 : 0);

        var mask = new SightMask();
        mask.Look(100, 100, East, 144, 7, Hill);
        check(mask.Sees(4, 0) && !mask.Sees(5, 0), "land hides what is behind it");

        // From a plain one sees what stands on a height, and it is light where it is drawn.
        static SightTile Terrace(int x, int y) => SightTile.Land(x >= 104 ? 11 : 0);

        mask.Forget();
        mask.Look(100, 100, East, 144, 7, Terrace);
        check(mask.Sees(10, 0) && mask.LightAt(10, 0, 11) == 255, "a terrace is light up where it is drawn");

        var floor = SightTile.Land(0);
        floor.Block(20, 0);
        check(floor.Hides(19) && !floor.Hides(16) && !floor.Hides(22) && floor.Ground == 0, "a floor overhead hides at its own height alone");
        floor.Stand(5);
        floor.Stand(20);
        check(floor.Ground == 5, "one stands on a step and not on the next storey");
    }

    private static void Easing(Action<bool, string> check)
    {
        static SightTile Plain(int x, int y) => SightTile.Land(0);

        var mask = new SightMask();
        mask.Look(100, 100, East, 144, 7, Plain);
        check(mask.LightAt(10, 0) == 255 && !mask.Ease(50), "the first look is shown at once");
        mask.Look(100, 100, West, 144, 7, Plain);
        check(mask.LightAt(10, 0) == 255 && mask.LightAt(-10, 0) == 0, "after a turn nothing jumps");
        check(mask.Ease(100) && mask.LightAt(10, 0) == 155 && mask.LightAt(-10, 0) == 100, "it changes little by little");

        // One step north: what was half light stays over the same ground.
        mask.Look(100, 99, West, 144, 7, Plain);
        check(mask.LightAt(10, 1) == 155 && mask.LightAt(-10, 1) == 100, "a step does not move the light");
        while (mask.Ease(100)) { }
        check(mask.LightAt(10, 0) == 0 && mask.LightAt(-10, 0) == 255, "and it ends where the look says");

        bool edge = true;
        for (int i = 0; i < SightMask.Side; i++)
            edge &= mask.Light[i] == 0 && mask.Light[^(i + 1)] == 0 && mask.Light[i * SightMask.Side] == 0 && mask.Light[(i + 1) * SightMask.Side - 1] == 0;
        check(edge, "the edge is dark, as is all beyond it");
    }
}
