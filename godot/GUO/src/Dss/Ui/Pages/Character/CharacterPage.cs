// SPDX-License-Identifier: AGPL-3.0-or-later

using GUO.Game;
using GUO.Game.UI.Gumps;

namespace GUO.Dss.Ui
{
    /// <summary>The character: what they wear, their attributes and what works on them.</summary>
    internal sealed class CharacterPage : PageToCome
    {
        public CharacterPage() : base(PageId.Character) { }

        public override bool Takes(Gump classic) => classic is StatusGumpBase
            || classic is PaperDollGump && classic.LocalSerial == Client.Game.UO.World.Player?.Serial;

        public override void OpenClassic(World world) => GameActions.OpenPaperdoll(world, world.Player);
    }
}
