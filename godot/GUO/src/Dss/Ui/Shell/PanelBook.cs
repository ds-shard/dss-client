// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;

namespace GUO.Dss.Ui
{
    /// <summary>The pages of the panel, one of each, in their order (<see cref="PanelMap.All"/>).</summary>
    internal static class PanelBook
    {
        public static readonly IReadOnlyList<PanelPage> Pages = new PanelPage[]
        {
            new CharacterPage(), new BagPage(), new SkillsPage(), new JournalPage(),
            new PartyPage(), new MapPage(), new LabyrinthPage(), new OptionsPage(),
        };

        public static PanelPage Of(PageId id) => Pages.First(page => page.Id == id);
    }
}
