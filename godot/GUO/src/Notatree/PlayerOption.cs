// SPDX-License-Identifier: AGPL-3.0-or-later

using System;

namespace GUO.Notatree
{
    /// <summary>
    /// A shard feature the player can switch: <c>--name</c> or <c>--no-name</c> after <c>--</c>, else
    /// its environment variable (<c>1</c>/<c>true</c> or <c>0</c>/<c>false</c>), else its default.
    /// Pure: no engine, so <c>tools/notatree_tests</c> checks it.
    /// </summary>
    internal static class PlayerOption
    {
        /// <summary>The last of the two flags wins, as a launcher's flags come before the player's.</summary>
        public static bool Read(string[] args, string name, string environment, bool byDefault)
        {
            bool? asked = null;
            foreach (string arg in args)
            {
                if (arg == "--" + name)
                    asked = true;
                else if (arg == "--no-" + name)
                    asked = false;
            }

            return asked ?? environment?.Trim().ToLowerInvariant() switch
            {
                "1" or "true" => true,
                "0" or "false" => false,
                _ => byDefault,
            };
        }
    }
}
