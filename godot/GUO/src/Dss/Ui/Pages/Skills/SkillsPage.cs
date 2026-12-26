// SPDX-License-Identifier: AGPL-3.0-or-later

using GUO.Game;

namespace GUO.Dss.Ui
{
    /// <summary>The skills of the shard (dss RFC-0046).</summary>
    internal sealed class SkillsPage : PageToCome
    {
        public SkillsPage() : base(PageId.Skills) { }

        protected override string Opens => "Abrir as skills";

        public override void OpenClassic(World world) => GameActions.OpenSkills(world);
    }
}
