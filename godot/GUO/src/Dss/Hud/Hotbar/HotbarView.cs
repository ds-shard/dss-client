// SPDX-License-Identifier: AGPL-3.0-or-later

using GUO.Dss.ShardUi;

namespace GUO.Dss.Hud
{
    /// <summary>
    /// The bar of keys: places from 1 to 0 for an item, a skill or a macro. It is still to be made.
    /// </summary>
    internal static class HotbarView
    {
        /// <summary>Once a frame: puts the bar on the screen when a character comes into the world.</summary>
        public static void Update() { }

        /// <summary>Takes a key (<see cref="Keys.KeyMap"/>). False when no place of the bar has it.</summary>
        public static bool Take(string key, bool shift, bool echo) => false;

        /// <summary>Opens with things made up, for <c>tools/dss_ui</c>; null while there is nothing to open.</summary>
        public static ShardPane Sample() => null;
    }
}
