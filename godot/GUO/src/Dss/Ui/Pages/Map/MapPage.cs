// SPDX-License-Identifier: AGPL-3.0-or-later

using GUO.Game;
using GUO.Game.UI.Gumps;

namespace GUO.Dss.Ui
{
    /// <summary>The map of the world.</summary>
    internal sealed class MapPage : PageToCome
    {
        public MapPage() : base(PageId.Map) { }

        public override bool Takes(Gump classic) => classic is WorldMapGump;

        public override void OpenClassic(World world) => GameActions.OpenWorldMap(world);
    }
}
