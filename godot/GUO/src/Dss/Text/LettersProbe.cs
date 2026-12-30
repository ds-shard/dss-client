// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GUO.Assets;
using GUO.Host;
using GUO.Input.Touch;

namespace GUO.Dss.Text;

/// <summary>
/// Writes a line in every font slot of the client data, with its own letters and with ours, and checks
/// that ours write Portuguese whole, stand where the client's did, and that runes stayed. It needs the
/// client data in <c>UO_CLIENT_DATA</c>, so CI does not run it:
/// <code>godot-console --headless --path godot/GUO res://src/Dss/Text/LettersProbe.tscn -- --sheet=/tmp/letters.png --density=2</code>
/// With <c>--card=PATH</c>, and without <c>--headless</c>, it draws a card of the client's own windows instead.
/// </summary>
public partial class LettersProbe : Node
{
    private const string Line = "The Quick Fox: HP 100/125, \"não\" é você? Ação ÂÃÁÊÉÇ!";
    private const int Wide = 560, Row = 34;
    private int _failed;

    public override void _Ready()
    {
        if (Asked("--card=") is { } card)
        {
            Card(card);
            return;
        }

        try
        {
            string data = System.Environment.GetEnvironmentVariable("UO_CLIENT_DATA");
            using UOFileManager was = Load(data, false), now = Load(data, true);
            int density = Asked("--density=") is { } d ? int.Parse(d) : 1;
            var rows = new List<Picture>();

            for (int slot = 0; slot < 23; slot++)
            {
                bool unicode = slot < 13;
                byte font = (byte) (unicode ? slot : slot - 13);
                string name = $"{(unicode ? "unicode" : "ascii")} {font}";
                bool runes = unicode ? font >= 7 : font == 8;
                Picture before = Old(was, unicode, font, density), after = Written(now, unicode, font, density, false);
                rows.Add(before);
                rows.Add(after ?? before);
                Check(after == null == runes, $"{name}: {(runes ? "runes stay" : "is ours")}");
                if (runes || after == null)
                    continue;

                GD.Print($"{name,-10} was {before.Width / density,4} wide, now {after.Width / density,4}");
                foreach (char c in FontPath.Portuguese + "abcxyzABCXYZ0123456789,.:;-'\"!?/%+()")
                {
                    Picture letter = now.Fonts.Letters.Paint(font, c, unicode, false, false, false, 0, density, out int advance);
                    Check(letter != null && advance > 0, $"{name} has a {c} of ours");
                    // The accent of a capital may stand above the line, where the client still draws it.
                    Check(letter == null || letter.Top >= (c < 128 ? -1 : -3), $"{name}: {c} stays in its line, above ({letter?.Top})");
                }
                (FontsLoader.CapitalLetter Was, FontsLoader.CapitalLetter Now)? e = was.Fonts.Capital(unicode, font) is { } a && now.Fonts.Capital(unicode, font) is { } b ? (a, b) : null;
                Check(e is { } x && Math.Abs(x.Was.Baseline - x.Now.Baseline) <= 2 && x.Was.Height == x.Now.Height, $"{name}: stands where it did, in a line as tall ({e})");
            }
            foreach (byte font in WorldText.Slots)
            {
                Check(now.Fonts.Letters.Has(true, font), $"world {font}: is ours");
                rows.Add(Written(now, true, font, density, true));
                int line = now.Fonts.GetHeightUnicode(font, "x", 0, TEXT_ALIGN_TYPE.TS_LEFT, 0);
                Check(line == now.Fonts.GetHeightUnicode(font, "Ãçg", 0, TEXT_ALIGN_TYPE.TS_LEFT, 0), $"world {font}: every line is as tall");
                foreach (char c in FontPath.Portuguese + "gjpqy,;()")
                {
                    Picture letter = now.Fonts.Letters.Paint(font, c, true, false, false, false, 0, 4, out _);
                    Check(letter is { Top: >= 0 } && letter.Top + letter.Height <= line, $"world {font}: {c} is whole in its line of {line} ({letter?.Top}, {letter?.Height})");
                }
            }
            rows.Add(Old(was, true, 1, density, 0x0008));
            rows.Add(Written(now, true, 1, density, true));

            if (Asked("--sheet=") is { } sheet)
                Draw(rows, sheet, density);
        }
        catch (Exception e)
        {
            GD.PrintErr(e);
            _failed++;
        }
        GD.Print(_failed == 0 ? "[letters] passed" : $"[letters] {_failed} failed");
        GetTree().Quit(_failed == 0 ? 0 : 1);
    }

    private static string Asked(string flag)
        => OS.GetCmdlineUserArgs().LastOrDefault(a => a.StartsWith(flag, StringComparison.Ordinal))?[flag.Length..];

