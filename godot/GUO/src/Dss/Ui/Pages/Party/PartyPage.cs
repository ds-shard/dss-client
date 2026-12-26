// SPDX-License-Identifier: AGPL-3.0-or-later

using GUO.Game;
using GUO.Game.Managers;
using GUO.Game.UI.Gumps;

namespace GUO.Dss.Ui
{
    /// <summary>The companions of the character.</summary>
    internal sealed class PartyPage : PageToCome
    {
        public PartyPage() : base(PageId.Party) { }

        public override bool Takes(Gump classic) => classic is PartyGump;

        public override void OpenClassic(World world) => UIManager.Add(new PartyGump(world,
            Client.Game.ClientBounds.Width / 2 - 272, Client.Game.ClientBounds.Height / 2 - 240, world.Party.CanLoot));
    }
}
