// SPDX-License-Identifier: AGPL-3.0-or-later

using GUO.Game;
using GUO.Game.UI.Gumps;

namespace GUO.Dss.Ui
{
    /// <summary>What the player set, and the keys.</summary>
    internal sealed class OptionsPage : PageToCome
    {
        public OptionsPage() : base(PageId.Options) { }

        public override bool Takes(Gump classic) => classic is OptionsGump;

        public override void OpenClassic(World world) => GameActions.OpenSettings(world);
    }
}
