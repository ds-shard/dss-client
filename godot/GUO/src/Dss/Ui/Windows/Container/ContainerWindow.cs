// SPDX-License-Identifier: AGPL-3.0-or-later

using GUO.Dss.ShardUi;
using GUO.Game.UI.Gumps;

namespace GUO.Dss.Ui
{
    /// <summary>
    /// A chest, a corpse or the bank at the left, and the player's own bag at the right, in one window: the
    /// panel fills a small screen, so nothing fits beside it. It is still to be made: until then the client's own opens.
    /// </summary>
    internal static class ContainerWindow
    {
        /// <summary>
        /// Opens in the place of a window of the client's (<see cref="ClassicWindows"/>). False leaves that
        /// one to open.
        /// </summary>
        public static bool Instead(Gump classic) => false;

        /// <summary>Opens with things made up, for <c>tools/dss_ui</c>; null while there is nothing to open.</summary>
        public static ShardPane Sample() => null;
    }
}
