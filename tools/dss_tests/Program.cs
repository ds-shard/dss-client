// SPDX-License-Identifier: AGPL-3.0-or-later
// Checks for godot/GUO/src/Dss/. Run: dotnet run --project tools/dss_tests
// Moved from the project's earlier ClassicUO client, 9387b92 CapabilityHandshakeTests.cs,
// rewritten in the console style of GUO's own tools/*_tests.
using GUO.IO;
using GUO.Dss;
using GUO.Dss.Agent;
using GUO.Dss.Body;
using GUO.Dss.Capabilities;
using GUO.Dss.Focus;
using GUO.Dss.Gumps;
using GUO.Dss.Hud;
using GUO.Dss.Keys;
using GUO.Dss.LiveMap;
using GUO.Dss.Miasma;
using GUO.Dss.Mcp;
using GUO.Dss.ShardUi;
using GUO.Dss.Sight;
using GUO.Dss.Skills;
using GUO.Dss.Text;
using GUO.Dss.Ui;
using GUO.UI.Authoring;

int checks = 0;
void Check(bool condition, string message) { checks++; if (!condition) throw new Exception("FAIL: " + message); }

// The handshake keeps its answer in static state; every block starts from a reset.

// Bits follow dss RFC-0017 §3 order.
{
    Capability[] inOrder =
    {
        Capability.UiTree, Capability.MapDefs, Capability.Patches, Capability.SkillsExt,
        Capability.ViewExt, Capability.UnicodeNames, Capability.AgentSurface, Capability.SlotsExt,
        Capability.BodyScale, Capability.MiasmaGrey, Capability.MenuText, Capability.BimStructures,
        Capability.FieldOfView
    };
    for (int n = 0; n < inOrder.Length; n++)
        Check((uint) inOrder[n] == 1u << n, $"{inOrder[n]} is bit {n}");
}

// The announcement matches the server codec: the same bytes as dss's
// capabilities_0xbf_roundtrip_both_directions.
{
    byte[] expected = { 0xBF, 0x00, 0x09, 0x4E, 0x54, 0x00, 0x00, 0x00, 0x41 };
    Check(CapabilityHandshake.BuildAnnouncement(Capability.AgentSurface | Capability.UiTree).SequenceEqual(expected),
        "announcement bytes match the server codec");
}

// The client announces what it supports, and a new announcement forgets any earlier answer.
{
    Check(CapabilityHandshake.Supported == (Capability.AgentSurface | Capability.BodyScale | Capability.MiasmaGrey | Capability.UiTree | Capability.MenuText | Capability.SkillsExt | Capability.BimStructures | Capability.FieldOfView | Capability.MapDefs),
        "the client announces the agent surface, body scale, the miasma's grey, the shard's windows, what can be done with a thing, the shard's skills, BIM-lite structures, what the player sees and maps of the shard's own land");
    CapabilityHandshake.Apply(Capability.AgentSurface);
    byte[] start = CapabilityHandshake.StartAnnouncement();
    Check(start.SequenceEqual(new byte[] { 0xBF, 0x00, 0x09, 0x4E, 0x54, 0x00, 0x00, 0x1F, 0x4B }), "the announcement carries bits 0, 1, 3, 6, 8, 9, 10, 11 and 12");
    Check(!CapabilityHandshake.Answered, "a new announcement forgets the last answer");
    start = CapabilityHandshake.StartAnnouncement(Capability.UiTree);
    Check(start.SequenceEqual(new byte[] { 0xBF, 0x00, 0x09, 0x4E, 0x54, 0x00, 0x00, 0x1F, 0x4A }), "what the player switched off is not announced");
    CapabilityHandshake.Apply(CapabilityHandshake.Supported);
    Check(!CapabilityHandshake.Has(Capability.UiTree) && CapabilityHandshake.Has(Capability.BodyScale), "nor accepted, whatever the shard answers");
    CapabilityHandshake.StartAnnouncement();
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
    CapabilityHandshake.Apply(Capability.Patches | Capability.AgentSurface | (Capability) (1u << 20));
    Check(CapabilityHandshake.Accepted == Capability.AgentSurface, "accepted is narrowed to the supported set");
    Check(!CapabilityHandshake.Has(Capability.Patches), "patches is not accepted");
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
    Check(CapabilityHandshake.Describe(Capability.MiasmaGrey) == "miasma_grey", "describe miasma_grey");
    Check(CapabilityHandshake.Describe(Capability.UiTree | Capability.AgentSurface | Capability.MenuText | Capability.BimStructures | Capability.FieldOfView | (Capability) (1u << 13)) == "ui_tree,agent_surface,menu_text,bim_structures,field_of_view,bit13",
        "describe names bits and falls back to bitN");
}

// A body scale update: the bytes of dss's body_scale_0xbf_4e55_roundtrip_and_bounds,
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

// The miasma's grey: one byte, 0 or 1, and nothing else.
foreach (byte[] payload in new[] { new byte[0], new byte[] { 2 }, new byte[] { 255 }, new byte[] { 1, 0 } })
{
    var p = new StackDataReader(payload);
    Check(!MiasmaFilter.TryRead(ref p, out _), $"a miasma update of [{string.Join(",", payload)}] is refused");
}
foreach (byte sent in new byte[] { 0, 1 })
{
    var p = new StackDataReader(new byte[] { 0x4E, 0x56, sent });
    Check(p.ReadUInt16BE() == MiasmaFilter.Subcommand, "subcommand is NV");
    Check(MiasmaFilter.TryRead(ref p, out bool grey) && grey == (sent == 1), $"miasma update {sent} is read");
}

// The world is grey only on a server that accepted the bit, and a new connection starts clear.
{
    CapabilityHandshake.StartAnnouncement();
    MiasmaFilter.Set(true);
    Check(!MiasmaFilter.Active, "no grey before the server answers");
    CapabilityHandshake.Apply(Capability.BodyScale);
    Check(!MiasmaFilter.Active, "no grey when the server did not accept the bit");
    CapabilityHandshake.Apply(Capability.MiasmaGrey);
    Check(MiasmaFilter.Active, "grey once it did");
    MiasmaFilter.Set(false);
    Check(!MiasmaFilter.Active, "and clear again on leaving");
    MiasmaFilter.Set(true);
    CapabilityHandshake.StartAnnouncement();
    CapabilityHandshake.Apply(Capability.MiasmaGrey);
    Check(!MiasmaFilter.Active, "a new connection forgets the grey");
    CapabilityHandshake.Reset();
}

// The lookup table: grey everywhere, black and white kept, and laid out as lut.gdshader reads it.
{
    const int n = MiasmaFilter.LutSize;
    byte[] lut = MiasmaFilter.BuildLut();
    Check(lut.Length == n * n * n * 3, "the table has every colour");
    bool allGrey = true;
    for (int i = 0; i < lut.Length; i += 3) allGrey &= lut[i] == lut[i + 1] && lut[i] == lut[i + 2];
    Check(allGrey, "no colour is left");
    Check(lut[0] == 0 && lut[^1] == 255, "black and white stay");
    int At(int r, int g, int b) => lut[(g * n * n + b * n + r) * 3];
    Check(At(n - 1, 0, 0) == MiasmaFilter.Grey(255, 0, 0) && At(0, n - 1, 0) == MiasmaFilter.Grey(0, 255, 0)
        && At(0, 0, n - 1) == MiasmaFilter.Grey(0, 0, 255), "red runs across a tile, green down it, blue by tile");
    Check(At(0, n - 1, 0) > At(n - 1, 0, 0) && At(n - 1, 0, 0) > At(0, 0, n - 1), "green is brightest, blue darkest");
}

// Agent options come from Godot's user arguments, one --name=value token each, beside GUO's own.
// Parse is one-shot static state, so this block runs it once with every option.
{
    Environment.SetEnvironmentVariable("DSS_POI_DIR", "/from/env");
    AgentOptions.Parse(new[] { "--account", "bob", "--cmdfile=/tmp/a", "--logfile=/tmp/b", "--statefile=/tmp/c",
        "--worldfile=/tmp/d", "--poi-dir=", "--autologin" });
    Check(AgentOptions.Enabled, "a file option turns the agent on");
    Check(AgentOptions.CommandFile == "/tmp/a" && AgentOptions.LogFile == "/tmp/b", "command and log files");
    Check(AgentOptions.StateFile == "/tmp/c" && AgentOptions.WorldFile == "/tmp/d", "state and world files");
    Check(AgentOptions.PoiDirectory == "/from/env", "an empty --poi-dir= falls back to DSS_POI_DIR");
}

// The MCP agent command reads its output back out of the agent log (moved from the old ClassicUO client's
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

// What the player can switch: the last flag, else the environment, else the default.
{
    bool Read(string environment, bool byDefault, params string[] args) => PlayerOption.Read(args, "orbs", environment, byDefault);
    Check(Read(null, true) && !Read(null, false), "nobody asked: the default");
    Check(!Read(null, true, "--agent", "--no-orbs") && Read(null, false, "--orbs"), "a flag decides");
    Check(Read("0", false, "--no-orbs", "--orbs") && !Read("1", true, "--orbs", "--no-orbs"), "the last flag wins, over the environment too");
    Check(!Read("0", true) && !Read(" False ", true) && Read("1", false) && Read("TRUE", false), "the environment beats the default");
    Check(Read("", true) && Read("maybe", true) && Read(null, true, "--orbsy", "orbs"), "anything else asks for nothing");
}

// The player's own font: the last flag, else the environment, else the installed one.
{
    string[] none = Array.Empty<string>();
    Check(FontPath.Asked(none, null) == null && FontPath.Asked(new[] { "--font=", "--fonts=x" }, " ") == null, "nobody asked for a file");
    Check(FontPath.Asked(new[] { "--font=/a b.otf", "--font=/c.ttf" }, "/d.otf") == "/c.ttf", "the last flag wins, over the environment too");
    Check(FontPath.Asked(new[] { "--orbs" }, "/d.otf") == "/d.otf", "the environment names a file");
    Check(FontPath.IsClassic("classic") && FontPath.IsClassic("Classic") && !FontPath.IsClassic("/fonts/classic.ttf") && !FontPath.IsClassic(null), "the client data's own letters have a name, not a path");
    Check(FontPath.Missing(_ => true) == "" && FontPath.Missing(c => c is not ('ã' or 'º' or ';')) == ";ãº", "a font that cannot write Portuguese says what it lacks");
}

// Our letters in ClassicUO's text: painted in cells of the art, with the pixels of the screen.
{
    static Drawing Drawn(int left, int top, params string[] rows) => new(left, top, rows[0].Length, rows.Length, string.Concat(rows).Select(c => c == '#' ? (byte) 255 : c == '+' ? (byte) 128 : (byte) 0).ToArray(), rows[0].Length + 1);
    static string Seen(Picture p, int density) => string.Join("/", Enumerable.Range(0, p.Height * density).Select(y => string.Concat(Enumerable.Range(0, p.Width * density).Select(x => p.Pixels[y * p.Width * density + x] switch { 0 => '.', 0xFF0000FF => '#', 0xFF000000 => 'o', _ => '+' }))));

    Drawing stem = Drawn(0, -3, "#", "#", "#");
    Picture plain = stem.Paint(1, 1, 5, 0xFF0000FF, 0, 0f);
    Check(plain is { Left: 1, Top: 2, Width: 1, Height: 3 } && Seen(plain, 1) == "#/#/#", "a letter stands on its baseline, at the pen");
    Picture fine = stem.Paint(2, 1, 5, 0xFF0000FF, 0, 0f);
    Check(fine is { Left: 0, Top: 1, Width: 1, Height: 2 } && Seen(fine, 2) == ".#/.#/.#/..", "at a density of 2 it keeps its own pixels, in whole cells of the art");
    Check(stem.Paint(2, -1, 1, 0xFF0000FF, 0, 0f) is { Left: -1, Top: -1 }, "what is left of the line and above it stays there");
    Check(Seen(stem.Paint(1, 1, 5, 0xFF0000FF, 0xFF000000, 1.5f), 1) is { } rimmed && rimmed.Split('/')[2] == "o#o" && rimmed.Count(c => c == '#') == 3, "an outline goes around the ink and never over it");
    Check(Drawn(0, -1, "+").Paint(1, 0, 1, 0xFFFFFFFF, 0, 0f).Pixels[0] == 0x80808080, "a soft edge has its colour multiplied by its cover");
    Drawing slanted = Drawn(0, -10, Enumerable.Repeat("#", 10).ToArray()).Slanted();
    Check(slanted[slanted.Width - 1, 0] == 255 && slanted[0, 9] == 255 && slanted.Width == 3 && slanted.Cover.Count(c => c == 255) == 10, "a slanted letter leans to the right and loses nothing");
}

