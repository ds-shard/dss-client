// SPDX-License-Identifier: AGPL-3.0-or-later
// Checks for godot/GUO/src/Notatree/. Run: dotnet run --project tools/notatree_tests
// Moved from notatree-cuo 9387b92 tests/ClassicUO.UnitTests/Notatree/CapabilityHandshakeTests.cs,
// rewritten in the console style of GUO's own tools/*_tests.
using GUO.IO;
using GUO.Notatree.Agent;
using GUO.Notatree.Capabilities;
using GUO.Notatree.Mcp;

int checks = 0;
void Check(bool condition, string message) { checks++; if (!condition) throw new Exception("FAIL: " + message); }

// The handshake keeps its answer in static state; every block starts from a reset.

// Bits follow notatree-uo RFC-0017 §3 order.
{
    Capability[] inOrder =
    {
        Capability.UiTree, Capability.MapDefs, Capability.Patches, Capability.SkillsExt,
        Capability.ViewExt, Capability.UnicodeNames, Capability.AgentSurface, Capability.SlotsExt
    };
    for (int n = 0; n < inOrder.Length; n++)
        Check((uint) inOrder[n] == 1u << n, $"{inOrder[n]} is bit {n}");
}

// The announcement matches the server codec: the same bytes as notatree-uo's
// capabilities_0xbf_roundtrip_both_directions.
{
    byte[] expected = { 0xBF, 0x00, 0x09, 0x4E, 0x54, 0x00, 0x00, 0x00, 0x41 };
    Check(CapabilityHandshake.BuildAnnouncement(Capability.AgentSurface | Capability.UiTree).SequenceEqual(expected),
        "announcement bytes match the server codec");
}

// The client announces the agent surface, and a new announcement forgets any earlier answer.
{
    Check(CapabilityHandshake.Supported == Capability.AgentSurface, "the client announces the agent surface");
    CapabilityHandshake.Apply(Capability.AgentSurface);
    byte[] start = CapabilityHandshake.StartAnnouncement();
    Check(start.SequenceEqual(new byte[] { 0xBF, 0x00, 0x09, 0x4E, 0x54, 0x00, 0x00, 0x00, 0x40 }), "the announcement carries bit 6");
    Check(!CapabilityHandshake.Answered, "a new announcement forgets the last answer");
}

// Nothing is accepted until the server answers.
{
    CapabilityHandshake.Reset();
    Check(!CapabilityHandshake.Answered, "not answered after reset");
    Check(CapabilityHandshake.Accepted == Capability.None, "nothing accepted after reset");
    Check(!CapabilityHandshake.Has(Capability.AgentSurface), "agent surface not accepted after reset");
    Check(!CapabilityHandshake.Has(Capability.None), "None is never 'had'");
}

// An answer is read after the subcommand.
{
    CapabilityHandshake.Reset();
    byte[] answer = { 0x4E, 0x54, 0x00, 0x00, 0x00, 0x40 };
    var p = new StackDataReader(answer);
    Check(p.ReadUInt16BE() == CapabilityHandshake.Subcommand, "subcommand is NT");
    CapabilityHandshake.OnAnswer(ref p);
    Check(CapabilityHandshake.Answered, "the answer is recorded");
    Check(CapabilityHandshake.Has(Capability.AgentSurface), "the agent surface is accepted");
}

// An empty answer leaves the client plain.
{
    CapabilityHandshake.Reset();
    CapabilityHandshake.Apply(Capability.None);
    Check(CapabilityHandshake.Answered, "an empty answer still counts as answered");
    Check(CapabilityHandshake.Accepted == Capability.None, "an empty answer accepts nothing");
}

// The server cannot add bits the client did not announce.
{
    CapabilityHandshake.Reset();
    CapabilityHandshake.Apply(Capability.UiTree | Capability.AgentSurface | (Capability) (1u << 20));
    Check(CapabilityHandshake.Accepted == Capability.AgentSurface, "accepted is narrowed to the supported set");
    Check(!CapabilityHandshake.Has(Capability.UiTree), "ui_tree is not accepted");
}

// A malformed answer is ignored.
foreach (int payloadLength in new[] { 0, 3, 5 })
{
    CapabilityHandshake.Reset();
    var p = new StackDataReader(new byte[payloadLength]);
    CapabilityHandshake.OnAnswer(ref p);
    Check(!CapabilityHandshake.Answered, $"a {payloadLength}-byte answer is ignored");
}

// Describe names bits like the server.
{
    Check(CapabilityHandshake.Describe(Capability.None) == "none", "describe none");
    Check(CapabilityHandshake.Describe(Capability.UiTree | Capability.AgentSurface | (Capability) (1u << 9)) == "ui_tree,agent_surface,bit9",
        "describe names bits and falls back to bitN");
}

// Agent options come from Godot's user arguments, one --name=value token each, beside GUO's own.
// Parse is one-shot static state, so this block runs it once with every option.
{
    Environment.SetEnvironmentVariable("NOTATREE_POI_DIR", "/from/env");
    AgentOptions.Parse(new[] { "--account", "bob", "--cmdfile=/tmp/a", "--logfile=/tmp/b", "--statefile=/tmp/c",
        "--worldfile=/tmp/d", "--poi-dir=", "--autologin" });
    Check(AgentOptions.Enabled, "a file option turns the agent on");
    Check(AgentOptions.CommandFile == "/tmp/a" && AgentOptions.LogFile == "/tmp/b", "command and log files");
    Check(AgentOptions.StateFile == "/tmp/c" && AgentOptions.WorldFile == "/tmp/d", "state and world files");
    Check(AgentOptions.PoiDirectory == "/from/env", "an empty --poi-dir= falls back to NOTATREE_POI_DIR");
}

// The MCP agent command reads its output back out of the agent log (moved from notatree-cuo's
// McpProtocolTests).
{
    var reader = new AgentCommandLog.Reader("  where  ");
    Check(!reader.Feed("[10:00:00.000] earlier output"), "output before the echo is skipped");
    Check(!reader.Feed("[10:00:00.001] [CMD] where"), "the echo starts the command");
    Check(!reader.Feed("[10:00:00.002] 1000 2000 0"), "a printed line is collected");
    Check(reader.Feed("[10:00:00.003] [CMD-END] where ok"), "the end bracket finishes it");
    Check(reader.Error == null && reader.Lines.SequenceEqual(new[] { "1000 2000 0" }), "ok with the printed line");
}
{
    var reader = new AgentCommandLog.Reader("bogus");
    reader.Feed("[10:00:00.000] [CMD] bogus");
    Check(reader.Feed("[10:00:00.001] [CMD-END] bogus error: unknown command"), "an error ends the command");
    Check(reader.Error == "unknown command", "the error text is kept");
}
{
    var reader = new AgentCommandLog.Reader("say hi");
    reader.Feed("[10:00:00.000] [CMD] say hi");
    Check(!reader.Feed("[10:00:00.001] Someone: [CMD-END] say hi ok"), "the marker inside server text is not the end");
    Check(reader.Feed("[10:00:00.002] [CMD-END] say hi ok") && reader.Lines.Count == 1, "the real end bracket is");
}

Console.WriteLine($"notatree_tests: {checks} checks passed");
