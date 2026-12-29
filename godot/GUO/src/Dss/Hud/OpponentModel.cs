// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using GUO.Dss.Focus;

namespace GUO.Dss.Hud
{
    /// <summary>What the HUD opponent frame displays for the mobile being fought or targeted.</summary>
    internal readonly record struct OpponentReading(
        uint Serial,
        string Name,
        Standing Standing,
        float Fill,
        bool HasLife,
        bool Poisoned,
        bool Paralyzed,
        bool Invulnerable)
    {
        /// <summary>Status tag shown over the bar instead of raw hit numbers (the shard sends others' life out of 25).</summary>
        public string StatusTag =>
            Invulnerable ? "Invulnerável"
            : Poisoned && Paralyzed ? "Veneno · Paralisado"
            : Poisoned ? "Envenenado"
            : Paralyzed ? "Paralisado"
            : "";
    }

    /// <summary>
    /// Where the opponent frame stands, in device pixels: centered directly under the client's top bar,
    /// clear of the bottom-corner orbs (<see cref="OrbLayout"/>) and the bottom-center hotbar
    /// (<see cref="HotbarLayout"/>). Pure: no engine, so <c>tools/dss_tests</c> checks it.
    /// </summary>
    internal readonly record struct OpponentLayout(int X, int Y, int Width, int Height)
    {
        /// <summary>Base frame dimensions and top clearance (below TopBarGump) in art pixels.</summary>
        private const int BaseWidth = 200, BaseHeight = 48, TopClearance = 34;

        public int Right => X + Width;
        public int Bottom => Y + Height;

        public static OpponentLayout For(int screenWidth, int screenHeight, float scale)
        {
            scale = Math.Max(scale, 0.5f);
            int width = Math.Max(1, Math.Min((int) MathF.Round(BaseWidth * scale), screenWidth));
            int height = Math.Max(1, Math.Min((int) MathF.Round(BaseHeight * scale), screenHeight));
            int x = Math.Max(0, (screenWidth - width) / 2);
            int y = Math.Min((int) MathF.Round(TopClearance * scale), Math.Max(0, screenHeight - height));
            return new OpponentLayout(x, y, width, height);
        }

        public bool Overlaps(int x, int y, int width, int height) =>
            X < x + width && Right > x && Y < y + height && Bottom > y;
    }

    /// <summary>
    /// Selection and health-bar math for the HUD opponent frame, without Godot or the world, so
    /// <c>tools/dss_tests</c> checks it.
    /// </summary>
    internal static class OpponentModel
    {
        /// <summary>
        /// Picks which mobile serial the opponent frame should track: prefers <paramref name="lastAttack"/>,
        /// falls back to <paramref name="lastTarget"/> when it is a mobile and the player is in war mode or
        /// holding a target cursor, and never picks the player themselves.
        /// </summary>
        public static uint PickSerial(
            uint playerSerial,
            uint lastAttack,
            uint lastTarget,
            bool lastTargetIsMobile,
            bool inWarMode,
            bool isTargeting)
        {
            if (lastAttack != 0 && lastAttack != playerSerial)
                return lastAttack;
            if (lastTargetIsMobile && lastTarget != 0 && lastTarget != playerSerial && (inWarMode || isTargeting))
                return lastTarget;
            return 0;
        }

        /// <summary>
        /// Computes a normalized [0, 1] health fill without exposing raw numbers (the shard sends other
        /// mobiles' hits scaled out of 25).
        /// </summary>
        public static (float Fill, bool HasLife) LifeFill(int hits, int hitsMax)
        {
            if (hitsMax <= 0)
                return (0f, false);
            return (Math.Clamp(hits / (float) hitsMax, 0f, 1f), true);
        }

        /// <summary>Whether the opponent frame should stay visible for this candidate mobile.</summary>
        public static bool ShouldShow(bool exists, bool isDestroyed, bool isDead, bool isSelf) =>
            exists && !isDestroyed && !isDead && !isSelf;
    }
}
