// SPDX-License-Identifier: AGPL-3.0-or-later

using System;

namespace GUO.Notatree.Hud
{
    /// <summary>What an orb shows: how full it is, the arc around it, and the state its liquid takes.</summary>
    internal enum OrbLiquid
    {
        Life,
        Poisoned,
        Paralyzed,
        Dead,
        Spirit,
    }

    /// <summary>
    /// One frame of an orb, read from the player's stats. Pure: no engine and no game state, so
    /// <c>tools/notatree_tests</c> checks it. <see cref="OrbHud"/> turns it into shader uniforms.
    /// </summary>
    internal readonly struct OrbReading
    {
        public readonly float Fill;
        /// <summary>The stamina arc around the life orb, 0..1, or -1 for no arc.</summary>
        public readonly float Arc;
        public readonly OrbLiquid Liquid;
        public readonly int Value;
        public readonly int Max;

        public OrbReading(float fill, float arc, OrbLiquid liquid, int value, int max)
        {
            Fill = fill;
            Arc = arc;
            Liquid = liquid;
            Value = value;
            Max = max;
        }

        /// <summary>A value over its maximum, 0..1. A maximum of 0 (stats not sent yet) is empty.</summary>
        public static float Fraction(int value, int max) =>
            max <= 0 ? 0f : Math.Clamp(value / (float) max, 0f, 1f);

        /// <summary>
        /// The life orb: hits, with stamina as the arc. Death drains it; paralysis wins over poison,
        /// because a paralysed player cannot act on either.
        /// </summary>
        public static OrbReading Life(int hits, int hitsMax, int stamina, int staminaMax, bool poisoned, bool paralyzed, bool dead)
        {
            OrbLiquid liquid = dead ? OrbLiquid.Dead : paralyzed ? OrbLiquid.Paralyzed : poisoned ? OrbLiquid.Poisoned : OrbLiquid.Life;
            float fill = dead ? 0f : Fraction(hits, hitsMax);
            return new OrbReading(fill, Fraction(stamina, staminaMax), liquid, dead ? 0 : hits, hitsMax);
        }

        /// <summary>The spirit orb: the mana the shard sends.</summary>
        public static OrbReading Spirit(int mana, int manaMax) =>
            new(Fraction(mana, manaMax), -1f, OrbLiquid.Spirit, mana, manaMax);
    }
}
