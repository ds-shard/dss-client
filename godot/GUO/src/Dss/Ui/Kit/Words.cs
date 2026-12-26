// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Globalization;
using System.Linq;
using System.Text;

namespace GUO.Dss.Ui.Kit
{
    /// <summary>What the pages do with words and numbers. Pure: no engine, so <c>tools/dss_tests</c> checks it.</summary>
    internal static class Words
    {
        /// <summary>Written out: a system without the data of other languages has no culture to ask.</summary>
        private static readonly NumberFormatInfo Portuguese = new() { NumberGroupSeparator = ".", NumberDecimalSeparator = "," };

        /// <summary>A text without accents or capitals, for a search that asks for neither.</summary>
        public static string Plain(string text)
        {
            var plain = new StringBuilder();
            foreach (char c in (text ?? "").Normalize(NormalizationForm.FormD))
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                    plain.Append(char.ToLowerInvariant(c));
            return plain.ToString();
        }

        /// <summary>Whether a text has every word that is looked for, in any order. Nothing to look for is in every text.</summary>
        public static bool Has(string text, string looked)
        {
            string plain = Plain(text);
            return Plain(looked).Split(' ', StringSplitOptions.RemoveEmptyEntries).All(plain.Contains);
        }

        /// <summary>A number as one reads it in Portuguese: 12.345.</summary>
        public static string Number(long number) => number.ToString("#,0", Portuguese);

        /// <summary>A number for a corner: whole under ten thousand, and then 12 mil or 3,4 mi.</summary>
        public static string Many(long number) => number switch
        {
            < 10_000 => number.ToString(Portuguese),
            < 1_000_000 => $"{number / 1000} mil",
            _ => $"{(Math.Floor(number / 100_000m) / 10m).ToString("0.#", Portuguese)} mi",
        };

        /// <summary>One or many of something: <c>1 item</c>, <c>3 itens</c>.</summary>
        public static string Count(long number, string one, string many) => $"{Number(number)} {(number == 1 ? one : many)}";
    }
}