// Shard gumps drawn natively (Dss/Gumps): what goes native, and what stays classic.
{
    var art = new GumpArt
    {
        TextColor = hue => hue == 0 ? "102030" : "ffffff",
        Cliloc = number => number switch { 1044002 => "<CENTER>BLACKSMITHY MENU</CENTER>", 1011036 => "OKAY", _ => null },
        Size = id => id == 9999 ? (0, 0) : (30, 22),
    };
    string why = null;
    ShardGump Read(string layout, params string[] lines) => ShardGump.Read(layout, lines, art, out why);
    GumpElement Only(ShardGump gump, GumpElementKind kind) => gump.Document.Elements.Single(e => e.Kind == kind);

    ShardGump menu = Read("{ page 0 }{ resizepic 0 0 5054 300 200 }{ text 20 15 0 0 }"
        + "{ resizepic 20 40 3000 200 24 }{ textentry 24 42 190 20 0 7 1 }"
        + "{ button 20 160 247 248 1 0 1 }{ button 120 160 241 242 1 0 0 }{ checkbox 20 80 210 211 0 5 }",
        "Where to?", "Britain");
    Check(menu != null && menu.CanClose && menu.CanMove, "a gump of known commands is drawn natively");
    Check(!menu.Document.Modern && menu.Document.Name == "", "classic art, no title");
    Check(menu.Document.Width == 300 && menu.Document.Height == 200, "the window is as big as its frame, not the editor canvas");
    Check(menu.Document.Elements.Count(e => e.Kind == GumpElementKind.Panel) == 2, "the frames keep their art");
    GumpElement heading = Only(menu, GumpElementKind.Label);
    Check(heading.Text == "Where to?" && heading.Color == "102030" && heading.FontSize == ShardGump.FontSize, "a label takes the text, colour and size of a classic one");
    Check(Only(menu, GumpElementKind.TextEntry) is { EntryId: 7, Text: "Britain" }, "a text entry keeps its id and starting text");
    Check(menu.Document.Elements.Count(e => e.Kind == GumpElementKind.Button && !e.PageButton && e.Width == 30 && e.Height == 22) == 2, "a button is as big as its picture");
    Check(Only(menu, GumpElementKind.CheckBox).ReplyId == 5, "a switch keeps its id");
    Check(Read("{ resizepic 0 0 5054 300 200 }{ text 250 0 0 0 }", new string('w', 40)).Document.Width == 300, "a long line does not widen the frame");
    Check(Read("{ noclose }{ nomove }{ resizepic 0 0 5054 9 9 }") is { CanClose: false, CanMove: false }, "the shard may forbid closing and moving");

    // The shard's own craft menu: text by number, tiled black panes the world shows through.
    ShardGump craft = Read("{ resizepic 0 0 5054 530 437 }{ gumppictiled 10 10 510 22 2624 }{ gumppictiled 10 500 9 9 2624 }"
        + "{ checkertrans 10 10 510 417 }{ xmfhtmlgumpcolor 10 12 510 20 1044002 0 0 32767 }{ button 15 402 4017 4019 1 0 0 }\0");
    GumpElement title = Only(craft, GumpElementKind.Html);
    Check(title.Text == "BLACKSMITHY MENU" && title.Color == "ffffff" && title.Width == 510 && craft.Centred.Contains(title.Id), "text by number, its colour and its middle");
    Check(craft.Shades.Count == 1 && craft.Faded.Count == 2, "a see-through pane fades what is under it, and only that");
    Check(!craft.Faded.Contains(title.Id) && craft.Scrolled.Count == 0, "and not what comes after it");
    Check(Only(Read("{ xmfhtmlgump 5 5 200 20 1011036 0 0 }"), GumpElementKind.Html) is { Text: "OKAY", Color: "010101" }, "text by number is black by itself");

    // A block of HTML: its colour, its parchment and its scroll bar.
    Check(Only(Read("{ htmlgump 0 0 90 20 0 0 0 }", "<BASEFONT COLOR=#FFCC00>a &lt;b&gt;<br>c</BASEFONT>"), GumpElementKind.Html)
        is { Color: "ffcc00", Text: "a &lt;b&gt;\nc" }, "BASEFONT colours it, and what looks like a tag after that is text");
    ShardGump book = Read("{ htmlgump 10 10 200 100 0 1 1 }", "words");
    Check(Only(book, GumpElementKind.Panel) is { X: 10, Width: 184, Height: 100 }, "a background is a sheet under the text");
    Check(Only(book, GumpElementKind.Html) is { X: 14, Width: 192, Color: "010101" } && book.Scrolled.Count == 1, "black on it, with a scroll bar");
    Check(Only(Read("{ htmlgump 0 0 90 20 0 0 1 }", "words"), GumpElementKind.Html).Color == "ffffff", "white with a scroll bar and no sheet");
    Check(ShardGump.FromColor16(0x7C00) == "ff0000" && ShardGump.FromColor16(0x001F) == "0000ff", "a 15-bit colour is red first");

    // What stays classic, whole.
    Check(Read("{ resizepic 0 0 5054 100 100 }{ gumppic 10 10 2001 hue=33 }") == null && why == "gumppic 10 10 2001 hue=33", "a command without a native control, which it names");
    Check(Read("{ resizepic 0 0 5054 100 100 }{ xmfhtmlgump 0 0 50 20 7 0 0 }") == null, "a number the client has no text for");
    Check(Read("{ button 0 0 9999 9999 1 0 1 }") == null, "a picture the client does not have");
    Check(Read("{ xmfhtmlgump 0 0 50 20 none 0 0 }") == null && Read("{ text 0 0 0 9 }", "only one line") == null, "an argument that is no number or no line");
    Check(Read("not a layout") == null && Read("") == null && Read("{ noclose }") == null, "a layout with nothing to draw");

    Check(ShardGump.LabelHue(0) == 1 && ShardGump.LabelHue(33) == 34, "labels draw the layout hue plus one");
    Check(ShardGump.Hex(0x00332211) == "112233", "a 0x00BBGGRR hue colour reads as RRGGBB");
}

// The life and spirit orbs (Dss/Hud): what each one shows.
{
    OrbReading life = OrbReading.Life(61, 80, 22, 75, poisoned: false, paralyzed: false, dead: false);
    Check(Math.Abs(life.Fill - 61f / 80f) < 1e-6 && Math.Abs(life.Arc - 22f / 75f) < 1e-6, "life fills with hits, the arc with stamina");
    Check(life.Liquid == OrbLiquid.Life && life.Value == 61 && life.Max == 80, "a healthy body shows its hits");
    Check(OrbReading.Life(61, 80, 22, 75, true, false, false).Liquid == OrbLiquid.Poisoned, "poison turns the liquid");
    Check(OrbReading.Life(61, 80, 22, 75, true, true, false).Liquid == OrbLiquid.Paralyzed, "paralysis wins over poison");
    OrbReading dead = OrbReading.Life(61, 80, 22, 75, true, true, true);
    Check(dead.Liquid == OrbLiquid.Dead && dead.Fill == 0f && dead.Value == 0, "death drains the orb");
    Check(OrbReading.Life(0, 0, 0, 0, false, false, false).Fill == 0f, "no stats yet means an empty orb, not a full one");
    Check(OrbReading.Life(120, 80, 90, 75, false, false, false).Fill == 1f, "values over the maximum stay full");
    OrbReading spirit = OrbReading.Spirit(32, 40);
    Check(spirit.Liquid == OrbLiquid.Spirit && spirit.Arc < 0f && Math.Abs(spirit.Fill - 0.8f) < 1e-6, "spirit fills with mana and has no arc");

    OrbLayout owner = OrbLayout.For(1920, 1080, 2f);
    Check(owner.Side == 227 && owner.TextScale == 2 && owner.Bottom == 44, "at 1080 lines and twice the size, an orb is a fifth of the window");
    Check(OrbLayout.For(1920, 1080, 1f).Side == 227, "a tall window has big orbs whatever the game's scale");
    Check(OrbLayout.For(1280, 400, 2f).Side == 192, "in a low window the game's scale still counts");
    Check(OrbLayout.For(400, 900, 3f).Side == 100, "two orbs leave half of a narrow window free");
    Check(owner.Clear(0, 2f) == 126 && owner.Clear(500, 2f) == 0, "the chat starts right of the life orb, and stays where it is beyond it");
}

