// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;

namespace GUO.Notatree.Text
{
    /// <summary>What <see cref="PlayerFont"/> is asked for. Pure, so <c>tools/notatree_tests</c> checks it.</summary>
    internal static class FontPath
    {
        private const string Flag = "--font=", ClassicWord = "classic";

        /// <summary>What a font must have to write Portuguese, besides the letters of English.</summary>
        public const string Portuguese = "áàâãçéêíóôõúüÁÀÂÃÇÉÊÍÓÔÕÚÜªº";

        /// <summary>The file the player asked for, the last flag before the environment, or null.</summary>
        public static string Asked(string[] args, string environment)
        {
            string flag = args.LastOrDefault(arg => arg.StartsWith(Flag, StringComparison.Ordinal))?[Flag.Length..];
            string path = string.IsNullOrWhiteSpace(flag) ? environment : flag;
            return string.IsNullOrWhiteSpace(path) ? null : path.Trim();
        }

        /// <summary>Whether what was asked for is no file but the letters of the client data, everywhere.</summary>
        public static bool IsClassic(string asked) => string.Equals(asked, ClassicWord, StringComparison.OrdinalIgnoreCase);

        /// <summary>What a font lacks to write a page of ours whole: no word is in the letters of two fonts.</summary>
        public static string Missing(Func<char, bool> has)
            => string.Concat(Enumerable.Range('!', '~' - '!' + 1).Select(c => (char) c).Concat(Portuguese).Where(c => !has(c)));
    }
}
