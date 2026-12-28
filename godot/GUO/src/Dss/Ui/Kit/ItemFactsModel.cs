// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace GUO.Dss.Ui.Kit
{
    /// <summary>One number the shard tells of a thing: what of, and how much.</summary>
    internal readonly record struct ItemFigure(string Name, string Value);

    /// <summary>
    /// The lines the shard tells of a thing, taken apart so that a card can set the numbers in columns and
    /// the words by themselves. Nothing is added to them, and nothing is left out.
    /// </summary>
    internal sealed class ItemFactsModel
    {
        private static readonly Regex Named = new(@"^(?<name>[^:]{1,40}):\s*(?<value>\S.*)$", RegexOptions.Compiled);
        private static readonly Regex Ending = new(@"^(?<name>\D*\p{L})\s+(?<value>[+\-−]?\d[\d.,]*(\s*[-–/]\s*\d[\d.,]*)?\s*%?)$", RegexOptions.Compiled);

        /// <summary>The longest value that still is a number to look up, and no sentence.</summary>
        private const int Short = 14;

        private readonly List<ItemFigure> _figures = new();
        private readonly List<string> _words = new();

        /// <summary>The numbers, in the shard's order but for the weight, which comes last.</summary>
        public IReadOnlyList<ItemFigure> Figures => _figures;

        /// <summary>What it is, in words: blessed, exceptional.</summary>
        public IReadOnlyList<string> Words => _words;

        public static ItemFactsModel Read(string lines)
        {
            var facts = new ItemFactsModel();
            foreach (string line in TipModel.Plain(lines).Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0))
            {
                Match match = Named.Match(line);
                if (!match.Success || match.Groups["value"].Length > Short)
                    match = Ending.Match(line);
                if (match.Success)
                    facts._figures.Add(new ItemFigure(match.Groups["name"].Value.Trim(), match.Groups["value"].Value.Trim()));
                else
                    facts._words.Add(line);
            }
            List<ItemFigure> weight = facts._figures.Where(figure => figure.Name == "Peso").ToList();
            facts._figures.RemoveAll(weight.Contains);
            facts._figures.AddRange(weight);
            return facts;
        }
    }
}
