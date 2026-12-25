// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;

namespace GUO.Notatree.Skills
{
    /// <summary>What the client says of a skill, in the player's words. Pure: no engine, so <c>tools/notatree_tests</c> checks it.</summary>
    internal static class SkillWords
    {
        public static string Of(SkillLayer? layer) => layer switch
        {
            SkillLayer.Trunk => "Troncos",
            SkillLayer.Specialty => "Especialidades",
            _ => "Troncos e especialidades",
        };

        public static string Of(SkillAttr? attr) => attr switch
        {
            SkillAttr.For => "Força",
            SkillAttr.Des => "Destreza",
            SkillAttr.Int => "Inteligência",
            SkillAttr.Von => "Vontade",
            _ => "Todos os atributos",
        };

        public static string Of(SkillDifficulty? difficulty) => difficulty switch
        {
            SkillDifficulty.Easy => "Fácil",
            SkillDifficulty.Average => "Média",
            SkillDifficulty.Hard => "Difícil",
            SkillDifficulty.VeryHard => "Muito difícil",
            _ => "Qualquer dificuldade",
        };

        /// <summary>What a skill is: a trunk or a specialty of one, the attribute it is of, and how hard it is to learn.</summary>
        public static string Kin(SkillBook book, SkillDef skill)
        {
            string kin = skill.Parent is ushort parent ? $"Especialidade de {book.Skill(parent).Name}" : "Tronco";
            string kind = skill.Kind switch
            {
                SkillKind.Active => " É uma ação.",
                SkillKind.Craft => " É um ofício.",
                SkillKind.Ritual => " É um ritual.",
                SkillKind.Social => " Serve para lidar com os outros.",
                _ => "",
            };
            return $"{kin}. {Of((SkillAttr?) skill.Attr)}, {Hard(skill.Difficulty)}.{kind}";
        }

        private static string Hard(SkillDifficulty difficulty) => difficulty switch
        {
            SkillDifficulty.Easy => "fácil de aprender",
            SkillDifficulty.Hard => "difícil de aprender",
            SkillDifficulty.VeryHard => "muito difícil de aprender",
            _ => "dificuldade média",
        };

        /// <summary>Where a skill's worth comes from, a line for each thing there is to say.</summary>
        public static List<string> Worth(SkillBook book, SkillDef skill)
        {
            SkillState state = book.State(skill.Id);
            var says = new List<string>();
            if (book.Lender(skill) is { } source)
            {
                says.Add($"Emprestado de {book.Skill(source.Skill).Name}.");
                says.Add(state.Base > 0 ? $"Seu próprio treino: {SkillBook.Points(state.Base)}." : "Você ainda não praticou esta.");
            }
            else
            {
                says.Add(state.Base > 0 ? "Vem do seu próprio treino." : "Você ainda não praticou.");
            }
            if (state.Peak > state.Base)
                says.Add($"Já foi {SkillBook.Points(state.Peak)}: até lá, volta mais depressa.");
            if (state.Base > book.DecayFloor)
                says.Add($"Sem prática, cai aos poucos até {SkillBook.Points(book.DecayFloor)}.");
            return says;
        }

        /// <summary>What a practised skill tells the player.</summary>
        public static string Step(SkillStep step)
        {
            string now = SkillBook.Points(step.To);
            return step.IsNew ? $"Você despertou uma skill: {step.Skill.Name} ({now})."
                : step.To > step.From ? $"{step.Skill.Name} subiu para {now} (+{SkillBook.Points(step.To - step.From)})."
                : $"{step.Skill.Name} caiu para {now}, por falta de prática.";
        }

        /// <summary>A part of a skill, in hundredths of a percent, as a percentage.</summary>
        public static string Part(ushort factor) => $"{factor / 100}%";

        /// <summary>The filter's next choice after <paramref name="now"/>: every one there is, and then none.</summary>
        public static T? Next<T>(T? now) where T : struct, System.Enum
        {
            T[] all = System.Enum.GetValues<T>();
            int at = now == null ? 0 : System.Array.IndexOf(all, now.Value) + 1;
            return at < all.Length ? all[at] : null;
        }
    }
}
