// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using GUO.Notatree.Skills;

namespace GUO.Notatree.Agent
{
    /// <summary>`skills` and `useskill` on a shard with skills of its own (`Notatree/Skills/`, #52).</summary>
    internal sealed partial class CommandEngine
    {
        /// <summary>Game thread only. One line for each skill the character has something of, the best first.</summary>
        private static List<string> DescribeSkills()
        {
            SkillBook book = SkillSheet.Book;

            if (!SkillSheet.Ready)
            {
                return new List<string> { "The shard has not told the skills yet" };
            }

            var lines = new List<string>();

            foreach (SkillDef skill in book.Find(new SkillFilter(Mine: true)))
            {
                SkillState state = book.State(skill.Id);
                string learns = state.Lock switch { SkillLock.Up => "up", SkillLock.Down => "dn", _ => "locked" };
                lines.Add(System.FormattableString.Invariant(
                    $"[SKILL] {skill.Name,-16} {book.Worth(skill) / 10f,6:F1} (base {state.Base / 10f,5:F1}) {learns}"));
            }

            if (lines.Count == 0)
            {
                lines.Add("No skills practised yet");
            }

            return lines;
        }

        private static void UseShardSkill(CommandContext ctx, string query)
        {
            string answer = ctx.Game(_ =>
            {
                List<SkillDef> named = SkillSheet.Book.Named(query);

                if (named.Count != 1)
                {
                    return named.Count == 0
                        ? $"No skill named '{query}' - `skills` lists yours"
                        : $"'{query}' matches {string.Join(", ", named.Take(8).Select(s => s.Name))} - be more specific";
                }

                SkillSheet.Use(named[0].Id);

                return $"Used skill {named[0].Name} (#{named[0].Id}) - if it needs a target, answer the cursor with `target <serial>`";
            });

            ctx.Print(answer);
        }
    }
}
