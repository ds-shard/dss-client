// SPDX-License-Identifier: AGPL-3.0-or-later

using GUO.Dss.ShardUi;

namespace GUO.Dss.Ui
{
    /// <summary>
    /// Finds a page, an action, an item or a skill by its name (Ctrl+K). It is still to be made.
    /// </summary>
    internal static class PaletteWindow
    {
        /// <summary>Opens it, or closes it. False when there is none, and the key is the game's.</summary>
        public static bool Toggle() => false;

        /// <summary>Opens with things made up, for <c>tools/dss_ui</c>; null while there is nothing to open.</summary>
        public static ShardPane Sample() => null;
    }
}
