// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;

namespace GUO.Notatree.Text
{
    /// <summary>What <see cref="PlayerFont"/> is asked for. Pure, so <c>tools/notatree_tests</c> checks it.</summary>
    internal static class FontPath
    {
        private const string Flag = "--font=";

        /// <summary>The file the player asked for, the last flag before the environment, or null.</summary>
        public static string Asked(string[] args, string environment)
        {
            string flag = args.LastOrDefault(arg => arg.StartsWith(Flag, StringComparison.Ordinal))?[Flag.Length..];
            string path = string.IsNullOrWhiteSpace(flag) ? environment : flag;
            return string.IsNullOrWhiteSpace(path) ? null : path.Trim();
        }

        /// <summary>Whether two names are one family: a file may say "AnCorp" for "An Corp".</summary>
        public static bool SameFamily(string a, string b)
        {
            static string Bare(string name) => string.Concat((name ?? "").Where(char.IsLetterOrDigit)).ToLowerInvariant();
            return Bare(a) == Bare(b);
        }
    }
}
