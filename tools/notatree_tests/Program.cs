// SPDX-License-Identifier: AGPL-3.0-or-later
// Checks for godot/GUO/src/Notatree/. Run: dotnet run --project tools/notatree_tests
// Moved from notatree-cuo 9387b92 tests/ClassicUO.UnitTests/Notatree/CapabilityHandshakeTests.cs,
// rewritten in the console style of GUO's own tools/*_tests.
using GUO.IO;
using GUO.Notatree.Capabilities;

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

// Nothing is supported until a shard feature lands (the agent surface is notatree-guo #4),
// so the announcement carries no bits and forgets any earlier answer.
{
    Check(CapabilityHandshake.Supported == Capability.None, "no bits are supported yet");
    CapabilityHandshake.Apply(Capability.AgentSurface);
    byte[] start = CapabilityHandshake.StartAnnouncement();
    Check(start.SequenceEqual(new byte[] { 0xBF, 0x00, 0x09, 0x4E, 0x54, 0x00, 0x00, 0x00, 0x00 }), "the announcement is empty");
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
    // The server offered the agent surface, but this client did not announce it.
    Check(!CapabilityHandshake.Has(Capability.AgentSurface), "an unannounced bit is dropped");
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
    Check(CapabilityHandshake.Accepted == (CapabilityHandshake.Supported & (Capability.UiTree | Capability.AgentSurface)),
        "accepted is narrowed to the supported set");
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

Console.WriteLine($"notatree_tests: {checks} checks passed");
