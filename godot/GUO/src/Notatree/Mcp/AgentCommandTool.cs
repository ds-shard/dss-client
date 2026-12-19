// SPDX-License-Identifier: BSD-2-Clause
// Moved from notatree-cuo 9387b92 src/ClassicUO.Client/Notatree/Mcp/McpHost.cs and McpProtocol.cs:
// the cuo_command tool, notatree's addition to the client MCP it ported from GUO. GUO's own MCP
// (Automation/McpHost.cs) already has the rest, so only this tool moves, as notatree_command.

using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GUO.Notatree.Agent;

namespace GUO.Notatree.Mcp
{
    /// <summary>
    /// The MCP tool <c>notatree_command</c>: runs one agent command and returns the lines it
    /// printed, read back from the agent log between its <c>[CMD]</c> and <c>[CMD-END]</c> lines.
    /// GUO's <c>McpHost</c> lists it and hands it each call. The wait runs off the game thread
    /// and completes the reply itself.
    /// </summary>
    internal static class AgentCommandTool
    {
        public const string Name = "notatree_command";

        public const string Description =
            "Run one notatree agent command (try 'help') and return the lines it printed. Needs the client started with --agent " +
            "(launchers/notatree/agent.sh). A returned 'ok' means the handler finished, not that the server agreed: check state " +
            "afterwards. timeout: seconds, 1..120, default 15.";

        public const string Schema =
            "{\"type\":\"object\",\"properties\":{\"line\":{\"type\":\"string\",\"minLength\":1,\"maxLength\":512}," +
            "\"timeout\":{\"type\":\"integer\",\"minimum\":1,\"maximum\":120}},\"required\":[\"line\"],\"additionalProperties\":false}";

        // One command at a time from MCP, like cli/uo's lock: two in flight would share brackets.
        private static readonly SemaphoreSlim CommandLock = new(1, 1);

        /// <summary>
        /// Starts the command and completes <paramref name="reply"/> when it ends, fails or times
        /// out. Returns at once; call it on the game thread.
        /// </summary>
        public static void Start(JsonElement args, TaskCompletionSource<object> reply, CancellationToken cancel)
        {
            if (args.ValueKind != JsonValueKind.Object || !args.TryGetProperty("line", out var lineArg) || lineArg.ValueKind != JsonValueKind.String)
            {
                reply.TrySetResult(Text("notatree_command needs a line.", true));

                return;
            }

            string line = AgentCommandLog.Normalize(lineArg.GetString());
            int timeout = args.TryGetProperty("timeout", out var t) && t.ValueKind == JsonValueKind.Number && t.TryGetInt32(out int n) ? n : 15;

            if (line.Length == 0 || line.Length > 512 || line.IndexOfAny(new[] { '\n', '\r' }) >= 0 || timeout < 1 || timeout > 120)
            {
                reply.TrySetResult(Text("notatree_command needs one line of at most 512 characters and a timeout of 1..120 seconds.", true));

                return;
            }

            AgentHost agent = AgentHost.Instance;

            if (agent == null)
            {
                reply.TrySetResult(Text("The agent is not running: start the client with --agent (launchers/notatree/agent.sh).", true));

                return;
            }

            string log = AgentOptions.LogFile ?? Daemon.DEFAULT_LOG_FILE;

            _ = Task.Run(async () =>
            {
                try
                {
                    reply.TrySetResult(await Run(agent, line, log, timeout, cancel));
                }
                catch (OperationCanceledException)
                {
                    reply.TrySetCanceled();
                }
                catch (Exception e)
                {
                    reply.TrySetResult(Text($"notatree_command failed ({e.GetType().Name}).", true));
                }
            });
        }

        private static async Task<object> Run(AgentHost agent, string line, string log, int timeout, CancellationToken cancel)
        {
            await CommandLock.WaitAsync(cancel);

            try
            {
                long offset = File.Exists(log) ? new FileInfo(log).Length : 0;
                var reader = new AgentCommandLog.Reader(line);
                string carry = string.Empty;
                DateTime until = DateTime.UtcNow.AddSeconds(timeout);

                agent.Enqueue(line);

                while (DateTime.UtcNow < until)
                {
                    cancel.ThrowIfCancellationRequested();

                    if (File.Exists(log) && new FileInfo(log).Length > offset)
                    {
                        string chunk;

                        using (var file = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                        {
                            file.Seek(offset, SeekOrigin.Begin);
                            using var text = new StreamReader(file, Encoding.UTF8);
                            chunk = carry + await text.ReadToEndAsync(cancel);
                            offset = file.Position;
                        }

                        string[] parts = chunk.Split('\n');
                        carry = parts[^1];

                        for (int i = 0; i < parts.Length - 1; i++)
                        {
                            if (reader.Feed(parts[i]))
                            {
                                string body = string.Join("\n", reader.Lines);

                                return reader.Error == null
                                    ? Text(body.Length == 0 ? "ok" : body + "\nok")
                                    : Text((body.Length == 0 ? string.Empty : body + "\n") + "error: " + reader.Error, true);
                            }
                        }
                    }

                    await Task.Delay(10, cancel);
                }

                return Text($"No end of the command within {timeout} s. It may still be running; read state before sending it again.", true);
            }
            finally
            {
                CommandLock.Release();
            }
        }

        /// <summary>The MCP tool result shape GUO's host uses.</summary>
        private static object Text(string text, bool isError = false) => new { content = new[] { new { type = "text", text } }, isError };
    }
}