// Two clients of one computer never share a copy of a shard's maps (#42). A lock belongs to the
// open file, so this program stands in for the other client.
{
    string root = Directory.CreateTempSubdirectory("dss_tests").FullName;
    try
    {
        string folder = Path.Combine(root, "Shard-maps");
        FileStream Other(string name)
        {
            Directory.CreateDirectory(Path.Combine(root, name));
            return new FileStream(Path.Combine(root, name, OwnCopy.LockName), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }

        Check(OwnCopy.Claim(null) == null, "a shard with no valid name has no folder");
        Check(OwnCopy.Claim(folder) == folder && Directory.Exists(folder), "a client alone has the folder itself");
        Check(OwnCopy.Claim(folder) == folder, "and the same when it enters again");
        OwnCopy.ReleaseAll();
        using (Other("Shard-maps"))
        {
            using (Other("Shard-maps-2"))
            {
                Check(OwnCopy.Claim(folder) == folder + "-3", "the third client has the third folder");
            }

            Check(OwnCopy.Claim(folder) == folder + "-3", "and keeps it when another is free");
            Check(OwnCopy.Claim(folder + "B") == folder + "B", "another shard's folder is another");
            OwnCopy.ReleaseAll();
            Check(OwnCopy.Claim(folder) == folder + "-2", "a new client takes the first that is free");
            OwnCopy.ReleaseAll();
        }

        Check(OwnCopy.Claim(folder) == folder, "the first folder is free once its client ended");
        OwnCopy.ReleaseAll();
        File.WriteAllText(Path.Combine(root, "file"), "");
        string under = Path.Combine(root, "file", "Shard-maps");
        Check(OwnCopy.Claim(under) == under, "a folder nobody can make is the caller's to refuse");
    }
    finally
    {
        OwnCopy.ReleaseAll();
        Directory.Delete(root, true);
    }
}

// A shard's maps start from the land it names, and not from the install's (#39).
{
    string root = Directory.CreateTempSubdirectory("dss_tests").FullName;
    string Of(string name) => Path.Combine(root, name);
    byte[] sea = [0, 0x00, 0xA8, 0xFB, 1, 0x00, 0x02, 0x00];

    bool Reads(byte[] payload)
    {
        var p = new StackDataReader(payload);
        return OwnBase.TryRead(ref p, out _);
    }

    void Told(byte[] payload)
    {
        var p = new StackDataReader(payload);
        OwnBase.OnUpdate(ref p);
    }

    try
    {
        Check(Reads(sea) && !Reads([0, 0x00, 0xA8]), "four bytes a map, and nothing left over");

        CapabilityHandshake.StartAnnouncement();
        Told(sea);
        Check(!OwnBase.Make(root, 0, 4, 3), "a shard that did not take the bit changes nothing");

        CapabilityHandshake.Apply(Capability.MapDefs);
        File.WriteAllText(Of("map0.mul"), "Britannia");
        Told(sea);
        Check(OwnBase.Make(root, 0, 4, 3) && !OwnBase.Make(root, 2, 4, 3), "the maps the shard named are made, and no other");
        byte[] cells = File.ReadAllBytes(Of("map0.mul")), index = File.ReadAllBytes(Of("staidx0.mul"));
        Check(cells.Length == 12 * 196 && index.Length == 12 * 12, "every block is there");
        Check(cells.AsSpan(11 * 196 + 4, 6).SequenceEqual((ReadOnlySpan<byte>) [0xA8, 0x00, 0xFB, 0xA8, 0x00, 0xFB]), "and is sea, to the last");
        Check(index.AsSpan(11 * 12, 5).SequenceEqual((ReadOnlySpan<byte>) [0xFF, 0xFF, 0xFF, 0xFF, 0]), "with nothing standing on it");
        Check(new FileInfo(Of("statics0.mul")).Length == 0 && !File.Exists(Of("map0.mul.making")), "and no half file is left");

        cells[4] = 7;
        File.WriteAllBytes(Of("map0.mul"), cells);
        Check(OwnBase.Make(root, 0, 4, 3) && File.ReadAllBytes(Of("map0.mul"))[4] == 7, "land the shard sent is kept for the next time");
        Check(OwnBase.Make(root, 0, 4, 4) && File.ReadAllBytes(Of("map0.mul")).Length == 16 * 196, "a map of another size is made anew");
        Told([0, 0x00, 0xA9, 0xFB]);
        Check(OwnBase.Make(root, 0, 4, 4) && File.ReadAllBytes(Of("map0.mul"))[4] == 0xA9, "and so is one of other land");

        CapabilityHandshake.Reset();
        Check(!OwnBase.Make(root, 0, 4, 4), "another shard is not taken at this one's word");
    }
    finally
    {
        CapabilityHandshake.Reset();
        Directory.Delete(root, true);
    }
}

// The pictures of the world map: whole or not at all, and only the newest of each map.
{
    string root = Path.Combine(Path.GetTempPath(), $"dss-tests-{Environment.ProcessId}-pictures");
    string Of(string name) => Path.Combine(root, "MapsCache", name);
    string[] Kept() => Directory.GetFiles(Path.Combine(root, "MapsCache")).Select(Path.GetFileName).Order().ToArray();
    bool Written(string path)
    {
        File.WriteAllText(path, "picture");
        return true;
    }

    try
    {
        Check(MapPicture.Sum(new MemoryStream("abc"u8.ToArray())) == "900150983cd24fb0d6963f7d28e17f72", "the sum is the one the pictures always had");
        for (int i = 0; i < MapPicture.Most + 2; i++)
        {
            Check(MapPicture.Keep(Of($"map0_{i}.png"), 0, Written), "a picture is kept, and its folder made");
            File.SetLastWriteTimeUtc(Of($"map0_{i}.png"), DateTime.UtcNow.AddHours(i - 10));
            Check(MapPicture.Keep(Of("map10_a.png"), 10, Written), "and one of another map");
        }

        Check(Kept().SequenceEqual(new[] { "map0_2.png", "map0_3.png", "map0_4.png", "map0_5.png", "map10_a.png" }), "the oldest of the same map go, no other");
        Check(MapPicture.Keep(Of("map0_2.png"), 0, Written) && Kept().Length == 5, "one made again takes no other's place");
        Check(!MapPicture.Keep(Of("map0_x.png"), 0, path => !Written(path)) && Kept().Length == 5, "one that could not be written leaves nothing");
    }
    finally
    {
        Directory.Delete(root, true);
    }
}

// The shard's windows (#40, dss RFC-0010 §2): the bytes, against the ones its codec's own
// test pins, and what a malformed packet gets.
{
    UiUpdate Read(params byte[] body)
    {
        var p = new StackDataReader(body);
        UiUpdate read = UiWire.Read(ref p, out uint? about);
        Check(about == (body.Length >= 5 ? 7u : null), "whose window it is is read from whatever is long enough");
        return read;
    }

    byte[] open = { 1, 0, 0, 0, 7, 0, 2, (byte) 'H', (byte) 'i', 0, 1, 2, 0, 1, 0, 2, 5, 0, 0, 0, 60 };
    UiUpdate window = Read(open);
    Check(window is { Op: UiOp.Open, Window: 7, Title: "Hi" }, "an open window has its number and title");
    Check(window.Root is { Id: 1, Kind: UiKind.Row, Held.Count: 1 }, "it holds a row");
    Check(window.Root.Held[0] is { Id: 2, Kind: UiKind.Countdown, Value: 60 }, "with a countdown of a minute");
    for (int cut = 0; cut < open.Length; cut++)
        Check(Read(open[..cut]) == null, $"a window cut short at {cut} is refused");
    Check(Read(open.Append((byte) 0).ToArray()) == null, "and one with a byte left over");

    UiUpdate change = Read(2, 0, 0, 0, 7, 0, 3, 3, 0, 2, 1, 0, 3, 4, 0, 0, 0, 1, 0, 0, 0, 2, 2, 0, 1, 0, 5, 0, 4, 6, 0, 1, (byte) 'x');
    Check(change is { Op: UiOp.Change, Window: 7, Changes.Count: 3 }, "changes are read in order");
    Check(change.Changes[0] is { Kind: UiChangeKind.Remove, Id: 2, Node: null }, "a removal");
    Check(change.Changes[1] is { Kind: UiChangeKind.Replace, Id: 3, Node: { Kind: UiKind.Bar, Value: 1, Max: 2 } }, "a replacement");
    Check(change.Changes[2] is { Kind: UiChangeKind.Insert, Id: 1, At: 5, Node: { Id: 4, Kind: UiKind.Button, Text: "x" } }, "an insertion");
    Check(Read(3, 0, 0, 0, 7) is { Op: UiOp.Close, Window: 7 }, "and an end");

    byte[] Widget(params byte[] node) => new byte[] { 1, 0, 0, 0, 7, 0, 0 }.Concat(node).ToArray();
    Check(Read(Widget(0, 1, 3, 0, 2, 0xC3, 0xA9)).Root.Text == "\u00e9", "a text is UTF-8");
    byte[][] wrong =
    {
        Widget(0, 1, 3, 0, 1, 0xFF), Widget(0, 1, 7), Widget(0, 1, 0), Widget(0, 1, 1, 0xFF, 0xFF),
        Widget(0, 1, 4, 0, 0, 0, 0, 0, 0, 0, 0), Widget(0, 1, 4, 0, 0, 0, 2, 0, 0, 0, 1),
        new byte[] { 0, 0, 0, 0, 7 }, new byte[] { 4, 0, 0, 0, 7 }, new byte[] { 2, 0, 0, 0, 7, 0, 0 }, new byte[] { 2, 0, 0, 0, 7, 0, 1, 4, 0, 1 },
        new byte[] { 2, 0, 0, 0, 7, 1, 1 }.Concat(Enumerable.Repeat(new byte[] { 3, 0, 1 }, 257).SelectMany(it => it)).ToArray(),
        Widget(new byte[] { 0, 1, 3, 2, 1 }.Concat(new byte[513]).ToArray()),
        Widget(Enumerable.Range(1, 9).SelectMany(it => new byte[] { 0, (byte) it, 1, 0, (byte) (it < 9 ? 1 : 0) }).ToArray()),
    };
    for (int i = 0; i < wrong.Length; i++)
        Check(Read(wrong[i]) == null, $"malformed window {i} is refused");
    Check(Read(Widget(Enumerable.Range(1, 8).SelectMany(it => new byte[] { 0, (byte) it, 1, 0, (byte) (it < 8 ? 1 : 0) }).ToArray())) != null, "a window may be 8 deep");

    Check(UiWire.PressEvent(7, 6).SequenceEqual(new byte[] { 0xBF, 0, 12, 0x4E, 0x59, 2, 0, 0, 0, 7, 0, 6 }), "a press is the bytes the shard reads");
    Check(UiWire.CloseEvent(7).SequenceEqual(new byte[] { 0xBF, 0, 10, 0x4E, 0x59, 1, 0, 0, 0, 7 }), "and so is a window closed");
}

// What the shard's changes make of a window, and the ones that do not fit it.
{
    UiNode Text(ushort id, string text = "") => new() { Id = id, Kind = UiKind.Text, Text = text };
    UiNode Row(ushort id, params UiNode[] held) => new() { Id = id, Kind = UiKind.Row, Held = held.ToList() };
    UiChange Replace(UiNode node) => new() { Kind = UiChangeKind.Replace, Id = node.Id, Node = node };
    UiChange Insert(ushort holder, ushort at, UiNode node) => new() { Kind = UiChangeKind.Insert, Id = holder, At = at, Node = node };
    UiChange Remove(ushort id) => new() { Kind = UiChangeKind.Remove, Id = id };
    string Show(UiNode node) => node.Held == null ? $"{node.Id}{node.Text}" : $"{node.Id}({string.Join(" ", node.Held.Select(Show))})";
    UiTree New() => UiTree.Open(Row(1, Text(2), Row(3, Text(4), Text(5))));

    UiTree tree = New();
    Check(tree.Apply(Remove(2)) && Show(tree.Root) == "1(3(4 5))", "a widget goes");
    Check(tree.Apply(Insert(1, 1, Text(2, "b"))) && Show(tree.Root) == "1(3(4 5) 2b)", "its number is free again");
    Check(tree.Apply(Replace(Row(3, Text(5), Text(4)))) && Show(tree.Root) == "1(3(5 4) 2b)", "a row in another order keeps its numbers");
    Check(tree.Apply(Insert(3, 1, Row(6, Text(7)))) && Show(tree.Root) == "1(3(5 6(7) 4) 2b)", "a row comes between two widgets");
    Check(tree.Find(7) != null && tree.Apply(Replace(Text(3, "c"))) && Show(tree.Root) == "1(3c 2b)", "a widget changes its kind");
    Check(tree.Find(7) == null && tree.Find(4) == null, "and all the old one held went with it");
    Check(tree.Apply(Replace(Row(1, Text(4)))) && Show(tree.Root) == "1(4)", "the outermost can be replaced");

    UiChange[] unfit =
    {
        Remove(1), Remove(9), Replace(Text(9)), Insert(9, 0, Text(8)), Insert(2, 0, Text(8)), Insert(1, 3, Text(8)),
        Insert(1, 0, Text(5)), Insert(1, 0, Text(0)), Insert(1, 0, Row(8, Text(9), Text(9))), Replace(Row(3, Text(2))),
    };
    for (int i = 0; i < unfit.Length; i++)
        Check(!New().Apply(unfit[i]), $"change {i} does not fit");

    UiNode Deep(int levels, ushort from) => levels == 1 ? Text(from) : Row(from, Deep(levels - 1, (ushort) (from + 1)));
    Check(UiTree.Open(Deep(8, 1)) != null && UiTree.Open(Deep(9, 1)) == null, "a window is 8 deep at most");
    Check(New().Apply(Insert(3, 0, Deep(6, 10))) && !New().Apply(Insert(3, 0, Deep(7, 10))), "with what is put into it");
    UiNode Wide(int count) => Row(1, Enumerable.Range(2, count - 1).Select(id => Text((ushort) id)).ToArray());
    UiTree full = UiTree.Open(Wide(512));
    Check(full != null && UiTree.Open(Wide(513)) == null, "a window has 512 widgets at most");
    Check(!full.Apply(Insert(1, 0, Text(600))), "however they came");
}

// A countdown reads as the shard counts: a second begun is a whole one.
{
    (long, string)[] clocks = { (0, "0:00"), (-5, "0:00"), (1, "0:01"), (1000, "0:01"), (1001, "0:02"), (65_000, "1:05"), (3_599_500, "1:00:00"), (3_665_000, "1:01:05") };
    foreach ((long left, string text) in clocks)
        Check(UiClock.Read(left) == text, $"{left} ms read {text}, not {UiClock.Read(left)}");
}

// Which key does what: one action each, Shift to run, and the player's own choices.
{
    var map = new KeyMap();
    string[] all = KeyMap.Defaults.SelectMany(it => it.Keys).ToArray();
    Check(all.Distinct().Count() == all.Length, "no key starts with two actions");
    Check(Enum.GetValues<KeyAction>().Where(it => it != KeyAction.None).All(it => KeyMap.Defaults.Count(entry => entry.Action == it) == 1),
        "every action stands once in the list the player sees");
    Check(map.ActionOf("Y", false) == KeyAction.Talk && map.ActionOf("Enter", false) == KeyAction.Talk, "Y and Enter open the chat");
    Check(map.ActionOf("W", true) == KeyAction.Up, "Shift runs: it changes no key");
    Check(map.ActionOf("Tab", false) == KeyAction.Next && map.ActionOf("Tab", true) == KeyAction.Previous, "unless the key has an action under it");
    Check(map.ActionOf("F9", false) == KeyAction.None && map.Write() == "{}", "a key without an action does nothing, and no choice is written");

    Check(map.Give(KeyAction.Attack, "E") && map.ActionOf("E", false) == KeyAction.Attack, "a key goes to another action");
    Check(map.KeysOf(KeyAction.Interact).Count == 0 && map.Cap(KeyAction.Interact) == "", "and leaves the one that had it");
    Check(map.ActionOf("Q", false) == KeyAction.None, "in the place of its old key");
    Check(!map.Give(KeyAction.Talk, "Escape") && map.ActionOf("Escape", false) == KeyAction.Close, "Esc always shuts something");
    Check(map.Give(KeyAction.Talk, "H") && !map.Give(KeyAction.Talk, "F1"), "and the list of keys keeps a last key");
    KeyMap again = KeyMap.Read(map.Write());
    Check(KeyMap.Defaults.All(it => again.KeysOf(it.Action).SequenceEqual(map.KeysOf(it.Action))), "the choices come back as they were written");
    foreach (string broken in new[] { null, "", "nothing", "[]", "null", "{\"Attack\":3}", "{\"Fly\":[\"F9\"]}", "{\"None\":[\"F9\"]}", "{\"Attack\":null}", "{\"Close\":[]}" })
        Check(KeyMap.Read(broken).Write() == "{}", $"choices that make no sense are left out: {broken}");
    Check(KeyMap.Shown("Shift+Key1") == "Shift+1" && KeyMap.Shown("Space") == "Espaço", "a key reads as on the keyboard");
}

// UOHD jump claims Space only when nothing else in the game or keyboard layer owns it (#111).
{
    bool Pass(
        bool uohd = true, bool view = true, bool inGame = true, bool flight = false,
        bool targeting = false, bool modal = false, bool chat = false, bool typing = false,
        bool mods = false, bool macro = false, bool winKeys = false, KeyAction action = KeyAction.Windows) =>
        JumpKeyModel.ShouldPassSpaceToJump(uohd, view, inGame, flight, targeting, modal, chat, typing, mods, macro, winKeys, action);

    Check(Pass(), "UOHD jump claims Space when free and mapped to Windows");
    Check(!Pass(uohd: false), "standard shard keeps Space for window cycling");
    Check(!Pass(view: false), "without UOHD WorldView Space is not passed to jump");
    Check(!Pass(inGame: false), "outside the world Space is not passed to jump");
    Check(!Pass(flight: true), "while flying Space is not passed to jump");
    Check(!Pass(targeting: true), "active target cursor keeps Space to target self");
    Check(!Pass(modal: true), "modal window keeps Space");
    Check(!Pass(chat: true), "open chat keeps Space");
    Check(!Pass(typing: true), "typing in a window keeps Space");
    Check(!Pass(mods: true), "modifiers keep Space");
    Check(!Pass(macro: true), "macro on Space keeps Space");
    Check(!Pass(winKeys: true), "WindowKeys navigation keeps Space");
    Check(!Pass(action: KeyAction.Attack), "rebound Space keeps the player's action");
}

// What can be done with a thing, as the shard writes it (dss RFC-0010 §3).
{
    Check(ThingWire.AskAbout(0x01020304).SequenceEqual(new byte[] { 0xBF, 0, 9, 0, 0x13, 1, 2, 3, 4 }), "the question is the bytes the shard reads");
    Check(ThingWire.DoIt(7, 0x0102).SequenceEqual(new byte[] { 0xBF, 0, 11, 0, 0x15, 0, 0, 0, 7, 1, 2 }), "and so is the deed");
    List<Deed> Read(byte[] body, out uint serial)
    {
        var p = new StackDataReader(body);
        return ThingWire.Read(ref p, out serial);
    }
    byte[] One(byte[] name, byte count = 1, byte reach = 0, byte kind = 0) =>
        new byte[] { 0, 0, 0, 9, count, 0, 5, reach, kind, 0, (byte) name.Length }.Concat(name).ToArray();
    byte[] food = System.Text.Encoding.UTF8.GetBytes("Poção");
    List<Deed> deeds = Read(One(food), out uint of);
    Check(of == 9 && deeds.Count == 1 && deeds[0] == new Deed(5, Deed.Anywhere, DeedKind.None, "Poção"), "the answer reads with its accents");
    Deed far = Read(One(food, reach: 3, kind: 3), out _)[0];
    Check(far == new Deed(5, 2, DeedKind.Waits | DeedKind.First, "Poção") && far.IsFirst, "with how near one must stand");
    Check(far.CanDo(2) == false && far.CanDo(3), "what waits for the player to come nearer is done from afar, and only that");
    Check(!new Deed(5, Deed.Anywhere, DeedKind.Waits, "x").CanDo(9) && new Deed(5, 2, DeedKind.None, "x").CanDo(1), "what waits for something else is not");
    Check(Read(One(food, reach: 1), out _)[0].Reach == 0, "onto the thing itself, for a portal");
    Check(Read(new byte[] { 0, 0, 0, 9, 0 }, out _) is { Count: 0 }, "nothing can be done with some things");
    byte[][] wrong =
    {
        Array.Empty<byte>(), new byte[] { 0, 0, 0, 9 }, One(food, 2), One(food, 0), One(Array.Empty<byte>()), One(new byte[] { 0xFF }),
        One(food)[..^1], One(food)[..8], One(food).Append((byte) 0).ToArray(),
    };
    for (int i = 0; i < wrong.Length; i++)
        Check(Read(wrong[i], out _) == null, $"malformed deeds {i} are refused");
}

// The shard's skills on the wire (dss RFC-0046, its uo-protocol/src/skills_ext.rs).
{
    Check(SkillWire.AskCatalog(0x01020304).SequenceEqual(new byte[] { 0xBF, 0, 10, 0x4E, 0x57, 1, 1, 2, 3, 4 }), "the catalog is asked for by its hash");
    Check(SkillWire.AskStates().SequenceEqual(new byte[] { 0xBF, 0, 6, 0x4E, 0x57, 2 }), "and what the character has with no more");
    Check(SkillWire.SetLock(0x0102, SkillLock.Locked).SequenceEqual(new byte[] { 0xBF, 0, 9, 0x4E, 0x57, 3, 1, 2, 2 }), "a lock names its skill");
    Check(SkillWire.Use(0x0102).SequenceEqual(new byte[] { 0xBF, 0, 8, 0x4E, 0x57, 4, 1, 2 }), "and so does a use");

    SkillNews Read(params byte[] body)
    {
        var p = new StackDataReader(body);
        return SkillWire.Read(ref p);
    }
    byte[] Text(string text) => new byte[] { 0, (byte) System.Text.Encoding.UTF8.GetByteCount(text) }.Concat(System.Text.Encoding.UTF8.GetBytes(text)).ToArray();
    // An id, a domain, a trunk's parent or 0xFFFF, and what it is worth a part of.
    byte[] Skill(byte id, byte domain, byte parent, string name, params (byte Of, ushort Factor)[] sources) =>
        new byte[] { 0, id, domain, (byte) (parent == 0xFF ? 0 : 1), (byte) (parent == 0xFF ? 0xFF : 0), parent, 1, 2, 0, (byte) sources.Length }
            .Concat(sources.SelectMany(s => new byte[] { 0, s.Of, (byte) (s.Factor >> 8), (byte) s.Factor }))
            .Concat(Text("s" + id)).Concat(Text(name)).Concat(Text("Papel " + id)).ToArray();
    byte[] Piece(byte index, byte count, string[] domains, params byte[][] skills) =>
        new byte[] { 1, 0, 0, 0, 7, 0x02, 0xBC, 0, index, 0, count, (byte) domains.Length }
            .Concat(domains.SelectMany(d => Text("d").Concat(Text(d)).Concat(Text("motor"))))
            .Concat(new byte[] { 0, (byte) skills.Length }).Concat(skills.SelectMany(s => s)).ToArray();
    byte[] State(byte op, params (byte Id, ushort Base, ushort Peak, byte Lock)[] states) =>
        new byte[] { op, 0, (byte) states.Length }.Concat(states.SelectMany(s => new byte[]
            { 0, s.Id, (byte) (s.Base >> 8), (byte) s.Base, (byte) (s.Base >> 8), (byte) s.Base, (byte) (s.Peak >> 8), (byte) s.Peak, 0x03, 0xE8, s.Lock })).ToArray();

    byte[] first = Piece(0, 2, new[] { "Combate", "Poções" }, Skill(0, 0, 0xFF, "Espadas"), Skill(1, 0, 0, "Montantes", (0, 5000)));
    byte[] second = Piece(1, 2, Array.Empty<string>(), Skill(2, 1, 0xFF, "Poção à mão", (0, 2500), (1, 10000)), Skill(3, 0, 0xFF, "Machados"));
    var piece = Read(first) as SkillNews.Piece;
    Check(piece is { Hash: 7, DecayFloor: 700, Index: 0, Count: 2 } && piece.Domains.Count == 2 && piece.Domains[1].Name == "Poções", "a piece reads, with its domains");
    Check(piece.Skills[1] is { Id: 1, Parent: 0, Layer: SkillLayer.Specialty, Attr: SkillAttr.Des, Difficulty: SkillDifficulty.Hard, Kind: SkillKind.Passive, Name: "Montantes" }
        && piece.Skills[1].Sources is [{ Skill: 0, Factor: 5000 }] && piece.Skills[0].Parent == null, "and its skills");
    // The second is the vector of the shard's own test (uo-protocol, skills_ext.rs), after its op.
    Check(Read(0, 0, 0, 0, 9) is SkillNews.UpToDate { Hash: 9 } && Read(4, 0, 2, 0, 0x3E, 1, 5) is SkillNews.Usable { Skills: [62, 261] }, "so do the short ones");
    Check(Read(new byte[] { 4, 4, 0 }.Concat(new byte[2048]).ToArray()) != null && Read(new byte[] { 4, 4, 1 }.Concat(new byte[2050]).ToArray()) == null, "a list has an end");
    Check(Read(State(3, (1, 123, 0, 2))) is SkillNews.Changed { States: [{ Id: 1, Base: 123, Cap: 1000, Lock: SkillLock.Locked }] }, "and what changed");
    foreach (byte[] whole in new[] { first, second, State(2, (1, 1, 1, 0)), new byte[] { 0, 0, 0, 0, 9 }, new byte[] { 4, 0, 1, 0, 5 } })
    {
        for (int cut = 0; cut < whole.Length; cut++)
            Check(Read(whole[..cut]) == null, $"news cut at {cut} of {whole.Length} is refused");
        Check(Read(whole.Append((byte) 0).ToArray()) == null, "and so is one with more after it");
    }
    byte[][] wrong =
    {
        new byte[] { 9 }, new byte[] { 0, 0, 0, 0, 0 }, Piece(2, 2, Array.Empty<string>()), State(2, (1, 1, 1, 3)),
        Piece(0, 1, Array.Empty<string>(), Skill(0, 0, 0xFF, "x", (1, 0))), Piece(0, 1, Array.Empty<string>(), Skill(0, 0, 0xFF, "x", (1, 10001))),
    };
    for (int i = 0; i < wrong.Length; i++)
        Check(Read(wrong[i]) == null, $"malformed news {i} is refused");

    // The book: the catalog is there once all its pieces are, in any order.
    var book = new SkillBook();
    Check(book.Take(Read(4, 0, 1, 0, 3)), "what can be used may come before the catalog");
    Check(book.Take(Read(second)) && book.Hash == 0 && book.Take(Read(first)) && book.Hash == 7 && book.Skills.Count == 4, "the pieces make a catalog");
    Check(book.Take(Read(0, 0, 0, 0, 7)) && !book.Take(Read(0, 0, 0, 0, 8)), "the shard may say it is still the same one, and no other");
    byte[][] broken =
    {
        Piece(0, 1, new[] { "d" }, Skill(0, 1, 0xFF, "of no domain")), Piece(0, 1, new[] { "d" }, Skill(0, 0, 3, "of no trunk")),
        Piece(0, 1, new[] { "d" }, Skill(0, 0, 0xFF, "x", (3, 100))), Piece(0, 1, new[] { "d" }, Skill(0, 0, 0xFF, "x", (0, 100))),
        Piece(0, 1, new[] { "d" }, Skill(0, 0, 0xFF, "x"), Skill(0, 0, 0xFF, "twice")),
    };
    for (int i = 0; i < broken.Length; i++)
        Check(!book.Take(Read(broken[i])) && book.Skills.Count == 4, $"catalog {i} does not hold together, and the old one stays");

    // What a skill is worth: the character's own practice, or what another lends it, one step away.
    var steps = new List<SkillStep>();
    Check(!book.HasStates && book.Take(Read(State(2, (0, 800, 850, 0)))) && book.HasStates, "the character's own come all at once");
    SkillDef swords = book.Skill(0), great = book.Skill(1), potion = book.Skill(2), axes = book.Skill(3);
    Check(book.Worth(swords) == 800 && book.Lender(swords) == null, "practice is worth itself");
    Check(book.Worth(great) == 400 && book.Lender(great) is { Skill: 0 }, "a specialty never practised is worth a part of its trunk");
    Check(book.Worth(potion) == 200, "what is only lent is not lent again");
    Check(book.Take(Read(State(3, (1, 450, 0, 0), (0, 799, 850, 0))), steps) && book.Lender(great) == null && book.Worth(great) == 450, "until practice passes it");
    Check(steps.Count == 2 && steps[0] == new SkillStep(great, 0, 450, true) && steps[1] == new SkillStep(swords, 800, 799, false), "and the player is told of both");
    Check(book.Worth(potion) == 450 && book.Heirs(0).Select(h => h.Skill.Id).SequenceEqual(new ushort[] { 1, 2 }), "the best of two lenders lends, and the most helped is first");
    Check(SkillWords.Step(steps[0]) == "Você despertou uma skill: Montantes (45,0)." && SkillWords.Step(steps[1]) == "Espadas caiu para 79,9, por falta de prática."
        && SkillWords.Step(new SkillStep(swords, 799, 801, false)) == "Espadas subiu para 80,1 (+0,2).", "in Portuguese");
    Check(SkillWords.Worth(book, swords).SequenceEqual(new[] { "Vem do seu próprio treino.", "Já foi 85,0: até lá, volta mais depressa.", "Sem prática, cai aos poucos até 70,0." }),
        "the window says what was, and what will be");

    // Finding one.
    ushort[] Ids(SkillFilter filter) => book.Find(filter).Select(s => s.Id).ToArray();
    Check(Ids(new SkillFilter()).SequenceEqual(new ushort[] { 0, 1, 3, 2 }), "the catalog goes by domain, and a trunk has its specialties under it");
    Check(Ids(new SkillFilter(Mine: true)).SequenceEqual(new ushort[] { 0, 1 }), "one's own are those practised, the best first");
    Check(Ids(new SkillFilter(Text: "pocao")).SequenceEqual(new ushort[] { 2 }) && Ids(new SkillFilter(Text: "MÃO  poções")).SequenceEqual(new ushort[] { 2 }), "words are found without their accents, in any order");
    Check(Ids(new SkillFilter(Text: "espadas")).SequenceEqual(new ushort[] { 0, 1 }) && Ids(new SkillFilter(Text: "espadas papel 1")).SequenceEqual(new ushort[] { 1 }), "a trunk's name finds its specialties, and a role its skill");
    Check(Ids(new SkillFilter(Domain: 0, Layer: SkillLayer.Trunk)).SequenceEqual(new ushort[] { 0, 3 }) && Ids(new SkillFilter(Attr: SkillAttr.For)).Length == 0
        && Ids(new SkillFilter(Difficulty: SkillDifficulty.Hard)).Length == 4, "and the filters narrow it down");
    Check(book.Named("poção à mão") is [{ Id: 2 }] && book.Named("s3") is [{ Id: 3 }] && book.Named("1") is [{ Id: 1 }] && book.Named("mo") is [{ Id: 1 }] && book.Named("").Count == 0, "a skill goes by its name, its slug or its number");
    Check(book.CanUse(axes) && !book.CanUse(swords) && book.Take(Read(4, 0, 1, 0, 0)) && book.CanUse(swords) && !book.CanUse(axes), "the shard says which can be used");
    book.Take(Read(State(3, (3, 0, 0, 2))));
    Check(Ids(new SkillFilter(Mine: true)).Contains((ushort) 3), "one the player had a word on is theirs too");
    book.Leave();
    Check(book.Hash == 7 && !book.HasStates && book.Worth(swords) == 0 && !book.CanUse(swords), "the next character begins with the same catalog and nothing in it");
    Check(SkillWords.Next<SkillLayer>(null) == SkillLayer.Trunk && SkillWords.Next<SkillLayer>(SkillLayer.Specialty) == null && SkillBook.Points(5) == "0,5", "a filter goes round");
}

// The interface in Portuguese: every text GUO has by name, written from the English it has today.
{
    static string Source([System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
        Path.Combine(Path.GetDirectoryName(here), "../../godot/GUO/src");
    static string[] Holes(string text) =>
        System.Text.RegularExpressions.Regex.Matches(text, @"\{[^}]*\}|%\d").Select(m => m.Value).Distinct().Order().ToArray();
    static (bool, bool) Edges(string text) => (text.StartsWith(' '), text.EndsWith(' '));

    using Stream json = File.OpenRead(Path.Combine(Source(), "Dss/Text/pt-BR.json"));
    TextTable table = TextTable.Read(json);
    foreach (string set in new[] { "ResGumps", "ResGeneral", "ResErrorMessages" })
    {
        var english = System.Xml.Linq.XDocument.Load(Path.Combine(Source(), $"Resources/embedded/{set}.resx")).Root.Elements("data")
            .ToDictionary(e => e.Attribute("name").Value, e => e.Element("value").Value);
        Check(english.Keys.Order().SequenceEqual(table.Sets[set].Keys.Order()),
            $"{set} has the texts GUO has; not these: {string.Join(", ", english.Keys.Except(table.Sets[set].Keys).Concat(table.Sets[set].Keys.Except(english.Keys)))}");
        foreach ((string name, TextTable.Entry text) in table.Sets[set])
        {
            Check(text.English == english[name], $"{set}.{name} was written from another English: \"{english[name]}\" today");
            Check(text.Portuguese.Length > 0 && Holes(text.Portuguese).SequenceEqual(Holes(text.English)) && Edges(text.Portuguese) == Edges(text.English),
                $"{set}.{name} keeps what is filled in, and the space at its ends");
        }
    }
    Check(table.Clilocs[3000129] == "Diário" && table.Clilocs.Values.All(text => text.Trim().Length > 0), "and texts by number");
}

// The accented letters a classic font lacks are drawn from its plain ones; the ones it has stay.
{
    static AccentedLetters.Glyph Draw(params string[] rows) =>
        new(rows[0].Length, rows.Length, string.Concat(rows).Select(c => (ushort) (c == '.' ? 0 : c)).ToArray());
    static string[] Read(AccentedLetters.Glyph g) =>
        Enumerable.Range(0, g.Height).Select(y => string.Concat(g.Data.Skip(y * g.Width).Take(g.Width).Select(p => p == 0 ? '.' : (char) p))).ToArray();
    static Dictionary<char, AccentedLetters.Glyph> Fill(Dictionary<char, AccentedLetters.Glyph> font, out int made, int drop = 0)
    {
        made = AccentedLetters.Into(drop, c => font.GetValueOrDefault(c), (c, g) => font[c] = g);
        return font;
    }

    var font = Fill(new()
    {
        ['o'] = Draw("...", "...", "...", "###", "#.#", "###", "...", "..."),
        ['i'] = Draw("...", ".#.", "...", ".#.", ".#.", ".#.", "...", "..."),
        ['c'] = Draw("...", "...", "...", "###", "#..", "###", "...", "..."),
        ['ê'] = Draw("...", "xxx"),
        ['e'] = Draw("###", "..."),
        ['é'] = Draw("...", "...", "xxx"),
        ['E'] = Draw("...", "...", "...", "###"),
        ['U'] = Draw("...", "...", "...", "#.#"),
        ['Ê'] = Draw("...", "...", "...", "xxx"),
    }, out int made);
    Check(Read(font['ó']).SequenceEqual(new[] { ".##", "##.", "...", "###", "#.#", "###", "...", "..." }), "a mark goes over the letter, a row above it");
    Check(Read(font['í']).SequenceEqual(new[] { ".##", "##.", "...", ".#.", ".#.", ".#.", "...", "..." }), "an i gives it the place of its dot");
    Check(Read(font['ç']).SequenceEqual(new[] { "...", "...", "...", "###", "#..", "###", ".#.", "..#" }), "a cedilla goes under it, as far as there is room");
    Check(Read(font['Ê']).SequenceEqual(new[] { "...", "...", "...", "xxx" }) && !font.ContainsKey('á') && !font.ContainsKey('Ó'), "a letter the font has stays, and none is made from nothing");
    Check(Read(font['é']).SequenceEqual(new[] { "###", "..." }) && Read(font['ê']).SequenceEqual(new[] { "###", "..." }), "but when a small one hangs below the line, all the small ones are drawn");
    Check(made == font.Count - 7, "and it says how many it made");
    font = Fill(new() { ['E'] = Draw("...", "...", "###"), ['O'] = Draw("...", "...", "#.#"), ['É'] = Draw("...", "xxx", "xxx"), ['Õ'] = Draw("xxx", "...", "...") }, out _);
    Check(Read(font['É']).SequenceEqual(new[] { ".##", "##.", "###" }), "a capital that is another letter's goes with the one that is off the line");
    font = Fill(new() { ['o'] = Draw("...", "###"), ['i'] = Draw("###", "..."), ['e'] = Draw("###") }, out _, drop: 1);
    Check(!font.ContainsKey('í') && !font.ContainsKey('é') && !font.ContainsKey('ó'), "and a letter that has no room is left alone");
    font = Fill(new() { ['u'] = Draw("...", "...", "#.#", "###", "..."), ['U'] = Draw("...", "...", "#.#", "###", "...") }, out _, drop: 1);
    Check(Read(font['ú']).SequenceEqual(new[] { ".##", "##.", "...", "#.#", "###" }) && Read(font['Ú']).SequenceEqual(new[] { ".##", "##.", "#.#", "###", "..." }),
        "a small letter goes down with the others");

    font = Fill(new()
    {
        ['a'] = Draw(".....", ".....", ".....", ".....", "#####", "#+++#", "#####"),
    }, out _);
    Check(Read(font['á']).SequenceEqual(new[] { ".....", ".####", "##++#", "#++##", "#####", "#+++#", "#####" }), "an outlined letter gets an outlined mark");
    font = Fill(new() { ['O'] = Draw(new string('#', 13)), ['a'] = Draw(".....", ".....", ".....", ".....", "#####") }, out _);
    Check(Read(font['à']).SequenceEqual(new[] { "###..", ".###.", "..###", ".....", "#####" }), "and a heavy font a heavy one");
}

// The panel, its pages and the bar of keys: each has its checks in a class of its own in Ui/, found by its name.
foreach (Type tests in typeof(DssTests.Ui.PanelTests).Assembly.GetTypes()
    .Where(type => type.Namespace == "DssTests.Ui" && type.Name.EndsWith("Tests")).OrderBy(type => type.Name))
    tests.GetMethod("Run").Invoke(null, new object[] { (Action<bool, string>) Check });

// BIM-lite 0xBF 0x4E5B wire codec, projection table and authoritative cutaway store (RFC-0065 §5).
{
    Check(GUO.Dss.Bim.BimProjectionTable.TryGet(1, out var stone) && stone.Name == "ext_stone_wall" && !stone.IsRoof, "projection.toml assembly 1 is ext_stone_wall");
    Check(GUO.Dss.Bim.BimProjectionTable.TryGet(2, out var timber) && timber.Name == "int_timber_partition", "projection.toml assembly 2 is int_timber_partition");
    Check(GUO.Dss.Bim.BimProjectionTable.TryGet(3, out var roof) && roof.IsRoof, "projection.toml assembly 3 is timber_roof");
    Check(GUO.Dss.Bim.BimProjectionTable.ClassifyJunction(0b0101) == GUO.Dss.Bim.BimJunctionKind.I, "N+S is an I junction");
    Check(GUO.Dss.Bim.BimProjectionTable.ClassifyJunction(0b0011) == GUO.Dss.Bim.BimJunctionKind.L, "N+E is an L junction");
    Check(GUO.Dss.Bim.BimProjectionTable.ClassifyJunction(0b0111) == GUO.Dss.Bim.BimJunctionKind.T, "N+E+S is a T junction");
    Check(GUO.Dss.Bim.BimProjectionTable.ClassifyJunction(0b1111) == GUO.Dss.Bim.BimJunctionKind.X, "N+E+S+W is an X junction");

    // Golden PortalState payload matching uo-protocol bim_structures_0xbf_4e5b_all_variants_roundtrip.
    byte[] portalPayload = new byte[] { 0x02, 0x80, 0x00, 0x00, 0x01, 0x80, 0x00, 0x00, 0x0A, 0x00 };
    var pr = new GUO.IO.StackDataReader(portalPayload);
    Check(GUO.Dss.Bim.BimWire.TryRead(ref pr, out var portalMsg)
        && portalMsg.Kind == GUO.Dss.Bim.BimMessageKind.PortalState
        && portalMsg.StructureSerial == 0x80000001u
        && portalMsg.PortalSerial == 0x8000000Au
        && portalMsg.PortalState == GUO.Dss.Bim.BimPortalState.Open,
        "decodes golden 0xBF 0x4E5B PortalState vector");

    var store = new GUO.Dss.Bim.BimStructureStore();
    var snap = new GUO.Dss.Bim.BimWireMessage
    {
        Kind = GUO.Dss.Bim.BimMessageKind.Snapshot,
        StructureSerial = 0x80000001u,
        Facet = 1,
        OriginX = 1000,
        OriginY = 1000,
        OriginZ = 0,
        Rotation = 0,
        Cells = new List<GUO.Dss.Bim.BimCell>
        {
            new GUO.Dss.Bim.BimCell(0x80000002u, 0, 4000, 4000, 4020, 4016, 0, GUO.Dss.Bim.BimEnclosure.Indoor, true, 7)
        },
        Walls = new List<GUO.Dss.Bim.BimWall>
        {
            new GUO.Dss.Bim.BimWall(0x80000004u, 0, 4000, 4000, 4020, 4000, 250, 3000, 1, 2400, 2400)
        },
        Portals = new List<GUO.Dss.Bim.BimPortal>
        {
            new GUO.Dss.Bim.BimPortal(0x8000000Au, 0x80000004u, 4, 4, 0, 2100, GUO.Dss.Bim.BimPortalKind.Door, GUO.Dss.Bim.BimPortalState.Closed)
        }
    };
    Check(store.Apply(snap) && store.Count == 1, "stores BIM snapshot");
    Check(store.TryGetCutawayGroupAt(1, 1001, 1001, out uint sid, out ushort cg) && sid == 0x80000001u && cg == 7, "resolves authoritative cutaway_group");
    Check(store.Apply(portalMsg), "applies PortalState delta");
    Check(store.TryGet(0x80000001u, out var st), "portal delta lookup by structure serial");
    Check(st.Portals[0x8000000Au].State == GUO.Dss.Bim.BimPortalState.Open, "PortalState delta updates portal state");
    Check(store.Apply(new GUO.Dss.Bim.BimWireMessage
    {
        Kind = GUO.Dss.Bim.BimMessageKind.WallBreach,
        StructureSerial = 0x80000001u,
        WallSerial = 0x80000004u,
        WallHp = 0,
        Breach = new GUO.Dss.Bim.BimPortal(0x8000000Fu, 0x80000004u, 10, 6, 0, 2000, GUO.Dss.Bim.BimPortalKind.Breach, GUO.Dss.Bim.BimPortalState.Open)
    }) && st.Walls[0x80000004u].Hp == 0 && st.Portals.ContainsKey(0x8000000Fu), "applies WallBreach delta");
    Check(store.Apply(new GUO.Dss.Bim.BimWireMessage
    {
        Kind = GUO.Dss.Bim.BimMessageKind.WallRepaired,
        StructureSerial = 0x80000001u,
        WallSerial = 0x80000004u,
        WallHp = 2400,
        RemovedBreaches = new List<uint> { 0x8000000Fu }
    }) && st.Walls[0x80000004u].Hp == 2400 && !st.Portals.ContainsKey(0x8000000Fu), "applies WallRepaired delta");
    // Cycle 9: multi-storey cutaway disambiguation, CellAtmosphere (0x06), and StairsSync (0x07)
    var twoStoreySnap = new GUO.Dss.Bim.BimWireMessage
    {
        Kind = GUO.Dss.Bim.BimMessageKind.Snapshot,
        StructureSerial = 0x80000001u,
        Facet = 1,
        OriginX = 1000,
        OriginY = 1000,
        OriginZ = 0,
        Rotation = 0,
        Cells = new List<GUO.Dss.Bim.BimCell>
        {
            new GUO.Dss.Bim.BimCell(0x80000002u, 0, 4000, 4000, 4020, 4016, 0, GUO.Dss.Bim.BimEnclosure.Indoor, true, 7),
            new GUO.Dss.Bim.BimCell(0x80000003u, 1, 4000, 4000, 4020, 4016, 3500, GUO.Dss.Bim.BimEnclosure.Indoor, true, 8)
        },
        Walls = new List<GUO.Dss.Bim.BimWall>
        {
            new GUO.Dss.Bim.BimWall(0x80000004u, 0, 4000, 4000, 4020, 4000, 250, 3000, 1, 2400, 2400)
        },
        Portals = new List<GUO.Dss.Bim.BimPortal>
        {
            new GUO.Dss.Bim.BimPortal(0x8000000Au, 0x80000004u, 4, 4, 0, 2100, GUO.Dss.Bim.BimPortalKind.Door, GUO.Dss.Bim.BimPortalState.Closed)
        }
    };
    Check(store.Apply(twoStoreySnap), "stores two-storey BIM snapshot");
    Check(
        store.TryGetCutawayGroupAt(1, 1001, 1001, 0, out _, out ushort cg0, out short lv0) && cg0 == 7 && lv0 == 0,
        "resolves ground-storey cutaway_group at Z=0");
    Check(
        store.TryGetCutawayGroupAt(1, 1001, 1001, 35, out _, out ushort cg1, out short lv1) && cg1 == 8 && lv1 == 1,
        "resolves upper-storey cutaway_group at Z=35");

    // Golden 0xBF 0x4E5B CellAtmosphere (0x06): structure=0x80000001, count=1, cell=0x80000002, smoke=10000, heat=120000
    byte[] atmoBytes = new byte[]
    {
        0x06,
        0x80, 0x00, 0x00, 0x01,
        0x00, 0x01,
        0x80, 0x00, 0x00, 0x02,
        0x00, 0x00, 0x27, 0x10,
        0x00, 0x01, 0xD4, 0xC0
    };
    var atmoReader = new GUO.IO.StackDataReader(atmoBytes);
    Check(
        GUO.Dss.Bim.BimWire.TryRead(ref atmoReader, out var atmoMsg)
        && atmoMsg.Kind == GUO.Dss.Bim.BimMessageKind.CellAtmosphere
        && atmoMsg.Atmospheres.Count == 1
        && atmoMsg.Atmospheres[0].Smoke == 10000
        && atmoMsg.Atmospheres[0].HeatMilliC == 120000,
        "decodes golden 0xBF 0x4E5B CellAtmosphere vector");
    Check(
        store.Apply(atmoMsg)
        && store.TryGetAtmosphereAt(1, 1001, 1001, 0, out uint smoke, out int heat, out byte smokeAlpha, out byte heatAlpha)
        && smoke == 10000 && heat == 120000 && smokeAlpha > 100 && heatAlpha > 50,
        "applies CellAtmosphere and computes visual overlay intensities");

    // Golden 0xBF 0x4E5B StairsSync (0x07): structure=0x80000001, count=1, stair=0x80000020, from=0x80000002, to=0x80000003, w=4, h=3000
    byte[] stairBytes = new byte[]
    {
        0x07,
        0x80, 0x00, 0x00, 0x01,
        0x00, 0x01,
        0x80, 0x00, 0x00, 0x20,
        0x80, 0x00, 0x00, 0x02,
        0x80, 0x00, 0x00, 0x03,
        0x00, 0x04,
        0x00, 0x00, 0x0B, 0xB8
    };
    var stairReader = new GUO.IO.StackDataReader(stairBytes);
    Check(
        GUO.Dss.Bim.BimWire.TryRead(ref stairReader, out var stairMsg)
        && stairMsg.Kind == GUO.Dss.Bim.BimMessageKind.StairsSync
        && stairMsg.Stairs.Count == 1
        && stairMsg.Stairs[0].WidthQ == 4
        && stairMsg.Stairs[0].ClearHeightMm == 3000,
        "decodes golden 0xBF 0x4E5B StairsSync vector");
    Check(
        store.Apply(stairMsg)
        && store.TryGetStairsAt(1, 1001, 1001, 0, out var groundStairs) && groundStairs.Count == 1
        && store.TryGetStairsAt(1, 1001, 1001, 35, out var upperStairs) && upperStairs.Count == 1,
        "resolves stairwell links from both ground and upper storeys");

    // Cycle 13: authoritative 3D cutaway + BimRenderPlanner walls/portals/atmosphere overlays.
    Check(
        store.ShouldCutObject(1, 1001, 1001, 0, 1001, 1001, 35, isRoof: false),
        "ground-floor player cuts upper-storey BIM objects");
    Check(
        !store.ShouldCutObject(1, 1001, 1001, 35, 1001, 1001, 35, isRoof: false),
        "upper-storey player reveals upper-storey BIM objects");
    Check(
        !store.ShouldCutObject(1, 1001, 1001, 0, 1200, 1200, 35, isRoof: true),
        "BIM cutaway never leaks into distant buildings");

    var draws = new System.Collections.Generic.List<GUO.Dss.Bim.BimDrawCommand>();
    var overlays = new System.Collections.Generic.List<GUO.Dss.Bim.BimAtmosphereOverlay>();
    GUO.Dss.Bim.BimRenderPlanner.BuildFrame(
        store, 1, 1001, 1001, 0, 990, 990, 1020, 1020, draws, overlays);
    Check(draws.Count > 0, "BimRenderPlanner emits wall/portal draw commands in viewport");
    {
        var zs = new List<int>();
        GUO.Dss.Bim.BimRenderPlanner.CollectWallCourseZs(10, 2000, zs);
        Check(zs.SequenceEqual(new[] { 10 }), "2000mm wall emits one course at base Z (#132)");
        GUO.Dss.Bim.BimRenderPlanner.CollectWallCourseZs(10, 3500, zs);
        Check(zs.SequenceEqual(new[] { 10, 25 }), "3500mm wall stacks a second course to Z+35 with no gap (#132)");
        GUO.Dss.Bim.BimRenderPlanner.CollectWallCourseZs(10, 5000, zs);
        Check(zs.SequenceEqual(new[] { 10, 30, 40 }), "5000mm wall stacks three courses to Z+50 with no gap (#132)");
    }
    Check(GUO.Dss.Bim.BimProjectionTable.ResolvePortalGraphic(
            GUO.Dss.Bim.BimPortalKind.Window, GUO.Dss.Bim.BimPortalState.Open, true) == 0x001E
        && GUO.Dss.Bim.BimProjectionTable.ResolvePortalGraphic(
            GUO.Dss.Bim.BimPortalKind.Window, GUO.Dss.Bim.BimPortalState.Open, false) == 0x001F
        && GUO.Dss.Bim.BimProjectionTable.ResolvePortalGraphic(
            GUO.Dss.Bim.BimPortalKind.Window, GUO.Dss.Bim.BimPortalState.Destroyed, true) == 0
        && GUO.Dss.Bim.BimProjectionTable.ResolvePortalGraphic(
            GUO.Dss.Bim.BimPortalKind.Door, GUO.Dss.Bim.BimPortalState.Open, true) == 0,
        "open BIM window retains sill/lintel graphic while destroyed window and open door clear (#131)");
    Check(draws.Exists(d => d.IsStair), "BimRenderPlanner emits stair draw commands from StairsSync");
    Check(
        GUO.Dss.Bim.BimRenderPlanner.CalculateTileDepthZ(1002, 1002, 0)
            > GUO.Dss.Bim.BimRenderPlanner.CalculateTileDepthZ(1001, 1001, 0),
        "per-tile DepthZ preserves isometric front-to-back occlusion");
    GUO.Dss.Bim.BimProjectionTable.RegisterSpriteOverride(
        GUO.Dss.Bim.BimProjectionTable.ExtStoneWall,
        GUO.Dss.Bim.BimJunctionKind.L,
        "res://assets/bim/ext_stone_wall_L_88x88.png");
    Check(
        GUO.Dss.Bim.BimProjectionTable.TryGetSpriteOverride(
            GUO.Dss.Bim.BimProjectionTable.ExtStoneWall,
            GUO.Dss.Bim.BimJunctionKind.L,
            out string spritePath) && spritePath.EndsWith("88x88.png"),
        "registers and resolves 88x88 sprite overrides by assembly + junction");
    GUO.Dss.Bim.BimProjectionTable.RegisterSpriteOverride(
        GUO.Dss.Bim.BimProjectionTable.ExtStoneWall,
        GUO.Dss.Bim.BimJunctionKind.L,
        null);
    Check(overlays.Exists(o => o.SmokeAlpha > 0 && o.HeatGlowAlpha > 0),
        "BimRenderPlanner emits smoke/heat atmosphere overlays for burning cells");

    Check(store.Apply(new GUO.Dss.Bim.BimWireMessage
    {
        Kind = GUO.Dss.Bim.BimMessageKind.StructureRemoved,
        StructureSerial = 0x80000001u
    }) && store.Count == 0, "applies StructureRemoved delta");
}

// Cycle 15: DssMapModel pan/zoom, 4-angle rotation, fog-of-war, pins, and live BimStructureStore overlay.
{
    var mapStore = new GUO.Dss.Bim.BimStructureStore();
    mapStore.Apply(new GUO.Dss.Bim.BimWireMessage
    {
        Kind = GUO.Dss.Bim.BimMessageKind.Snapshot,
        StructureSerial = 0x80000100u,
        Facet = 0,
        OriginX = 1400,
        OriginY = 1600,
        OriginZ = 0,
        Rotation = 0,
        Cells = new System.Collections.Generic.List<GUO.Dss.Bim.BimCell>
        {
            new GUO.Dss.Bim.BimCell(0x80000101u, 0, 5600, 6400, 5624, 6420, 0, GUO.Dss.Bim.BimEnclosure.Indoor, true, 1),
            new GUO.Dss.Bim.BimCell(0x80000102u, 1, 5600, 6400, 5624, 6420, 3500, GUO.Dss.Bim.BimEnclosure.Indoor, true, 2)
        },
        Walls = new System.Collections.Generic.List<GUO.Dss.Bim.BimWall>
        {
            new GUO.Dss.Bim.BimWall(0x80000110u, 0, 5600, 6400, 5624, 6400, 250, 3000, 1, 80, 100),
            new GUO.Dss.Bim.BimWall(0x80000111u, 1, 5600, 6400, 5624, 6400, 250, 3000, 1, 100, 100)
        },
        Portals = new System.Collections.Generic.List<GUO.Dss.Bim.BimPortal>
        {
            new GUO.Dss.Bim.BimPortal(0x80000120u, 0x80000110u, 8, 4, 0, 2100, GUO.Dss.Bim.BimPortalKind.Door, GUO.Dss.Bim.BimPortalState.Open),
            new GUO.Dss.Bim.BimPortal(0x80000121u, 0x80000110u, 16, 4, 0, 2100, GUO.Dss.Bim.BimPortalKind.Breach, GUO.Dss.Bim.BimPortalState.Destroyed)
        }
    });
    mapStore.Apply(new GUO.Dss.Bim.BimWireMessage
    {
        Kind = GUO.Dss.Bim.BimMessageKind.CellAtmosphere,
        StructureSerial = 0x80000100u,
        Atmospheres = new System.Collections.Generic.List<GUO.Dss.Bim.BimCellAtmosphere>
        {
            new GUO.Dss.Bim.BimCellAtmosphere(0x80000101u, 12000, 150000)
        }
    });
    mapStore.Apply(new GUO.Dss.Bim.BimWireMessage
    {
        Kind = GUO.Dss.Bim.BimMessageKind.StairsSync,
        StructureSerial = 0x80000100u,
        Stairs = new System.Collections.Generic.List<GUO.Dss.Bim.BimStair>
        {
            new GUO.Dss.Bim.BimStair(0x80000130u, 0x80000101u, 0x80000102u, 4, 3000)
        }
    });

    var map = new GUO.Dss.Map.DssMapModel();
    map.UpdatePlayer(0, 1402, 1602, 0, 2, mapStore);
    Check(map.Mode == GUO.Dss.Map.DssMapMode.Minimap, "DssMapModel starts in corner minimap mode");
    Check(map.ActiveFloor == 0, "DssMapModel syncs active floor from BimStructureStore");
    Check(map.IsExplored(0, 1402, 1602) && !map.IsExplored(0, 1600, 1800), "fog-of-war marks local chunks explored");

    map.ToggleFullscreen();
    Check(map.Mode == GUO.Dss.Map.DssMapMode.Fullscreen, "ToggleFullscreen enters fullscreen mode");
    map.SetZoom(99f);
    Check(map.Zoom == GUO.Dss.Map.DssMapModel.MaxZoom, "zoom clamps to MaxZoom");
    map.SetZoom(0.01f);
    Check(map.Zoom == GUO.Dss.Map.DssMapModel.MinZoom, "zoom clamps to MinZoom");
    map.SetZoom(2.0f);

    // Verify exact WorldToScreen <-> ScreenToWorld round-trip across all 4 discrete 90-degree rotations.
    for (byte rot = 0; rot < 4; rot++)
    {
        map.SetRotationSteps(rot);
        map.WorldToScreen(1410.5f, 1597.25f, 800f, 600f, out float sx, out float sy);
        map.ScreenToWorld(sx, sy, 800f, 600f, out float wx, out float wy);
        Check(MathF.Abs(wx - 1410.5f) < 0.001f && MathF.Abs(wy - 1597.25f) < 0.001f,
            $"DssMapModel world<->screen round-trip holds at {rot * 90} deg");
    }
    map.SetRotationSteps(0);

    // Pan detaches from player; recenter restores follow.
    map.PanByPixels(80f, -40f);
    Check(!map.FollowPlayer && map.CenterX < 1402f && map.CenterY > 1602f, "PanByPixels shifts map center");
    map.RecenterOnPlayer();
    Check(map.FollowPlayer && map.CenterX == 1402f && map.CenterY == 1602f, "RecenterOnPlayer snaps back");

    // Pins add and remove by radius.
    map.AddPin(new GUO.Dss.Map.DssMapPin(1405, 1605, 0, "Blue Portal", GUO.Dss.Map.DssMapPinKind.BluePortal));
    Check(map.Pins.Count == 1, "AddPin stores waypoint/portal marker");

    // Live BIM overlay on Floor 0 includes F0 cell, damaged F0 wall, Open door + Breach, ascending stair, smoke/heat, and pin.
    var frame = new GUO.Dss.Map.DssMapOverlayFrame();
    map.BuildOverlay(mapStore, 0, 800f, 600f, frame);
    Check(frame.Cells.Count == 1 && frame.Cells[0].SmokeAlpha > 100 && frame.Cells[0].HeatGlowAlpha > 100,
        "DssMapModel emits F0 BIM cell with smoke/heat atmosphere overlay");
    Check(frame.Walls.Count == 1 && frame.Walls[0].IsDamaged, "DssMapModel emits damaged F0 BIM wall");
    Check(frame.Portals.Count == 2, "DssMapModel emits F0 open door and breach portals");
    Check(frame.Stairs.Count == 1 && frame.Stairs[0].Ascending, "DssMapModel emits ascending stair marker on F0");
    Check(frame.Pins.Count == 1, "DssMapModel includes visible map pins");

    // Stepping to Floor 1 filters out F0 walls/portals/atmosphere and shows descending stair.
    map.StepFloor(1);
    map.BuildOverlay(mapStore, 0, 800f, 600f, frame);
    Check(map.ActiveFloor == 1 && frame.Cells.Count == 1 && frame.Cells[0].SmokeAlpha == 0,
        "StepFloor(1) filters overlay to upper storey");
    Check(frame.Walls.Count == 1 && !frame.Walls[0].IsDamaged, "F1 wall is intact and isolated from F0");
    Check(frame.Portals.Count == 0, "F0 portals do not leak onto F1");
    Check(frame.Stairs.Count == 1 && !frame.Stairs[0].Ascending, "F1 shows descending stair marker");

    Check(map.RemoveNearestPin(1406, 1604, 3) && map.Pins.Count == 0, "RemoveNearestPin removes pin within radius");
}

DssTests.BimVisualTests.Run(Check);
DssTests.SightTests.Run(Check);
DssTests.Ui.LayoutPresetTests.Run(Check);

// Refused action feedback near the character: 0x27 text, dedup, max stack, TTL and fade (#96).
{
    Check(RefusalModel.DenyMoveText(0) == "Você não pode pegar isso.", "code 0 maps to cannot pick up");
    Check(RefusalModel.DenyMoveText(1) == "Longe demais.", "code 1 maps to too far");
    Check(RefusalModel.DenyMoveText(2) == "Fora de vista.", "code 2 maps to out of sight");
    Check(RefusalModel.DenyMoveText(3) == "Pertence a outro.", "code 3 maps to not yours");
    Check(RefusalModel.DenyMoveText(4) == "Você já está segurando algo.", "code 4 maps to already holding");
    Check(RefusalModel.DenyMoveText(99) == "Não foi possível mover o item.", "unknown code uses generic Portuguese fallback");

    var feed = new RefusalFeed();
    Check(!feed.Push("   ", 100), "blank refusal is ignored");
    Check(feed.Push("Longe demais.", 100) && feed.Entries.Count == 1, "first refusal is queued");
    Check(!feed.Push("Longe demais.", 500) && feed.Entries.Count == 1, "duplicate inside dedup window is suppressed");
    Check(feed.Push("Fora de vista.", 600) && feed.Entries.Count == 2, "distinct refusal stacks up to max");
    Check(feed.Push("Pertence a outro.", 700) && feed.Entries.Count == RefusalModel.MaxEntries && feed.Entries[0].Text == "Fora de vista.",
        "stack caps at MaxEntries and drops oldest");
    Check(feed.Push("Longe demais.", 100 + RefusalModel.DedupWindowMs) && feed.Entries.Count == RefusalModel.MaxEntries,
        "same refusal is accepted again after dedup window");

    var entry = new RefusalEntry("Longe demais.", 1000);
    Check(RefusalModel.Alpha(entry, 1000) == 1f, "full opacity on appearance");
    Check(RefusalModel.Alpha(entry, 1000 + RefusalModel.LifetimeMs - RefusalModel.FadeMs) == 1f, "full opacity until fade starts");
    float mid = RefusalModel.Alpha(entry, 1000 + RefusalModel.LifetimeMs - RefusalModel.FadeMs / 2);
    Check(mid > 0.45f && mid < 0.55f, "halfway through fade alpha is ~0.5");
    Check(RefusalModel.Alpha(entry, 1000 + RefusalModel.LifetimeMs) == 0f, "zero opacity at expiry");

    Check(feed.Prune(100 + RefusalModel.DedupWindowMs + RefusalModel.LifetimeMs) && feed.Entries.Count == 0,
        "prune removes expired refusals");
}

// HUD opponent frame: selection, status tags, normalized fill, and non-overlapping layout (#95).
{
    const uint player = 0x00000001, mobA = 0x00000010, mobB = 0x00000020, item = 0x40000030;
    Check(OpponentModel.PickSerial(player, mobA, mobB, true, false, false) == mobA, "LastAttack takes priority");
    Check(OpponentModel.PickSerial(player, player, mobB, true, true, false) == mobB, "never targets self as opponent");
    Check(OpponentModel.PickSerial(player, 0, mobB, true, true, false) == mobB, "LastTarget mobile shown in war mode");
    Check(OpponentModel.PickSerial(player, 0, mobB, true, false, true) == mobB, "LastTarget mobile shown while targeting");
    Check(OpponentModel.PickSerial(player, 0, mobB, true, false, false) == 0, "LastTarget ignored out of combat");
    Check(OpponentModel.PickSerial(player, 0, item, false, true, true) == 0, "item LastTarget ignored");
    Check(OpponentModel.ShouldShow(true, false, false, false), "living mobile is shown");
    Check(!OpponentModel.ShouldShow(false, false, false, false), "missing mobile is hidden");
    Check(!OpponentModel.ShouldShow(true, true, false, false), "destroyed mobile is hidden");
    Check(!OpponentModel.ShouldShow(true, false, true, false), "dead mobile is hidden");
    Check(!OpponentModel.ShouldShow(true, false, false, true), "self is hidden");

    var (fullFill, hasFull) = OpponentModel.LifeFill(25, 25);
    var (halfFill, hasHalf) = OpponentModel.LifeFill(12, 25);
    var (noFill, hasNone) = OpponentModel.LifeFill(10, 0);
    Check(hasFull && MathF.Abs(fullFill - 1f) < 0.001f, "full life fill is 1");
    Check(hasHalf && halfFill > 0.47f && halfFill < 0.49f, "scaled life fill is normalized without raw numbers");
    Check(!hasNone && noFill == 0f, "unknown max hits hides meter");
    Check(OpponentModel.LifeFill(40, 25).Fill == 1f && OpponentModel.LifeFill(-5, 25).Fill == 0f, "life fill clamps to [0, 1]");

    var rPlain = new OpponentReading(mobA, "Orc", Standing.Enemy, 0.5f, true, false, false, false);
    var rPoison = new OpponentReading(mobA, "Orc", Standing.Enemy, 0.5f, true, true, false, false);
    var rBoth = new OpponentReading(mobA, "Orc", Standing.Enemy, 0.5f, true, true, true, false);
    var rInvul = new OpponentReading(mobA, "Lorde", Standing.Invulnerable, 1f, true, true, true, true);
    Check(rPlain.StatusTag == "", "no raw numbers on opponent meter");
    Check(rPoison.StatusTag == "Envenenado", "poisoned status tag shown");
    Check(rBoth.StatusTag == "Veneno · Paralisado", "combined status tag shown");
    Check(rInvul.StatusTag == "Invulnerável", "invulnerable status tag takes precedence");

    foreach (float scale in new[] { 1f, 2f })
    {
        int w = 1920, h = 1080;
        var opp = OpponentLayout.For(w, h, scale);
        var orb = OrbLayout.For(w, h, scale);
        var bar = HotbarLayout.For(w, h, orb.Clear(0, scale), (int) MathF.Round(22 * scale), 1f / scale);
        int orbTop = h - orb.Bottom - orb.Side;
        int barW = (int) MathF.Ceiling(HotbarLayout.Wide(bar.Side) * scale);
        int barH = (int) MathF.Ceiling(HotbarLayout.High(bar.Side) * scale);
        Check(!opp.Overlaps(orb.Margin, orbTop, orb.Side, orb.Side), $"opponent does not overlap left orb at {scale}x");
        Check(!opp.Overlaps(w - orb.Margin - orb.Side, orbTop, orb.Side, orb.Side), $"opponent does not overlap right orb at {scale}x");
        Check(!opp.Overlaps(bar.X, bar.Y, barW, barH), $"opponent does not overlap hotbar at {scale}x");
    }
}

// HUD active effects: signs + words, weight steps, timed passthrough, and layout (#134).
{
    Check(EffectsModel.Collect(false, false, 100, 400).Count == 0, "healthy light character shows no effects");
    Check(EffectsModel.WeightCondition(100, 0) == null, "unknown max weight shows nothing");
    Check(EffectsModel.WeightCondition(339, 400) == null, "under 85% weight shows nothing");
    Check(EffectsModel.WeightCondition(340, 400)?.Kind == EffectKind.WeightHigh, "85% weight shows Carga pesada");
    Check(EffectsModel.WeightCondition(400, 400)?.Kind == EffectKind.WeightFull, "100% weight shows No limite");
    Check(EffectsModel.WeightCondition(401, 400)?.Kind == EffectKind.Overweight, "over max weight shows Sobrecarregado");

    var timed = new[] { new EffectItem(EffectKind.Buff, "+", "Foco") };
    var all = EffectsModel.Collect(true, true, 420, 400, timed);
    Check(all.Count == 4, "collects poison, paralysis, overweight and timed buff");
    Check(all.All(e => !string.IsNullOrWhiteSpace(e.Sign) && !string.IsNullOrWhiteSpace(e.Label)), "every effect carries sign and label");
    Check(all[3].DisplayDetail == "", "timed buff without server duration invents no time");
    Check(EffectsModel.SampleNone().Count == 0 && EffectsModel.SampleOne().Count == 1 && EffectsModel.SampleAll().Count == 4,
        "samples cover none, one and all conditions");
    Check(EffectsModel.SampleAll()[3].DisplayDetail == "45s", "server duration formats as seconds");

    foreach (float scale in new[] { 1f, 2f })
    {
        int w = 1920, h = 1080;
        var fx = EffectsLayout.For(w, h, scale);
        var opp = OpponentLayout.For(w, h, scale);
        var orb = OrbLayout.For(w, h, scale);
        var bar = HotbarLayout.For(w, h, orb.Clear(0, scale), (int) MathF.Round(22 * scale), 1f / scale);
        int orbTop = h - orb.Bottom - orb.Side;
        int barW = (int) MathF.Ceiling(HotbarLayout.Wide(bar.Side) * scale);
        int barH = (int) MathF.Ceiling(HotbarLayout.High(bar.Side) * scale);
        Check(!fx.Overlaps(opp.X, opp.Y, opp.Width, opp.Height, 4, scale), $"effects do not overlap opponent frame at {scale}x");
        Check(!fx.Overlaps(orb.Margin, orbTop, orb.Side, orb.Side, 4, scale), $"effects do not overlap left orb at {scale}x");
        Check(!fx.Overlaps(w - orb.Margin - orb.Side, orbTop, orb.Side, orb.Side, 4, scale), $"effects do not overlap right orb at {scale}x");
        Check(!fx.Overlaps(bar.X, bar.Y, barW, barH, 4, scale), $"effects do not overlap hotbar at {scale}x");
    }
}

// Journal speaker actions: system/no-serial/self rules, out-of-view gating, and reused entries (#97).
{
    const uint me = 0x00000001, alice = 0x00000010, bob = 0x00000020;
    var sysLine = new JournalLine(1, "10:00", "Sistema", "Aviso.", null, JournalTone.System, JournalKind.System, alice);
    var noSerial = new JournalLine(2, "10:01", "Aldous", "Olá.", null, JournalTone.Regular, JournalKind.Speech, 0);
    var selfLine = new JournalLine(3, "10:02", "Eu", "Oi.", null, JournalTone.Regular, JournalKind.Speech, me);
    var inView = new JournalLine(4, "10:03", "Alice", "Bom dia!", null, JournalTone.Regular, JournalKind.Speech, alice);

    Check(!JournalModel.Offer(null, me, true).Visible, "null line offers nothing");
    Check(!JournalModel.Offer(sysLine, me, true).Visible, "system line offers nothing even with serial");
    Check(!JournalModel.Offer(noSerial, me, true).Visible, "line without serial offers nothing");
    Check(!JournalModel.Offer(selfLine, me, true).Visible, "own speech offers nothing");

    SpeakerOffer near = JournalModel.Offer(inView, me, inView: true);
    Check(near.CanTarget && near.CanLook && near.CanReply && near.Status == "", "in-view speaker offers target, look, reply");

    SpeakerOffer far = JournalModel.Offer(inView, me, inView: false);
    Check(!far.CanTarget && !far.CanLook && far.CanReply && far.Status.Contains("fora de vista"),
        "out-of-view speaker disables target/look and explains why");

    // Reused entry cleared to serial 0 must never keep offering the old speaker.
    var reused = inView with { Speaker = "Sistema", Text = "Novo aviso.", Tone = JournalTone.System, Kind = JournalKind.System, Serial = 0 };
    Check(!JournalModel.Offer(reused, me, inView: true).Visible, "reused entry with cleared serial offers nothing");
    var reusedOther = inView with { Speaker = "Bob", Text = "Ei!", Serial = bob };
    Check(reusedOther.Serial == bob && JournalModel.Offer(reusedOther, me, inView: true).Visible,
        "reused entry carries only the new speaker serial");
}

// Agent ShardUi store, formatter, and event validation (#91).
{
    var store = new ShardUiStore();
    Check(store.All().Count == 0, "ShardUiStore starts empty");
    Check(ShardUiModel.TryParseWindowId("0x0000002A", out uint hexId) && hexId == 42, "parses hex window id");
    Check(ShardUiModel.TryParseWindowId("42", out uint decId) && decId == 42, "parses decimal window id");
    Check(!ShardUiModel.TryParseWindowId("not-a-num", out _), "rejects invalid window id");

    var root = new UiNode
    {
        Id = 1,
        Kind = UiKind.Column,
        Held = new List<UiNode>
        {
            new() { Id = 2, Kind = UiKind.Text, Text = "Labirinto" },
            new() { Id = 3, Kind = UiKind.Bar, Value = 3, Max = 10 },
            new() { Id = 4, Kind = UiKind.Countdown, Value = 45 },
            new() { Id = 5, Kind = UiKind.Button, Text = "Abrir" },
        },
    };
    Check(store.ApplyUpdate(42, new UiUpdate { Op = UiOp.Open, Window = 42, Title = "Painel", Root = root }),
        "ShardUiStore opens valid window");
    List<string> lines = ShardUiModel.FormatWindow(store.Find(42));
    Check(lines.Count == 5
        && lines[0] == "[SHARDUI] window=0x0000002A title=\"Painel\""
        && lines[1].Contains("[text #2] Labirinto")
        && lines[2].Contains("[bar #3] 3/10")
        && lines[3].Contains("[countdown #4] 45s")
        && lines[4].Contains("[button #5] Abrir"),
        "FormatWindow prints header, text, bar, countdown and button");

    Check(ShardUiModel.TryBuildClick(store, 42, 5, out byte[] clickPkt, out string clickErr)
        && clickErr == null
        && clickPkt.SequenceEqual(UiWire.PressEvent(42, 5)),
        "TryBuildClick emits exact 0xBF 0x4E59 press event");
    Check(!ShardUiModel.TryBuildClick(store, 42, 2, out _, out string notBtnErr) && notBtnErr.Contains("not a Button"),
        "TryBuildClick rejects non-button widget");
    Check(!ShardUiModel.TryBuildClick(store, 99, 5, out _, out _), "TryBuildClick rejects closed window");

    // Change updates widget in place.
    var change = new UiUpdate
    {
        Op = UiOp.Change,
        Window = 42,
        Changes = new List<UiChange>
        {
            new() { Kind = UiChangeKind.Replace, Id = 2, Node = new UiNode { Id = 2, Kind = UiKind.Text, Text = "Atualizado" } },
        },
    };
    Check(store.ApplyUpdate(42, change) && store.Find(42).Tree.Find(2).Text == "Atualizado",
        "ShardUiStore applies UiOp.Change");

    Check(ShardUiModel.TryBuildClose(store, 42, out byte[] closePkt, out _) && closePkt.SequenceEqual(UiWire.CloseEvent(42)),
        "TryBuildClose emits exact 0xBF 0x4E59 close event");
    Check(store.ApplyUpdate(42, new UiUpdate { Op = UiOp.Close, Window = 42 }) && store.All().Count == 0,
        "ShardUiStore removes window on close");
}

// Item comparison tooltips beside worn item (#100).
{
    Check(GUO.Dss.Ui.Kit.TipModel.WornTag == "em uso", "worn comparison card uses Portuguese badge 'em uso'");
    Check(GUO.Dss.Ui.Kit.TipModel.CompareLayers(0x01, false).SequenceEqual(new byte[] { 0x01, 0x02 }),
        "one-handed item compares against one-handed and two-handed layers");
    Check(GUO.Dss.Ui.Kit.TipModel.CompareLayers(0x02, false).SequenceEqual(new byte[] { 0x02, 0x01 }),
        "two-handed item compares against two-handed and one-handed layers");
    Check(GUO.Dss.Ui.Kit.TipModel.CompareLayers(0x08, false).SequenceEqual(new byte[] { 0x08 }),
        "ring compares against worn ring layer");
    Check(GUO.Dss.Ui.Kit.TipModel.CompareLayers(0x06, true).Length == 0
        && GUO.Dss.Ui.Kit.TipModel.CompareLayers(0x15, false).Length == 0
        && GUO.Dss.Ui.Kit.TipModel.CompareLayers(0x00, false).Length == 0,
        "equipped items, backpacks and non-wearable items skip comparison");

    foreach (float scale in new[] { 1f, 2f })
    {
        var it = (300f * scale, 200f * scale, 326f * scale, 222f * scale);
        var a = (180f * scale, 100f * scale);
        var b = (180f * scale, 100f * scale);
        var screen = (1280f * scale, 720f * scale);
        var (first, second) = GUO.Dss.Ui.Kit.TipModel.BesidePair(it, a, b, screen, 4f * scale);
        bool clearOfIt(float x, float y, (float X, float Y) s) =>
            x >= it.Item3 || x + s.X <= it.Item1 || y >= it.Item4 || y + s.Y <= it.Item2;
        bool onScreen(float x, float y, (float X, float Y) s) =>
            x >= 0 && y >= 0 && x + s.X <= screen.Item1 && y + s.Y <= screen.Item2;
        Check(clearOfIt(first.X, first.Y, a) && clearOfIt(second.X, second.Y, b),
            $"pair stays clear of focused item at {scale}x");
        Check(onScreen(first.X, first.Y, a) && onScreen(second.X, second.Y, b),
            $"pair stays whole on screen at {scale}x");
        Check(first.X + a.Item1 <= second.X || second.X + b.Item1 <= first.X,
            $"pair stands side by side at {scale}x");
    }
}

Console.WriteLine($"dss_tests: {checks} checks passed");
