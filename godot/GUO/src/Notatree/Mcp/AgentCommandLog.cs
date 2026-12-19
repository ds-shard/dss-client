// SPDX-License-Identifier: BSD-2-Clause
// Moved from notatree-cuo 9387b92 src/ClassicUO.Client/Notatree/Mcp/McpProtocol.cs (the agent command output part).

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace GUO.Notatree.Mcp
{
    /// <summary>Reads one agent command's output back out of the agent log. No engine types, so it is tested alone.</summary>
    internal static class AgentCommandLog
    {
        // -------------------------------------------------------------------------------------------
        // Agent command output. The log brackets a command's own printing with `[CMD] line` and
        // `[CMD-END] line ok` (or `error: ...`); every line starts with an `[HH:mm:ss.fff] ` stamp.
        // Same contract as cli/uo/commands.py `call`.

        private static readonly Regex Stamp = new(@"^\[\d{2}:\d{2}:\d{2}\.\d{3}\] ", RegexOptions.Compiled);

        /// <summary>A command line as the agent log echoes it: trimmed, inner runs of spaces kept.</summary>
        public static string Normalize(string line) => line.Trim();

        public sealed class Reader
        {
            private readonly string _echo;
            private readonly string _end;
            private bool _started;

            public Reader(string line)
            {
                line = Normalize(line);
                _echo = "[CMD] " + line;
                _end = "[CMD-END] " + line + " ";
            }

            public List<string> Lines { get; } = new();

            /// <summary>Set once the end bracket is seen.</summary>
            public bool Done { get; private set; }

            /// <summary>Null for ok, else the error text.</summary>
            public string Error { get; private set; }

            /// <summary>Feeds one raw log line. Returns true when the command has finished.</summary>
            public bool Feed(string raw)
            {
                if (Done)
                {
                    return true;
                }

                // Anchor at the start of the line after the stamp: server text (a `say`, a gump) is
                // echoed into the same log and may contain the marker anywhere else.
                string text = Stamp.Replace(raw, string.Empty, 1).TrimEnd();

                if (!_started)
                {
                    _started = text == _echo;

                    return false;
                }

                if (text.StartsWith(_end, StringComparison.Ordinal))
                {
                    string outcome = text.Substring(_end.Length);
                    Done = true;
                    Error = outcome == "ok" ? null : outcome.StartsWith("error: ", StringComparison.Ordinal) ? outcome.Substring(7) : outcome;

                    return true;
                }

                Lines.Add(text);

                return false;
            }
        }
    }
}
