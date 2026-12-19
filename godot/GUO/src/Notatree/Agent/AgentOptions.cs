// SPDX-License-Identifier: AGPL-3.0-or-later

using System;

namespace GUO.Notatree.Agent
{
    /// <summary>
    /// The agent's command-line options, read from Godot's user arguments (after <c>--</c>).
    /// notatree-cuo kept these on <c>CUOEnviroment</c> and in <c>AgentSettings</c>; here they live
    /// in our own code, so GUO's argument parser needs no change. It prints and skips options it
    /// does not know, so each one is a single <c>--name=value</c> token.
    ///
    /// Logging in is GUO's own job: <c>--host</c>, <c>--port</c>, <c>--account</c>,
    /// <c>--autologin</c> and <c>--character</c>, with the password from <c>--password</c> or, kept
    /// out of <c>ps</c>, from <c>UO_SHARD_OWNER</c>/<c>UO_SHARD_OWNER_PASSWORD</c> in the environment.
    /// The launcher <c>launchers/notatree/agent.sh</c> reads the account from the repo-root
    /// <c>.env</c> (<c>UO_USER</c>, <c>UO_PASS</c>) and passes it on that way, as notatree-cuo's
    /// <c>AgentSettings</c> did.
    /// </summary>
    internal static class AgentOptions
    {
        /// <summary>Host the command engine and its file daemon (<c>--agent</c>).</summary>
        public static bool Enabled { get; private set; }

        /// <summary><c>--cmdfile=PATH</c>; null means <see cref="Files.Daemon.DEFAULT_COMMAND_FILE"/>.</summary>
        public static string CommandFile { get; private set; }

        /// <summary><c>--logfile=PATH</c>; null means <see cref="Files.Daemon.DEFAULT_LOG_FILE"/>.</summary>
        public static string LogFile { get; private set; }

        /// <summary><c>--statefile=PATH</c>; null keeps the state file's default.</summary>
        public static string StateFile { get; private set; }

        /// <summary><c>--worldfile=PATH</c>; null keeps the world file's default.</summary>
        public static string WorldFile { get; private set; }

        /// <summary>
        /// <c>--poi-dir=PATH</c>, else the <c>NOTATREE_POI_DIR</c> environment variable: the one
        /// place POI data comes from (notatree-cuo's <c>poi_directory</c> in settings.json).
        /// </summary>
        public static string PoiDirectory { get; private set; }

        public static void Parse(string[] userArgs)
        {
            foreach (string arg in userArgs ?? Array.Empty<string>())
            {
                if (arg == "--agent")
                {
                    Enabled = true;
                }
                else if (Value(arg, "--cmdfile=", out string v))
                {
                    CommandFile = v;
                    Enabled = true;
                }
                else if (Value(arg, "--logfile=", out v))
                {
                    LogFile = v;
                    Enabled = true;
                }
                else if (Value(arg, "--statefile=", out v))
                {
                    StateFile = v;
                    Enabled = true;
                }
                else if (Value(arg, "--worldfile=", out v))
                {
                    WorldFile = v;
                    Enabled = true;
                }
                else if (Value(arg, "--poi-dir=", out v))
                {
                    PoiDirectory = v;
                }
            }

            if (string.IsNullOrWhiteSpace(PoiDirectory))
            {
                PoiDirectory = Environment.GetEnvironmentVariable("NOTATREE_POI_DIR");
            }
        }

        private static bool Value(string arg, string prefix, out string value)
        {
            value = null;

            if (!arg.StartsWith(prefix, StringComparison.Ordinal) || arg.Length == prefix.Length)
            {
                return false;
            }

            value = arg.Substring(prefix.Length);

            return true;
        }
    }
}
