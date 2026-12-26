// SPDX-License-Identifier: AGPL-3.0-or-later

using GUO.Game;
using GUO.Game.Data;
using GUO.Game.UI.Gumps;

namespace GUO.Dss.Ui
{
    /// <summary>The backpack, and the bags in it.</summary>
    internal sealed class BagPage : PageToCome
    {
        public BagPage() : base(PageId.Bag) { }

        public override bool Takes(Gump classic) => classic is ContainerGump or GridContainerGump
            && Client.Game.UO.World.Player?.FindItemByLayer(Layer.Backpack) is { } pack && classic.LocalSerial == pack.Serial;

        public override void OpenClassic(World world) => GameActions.OpenBackpack(world);
    }
}
