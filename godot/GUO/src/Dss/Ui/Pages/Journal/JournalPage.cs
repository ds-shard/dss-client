// SPDX-License-Identifier: AGPL-3.0-or-later

using GUO.Game;
using GUO.Game.UI.Gumps;

namespace GUO.Dss.Ui
{
    /// <summary>What was said and what happened.</summary>
    internal sealed class JournalPage : PageToCome
    {
        public JournalPage() : base(PageId.Journal) { }

        public override bool Takes(Gump classic) => classic is JournalGump or ResizableJournal;

        public override void OpenClassic(World world) => GameActions.OpenJournal(world);
    }
}