    private async void Card(string path)
    {
        var card = new PanelContainer { Theme = UoTheme.Theme, Position = new Vector2(8, 8), Scale = new Vector2(2, 2) };
        var body = new VBoxContainer();
        card.AddChild(body);
        body.AddChild(GameFont.Name("Portais do Labirinto"));
        body.AddChild(new HSeparator());
        body.AddChild(GameFont.Heading("Dentro de uma janela: ação 12"));
        body.AddChild(UoTheme.Label("Você não é daqui, né? HP 100/125", UoTheme.Ink));
        body.AddChild(UoTheme.Label("The quick brown Fox jumps", UoTheme.Muted));
        body.AddChild(UoTheme.Button("Voltar ao começo", 120));
        body.AddChild(UoTheme.Button("Fechar", 120));
        GetViewport().OversamplingOverride = 2;
        AddChild(card);
        for (int i = 0; i < 4; i++)
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image image = GetViewport().GetTexture().GetImage();
        foreach (Control line in body.GetChildren().OfType<Control>())
            GD.Print($"{line.GetType().Name,-12} {line.Size}");
        GetTree().Quit(image.SavePng(path) == Error.Ok ? 0 : 1);
    }

    private static UOFileManager Load(string data, bool ours)
    {
        var files = new UOFileManager(UoDataProbe.ParseVersion(System.Environment.GetEnvironmentVariable("UO_CLIENT_VERSION") ?? "7.0.107.76"), data);
        files.Hues.Load();
        files.Fonts.OwnLetters = ours;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        files.Fonts.Load();
        GD.Print($"fonts loaded in {watch.ElapsedMilliseconds} ms, our letters: {ours}");
        return files;
    }

    /// <summary>The line in the client's own letters, each pixel a square of the screen's.</summary>
    private static Picture Old(UOFileManager f, bool unicode, byte font, int density, ushort flags = 0)
    {
        FontsLoader.FontInfo text = unicode
            ? f.Fonts.GenerateUnicode(font, Line, (ushort) (flags == 0 ? 0 : 0x34), 30, 0, TEXT_ALIGN_TYPE.TS_LEFT, flags, false, 0)
            : f.Fonts.GenerateASCII(font, Line, 0, 0, TEXT_ALIGN_TYPE.TS_LEFT, 0, false, 0);
        int width = text.Width * density;
        var pixels = new uint[width * text.Height * density];
        for (int i = 0; i < pixels.Length; i++)
            pixels[i] = text.Data[i / width / density * text.Width + i % width / density];
        return new Picture(0, 0, width, text.Height * density, pixels);
    }

    /// <summary>The line in ours, letter by letter as the client draws it, or null when the slot is not ours.</summary>
    private static Picture Written(UOFileManager f, bool unicode, byte font, int density, bool border)
    {
        int width = Wide * density, height = Row * density, pen = 0;
        var pixels = new uint[width * height];
        foreach (char c in Line)
        {
            uint colour = !unicode ? 0u : border ? 0xFF3090F0 : 0xFF101010;
            Picture letter = f.Fonts.Letters.Paint(font, c, unicode, border, false, false, colour, density, out int advance);
            if (letter == null && c != ' ')
                return null;
            for (int y = 0; letter != null && y < letter.Height * density; y++)
            for (int x = 0; x < letter.Width * density; x++)
            {
                int toX = (pen + letter.Left) * density + x, toY = letter.Top * density + y;
                if (toX >= 0 && toY >= 0 && toX < width && toY < height)
                    pixels[toY * width + toX] = Over(letter.Pixels[y * letter.Width * density + x], pixels[toY * width + toX]);
            }
            pen += c != ' ' ? advance : unicode ? ClassicLetters.SpaceWidth : f.Fonts.RenderSingleGlyphASCII(font, ' ').AdvanceWidth;
        }
        int used = pen * density;
        return new Picture(0, 0, used, height, Enumerable.Range(0, used * height).Select(i => i % used < width ? pixels[i / used * width + i % used] : 0).ToArray());
    }

    private static uint Over(uint top, uint under)
    {
        uint left = 255 - (top >> 24), sum = 0;
        for (int shift = 0; shift < 32; shift += 8)
            sum |= Math.Min(255, (top >> shift & 255) + (under >> shift & 255) * left / 255) << shift;
        return sum;
    }

    private void Check(bool good, string what)
    {
        if (good)
            return;
        _failed++;
        GD.PrintErr("[letters] FAILED: " + what);
    }

    private static void Draw(List<Picture> rows, string path, int density)
    {
        int wide = Wide * density, row = Row * density;
        using Image sheet = Image.CreateEmpty(wide, rows.Count * row, false, Image.Format.Rgba8);
        for (int i = 0; i < rows.Count; i++)
        {
            Color paper = new(i % 2 == 0 ? "c8bea6" : "b4a88c");
            sheet.FillRect(new Rect2I(0, i * row, wide, row), paper);
            for (int y = 0; y < Math.Min(rows[i].Height, row); y++)
            for (int x = 0; x < Math.Min(rows[i].Width, wide - 4 * density); x++)
            {
                uint p = rows[i].Pixels[y * rows[i].Width + x];
                float left = 1f - (p >> 24) / 255f;
                if (left < 1f)
                    sheet.SetPixel(x + 4 * density, i * row + y, new Color((p & 255) / 255f + paper.R * left, (p >> 8 & 255) / 255f + paper.G * left, (p >> 16 & 255) / 255f + paper.B * left));
            }
        }
        sheet.SavePng(path);
    }
}
