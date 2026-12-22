// SPDX-License-Identifier: AGPL-3.0-or-later
// Checks for godot/GUO/src/Notatree/. Run: dotnet run --project tools/notatree_tests
// Moved from notatree-cuo 9387b92 tests/ClassicUO.UnitTests/Notatree/CapabilityHandshakeTests.cs,
// rewritten in the console style of GUO's own tools/*_tests.
using GUO.IO;
using GUO.Notatree.Agent;
using GUO.Notatree.Body;
using GUO.Notatree.Capabilities;
using GUO.Notatree.Gumps;
using GUO.Notatree.Mcp;
using GUO.UI.Authoring;

int checks = 0;
void Check(bool condition, string message) { checks++; if (!condition) throw new Exception("FAIL: " + message); }

// The handshake keeps its answer in static state; every block starts from a reset.

// Bits follow notatree-uo RFC-0017 §3 order.
{
    Capability[] inOrder =
    {
        Capability.UiTree, Capability.MapDefs, Capability.Patches, Capability.SkillsExt,
        Capability.ViewExt, Capability.UnicodeNames, Capability.AgentSurface, Capability.SlotsExt,
        Capability.BodyScale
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

// The client announces what it supports, and a new announcement forgets any earlier answer.
{
    Check(CapabilityHandshake.Supported == (Capability.AgentSurface | Capability.BodyScale),
        "the client announces the agent surface and body scale");
    CapabilityHandshake.Apply(Capability.AgentSurface);
    byte[] start = CapabilityHandshake.StartAnnouncement();
    Check(start.SequenceEqual(new byte[] { 0xBF, 0x00, 0x09, 0x4E, 0x54, 0x00, 0x00, 0x01, 0x40 }), "the announcement carries bits 6 and 8");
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
    Check(CapabilityHandshake.Describe(Capability.BodyScale) == "body_scale", "describe body_scale");
    Check(CapabilityHandshake.Describe(Capability.UiTree | Capability.AgentSurface | (Capability) (1u << 9)) == "ui_tree,agent_surface,bit9",
        "describe names bits and falls back to bitN");
}

// A body scale update: the bytes of notatree-uo's body_scale_0xbf_4e55_roundtrip_and_bounds,
// from the subcommand on.
{
    var p = new StackDataReader(new byte[] { 0x4E, 0x55, 0x00, 0x00, 0x12, 0x34, 0x00, 0x96 });
    Check(p.ReadUInt16BE() == BodyScale.Subcommand, "subcommand is NU");
    Check(BodyScale.TryRead(ref p, out uint serial, out ushort percent) && serial == 0x1234 && percent == 150,
        "serial and percentage are read big-endian");
}
foreach (ushort sent in new ushort[] { 0, 49, 50, 100, 250, 251, ushort.MaxValue })
{
    var p = new StackDataReader(new byte[] { 0, 0, 0, 1, (byte) (sent >> 8), (byte) sent });
    bool read = BodyScale.TryRead(ref p, out _, out ushort percent);
    Check(read == (sent is >= 50 and <= 250), $"{sent}% is {(read ? "read" : "refused")}");
    Check(percent == (read ? sent : BodyScale.Default), $"{sent}% leaves {percent}");
}
foreach (int length in new[] { 0, 5, 7 })
{
    var p = new StackDataReader(new byte[length]);
    Check(!BodyScale.TryRead(ref p, out _, out _), $"a {length}-byte body scale is refused");
}

// The body scales around the feet: they stay put, and the head moves in proportion.
{
    Check(BodyScale.FromFeet(300, 300, 250) == 300, "the feet do not move");
    Check(BodyScale.FromFeet(240, 300, 250) == 150, "60 pixels above the feet become 150");
    Check(BodyScale.FromFeet(310, 300, 50) == 305, "10 pixels right of the feet become 5");
    Check(BodyScale.FromFeet(241, 300, 100) == 241, "the default scale changes nothing");

    int top = -61, bottom = 3;
    BodyScale.ScaleSpan(ref top, ref bottom, 150);
    Check(top == -92 && bottom == 5, "bounds grow to whole pixels");
    BodyScale.ScaleSpan(ref top, ref bottom, 100);
    Check(top == -92 && bottom == 5, "the default scale keeps the bounds");
}

// Picking is the inverse of drawing: the pixel under the mouse is the one drawn there.
foreach (ushort percent in new ushort[] { 50, 75, 100, 135, 150, 250 })
for (int mouse = 100; mouse < 500; mouse++)
{
    int source = BodyScale.ToUnscaled(mouse, 300, percent);
    float from = BodyScale.FromFeet(source, 300, percent), to = BodyScale.FromFeet(source + 1, 300, percent);
    Check(from <= mouse + 0.501f && mouse + 0.499f <= to, $"{percent}%: pixel {mouse} picks source {source}");
}

// Only a fractional scale asks for the sharp sampling, and the water bits never look like it.
{
    Check(!BodyScale.IsFractional(100) && !BodyScale.IsFractional(200), "whole scales keep nearest");
    Check(BodyScale.IsFractional(50) && BodyScale.IsFractional(135) && BodyScale.IsFractional(250), "the others do not");
    Check(BodyScale.IsSharp(0x20) && BodyScale.IsSharp(0x22) && BodyScale.IsSharp(0xA1), "bit 5 alone is a sharp body");
    Check(!BodyScale.IsSharp(0x02) && !BodyScale.IsSharp(0x40) && !BodyScale.IsSharp(0x60), "water and its floor are not");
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

// Shard gumps drawn natively (Notatree/Gumps): what goes native, and what stays classic.
{
    // The shape of notatree-uo's moongate menu: a frame, a heading, a parchment entry and buttons.
    string layout = "{ page 0 }{ resizepic 0 0 5054 300 200 }{ text 20 15 0 0 }"
        + "{ resizepic 20 40 3000 200 24 }{ textentry 24 42 190 20 0 7 1 }"
        + "{ button 20 160 247 248 1 0 1 }{ button 120 160 241 242 1 0 0 }"
        + "{ checkbox 20 80 210 211 0 5 }";
    string[] lines = { "Where to?", "Britain" };
    GumpDocument doc = ShardGumpDocument.FromServer(0x1234, layout, lines, hue => hue == 0 ? "102030" : "ffffff");
    Check(doc != null, "a gump of known commands is drawn natively");
    Check(!doc.Modern && doc.Name == "", "classic art, no title");
    Check(doc.Width == 300 && doc.Height == 200, "the window is as big as its frame, not the editor canvas");
    Check(doc.Elements.Count(e => e.Kind == GumpElementKind.Panel && e.Graphic == 5054) == 1, "the resizepic keeps its art id");
    GumpElement heading = doc.Elements.Single(e => e.Kind == GumpElementKind.Label);
    Check(heading.Text == "Where to?" && heading.Color == "102030", "a label takes the text and the colour of its hue");
    Check(heading.FontSize == ShardGumpDocument.FontSize, "text uses UoTheme's font size");
    GumpElement entry = doc.Elements.Single(e => e.Kind == GumpElementKind.TextEntry);
    Check(entry.EntryId == 7 && entry.Text == "Britain", "a text entry keeps its id and starting text");
    Check(doc.Elements.Count(e => e.Kind == GumpElementKind.Button && !e.PageButton) == 2, "both reply buttons");
    Check(doc.Elements.Single(e => e.Kind == GumpElementKind.CheckBox).ReplyId == 5, "a switch keeps its id");
}
{
    // A hued gumppic is still raw in GUO's codec: the whole gump stays classic.
    Check(ShardGumpDocument.FromServer(1, "{ resizepic 0 0 5054 100 100 }{ gumppic 10 10 2001 hue=33 }", new string[0], null) == null,
        "a command without a native control keeps the gump classic");
    Check(ShardGumpDocument.FromServer(1, "{ resizepic 0 0 5054 100 100 }{ xmfhtmlgump 0 0 50 20 1011036 0 0 }", new string[0], null) == null,
        "cliloc text keeps the gump classic");
    Check(ShardGumpDocument.FromServer(1, "{ text 0 0 0 9 }", new[] { "only one line" }, null) == null,
        "a text index outside the table keeps the gump classic");
    Check(ShardGumpDocument.FromServer(1, "not a layout", new string[0], null) == null, "a malformed layout keeps the gump classic");
    Check(ShardGumpDocument.FromServer(1, "", new string[0], null) == null, "an empty layout keeps the gump classic");
}
{
    Check(ShardGumpDocument.LabelHue(0) == 1 && ShardGumpDocument.LabelHue(33) == 34, "labels draw the layout hue plus one");
    Check(ShardGumpDocument.Hex(0x00332211) == "112233", "a 0x00BBGGRR hue colour reads as RRGGBB");
}

Console.WriteLine($"notatree_tests: {checks} checks passed");
