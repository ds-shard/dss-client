// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text.RegularExpressions;
using GUO.UI.Authoring;

namespace GUO.Notatree.Gumps
{
    /// <summary>What a shard gump needs from the player's own client data.</summary>
    internal sealed class GumpArt
    {
        /// <summary>The colour of a text hue, as the layout gives it, as <c>RRGGBB</c>.</summary>
        public Func<int, string> TextColor { get; init; }

        /// <summary>The text of a cliloc number, or null when the client has none.</summary>
        public Func<int, string> Cliloc { get; init; }

        /// <summary>The size of a gump picture; no width when the client has none.</summary>
        public Func<int, (int Width, int Height)> Size { get; init; }
    }

    /// <summary>
    /// A gump the shard sent (<c>0xB0</c> or <c>0xDD</c>: a classic layout and its text table), read
    /// into a <see cref="GumpDocument"/> that <see cref="AuthoredGumpView"/> draws with Godot
    /// Control nodes, and into what a document has no field for. Pure: no engine, no game state, so
    /// <c>tools/notatree_tests</c> checks it.
    /// </summary>
    /// <remarks>
    /// A gump is taken only when every command has a native equivalent. Anything else (a hued
    /// <c>gumppic</c>, <c>tooltip</c>, item art, ...) sends the whole gump back to the classic
    /// renderer, so no server gump ever loses a piece.
    /// </remarks>
    internal sealed class ShardGump
    {
        /// <summary>The size UoTheme draws the client's unicode font 1 at, in art pixels.</summary>
        public const int FontSize = 16;

        /// <summary>The reply id that tells the shard a gump was closed without a choice.</summary>
        public const int CloseReply = 0;

        /// <summary>The parchment behind an <c>htmlgump</c> with a background (<c>HtmlControl</c>).</summary>
        private const int HtmlBackground = 0x2486;

        private const string Black = "010101", White = "ffffff";

        public GumpDocument Document { get; private init; }

        /// <summary>The text elements in the middle of their box.</summary>
        public HashSet<string> Centred { get; } = new();

        /// <summary>The elements a <c>checkertrans</c> lets the world show through.</summary>
        public HashSet<string> Faded { get; } = new();

        /// <summary>The <c>checkertrans</c> elements: a half-black pane.</summary>
        public HashSet<string> Shades { get; } = new();

        /// <summary>The HTML elements the player can scroll.</summary>
        public HashSet<string> Scrolled { get; } = new();

        /// <summary>False when the shard said <c>noclose</c>: only a button closes it.</summary>
        public bool CanClose { get; private set; } = true;

        /// <summary>False when the shard said <c>nomove</c>.</summary>
        public bool CanMove { get; private set; } = true;

        /// <summary>The gump, or null when the classic renderer should draw it, with the reason.</summary>
        public static ShardGump Read(string layout, string[] lines, GumpArt art, out string classic)
        {
            // A compressed gump's layout ends in a NUL, as a C string does.
            layout = layout?.TrimEnd('\0');
            classic = "an empty layout";
            if (string.IsNullOrWhiteSpace(layout))
                return null;

            try
            {
                GumpDocument doc = ClassicGumpCodec.Import(layout, lines ?? Array.Empty<string>());
                // A classic gump has no title; its window shows none rather than a stand-in.
                doc.Name = "";
                doc.Modern = false;
                var gump = new ShardGump { Document = doc };
                classic = gump.Resolve(art);
                if (classic != null)
                    return null;
                doc.Validate();
                return gump;
            }
            catch (Exception ex) when (ex is InvalidDataException or FormatException or OverflowException or ArgumentException)
            {
                classic = ex.Message;
                return null;
            }
        }

        /// <summary>Gives every element its size, text and colour. Returns what has no native control, or null.</summary>
        private string Resolve(GumpArt art)
        {
            var elements = new List<GumpElement>();
            foreach (GumpElement e in Document.Elements)
            {
                switch (e.Kind)
                {
                    case GumpElementKind.Raw:
                        if (!ResolveRaw(e, art, elements))
                            return e.Raw;
                        break;
                    case GumpElementKind.Html:
                        string[] flags = Words(e.Raw);
                        AddHtml(e, e.Text, color: 0, flags[6], flags[7], elements);
                        break;
                    case GumpElementKind.Label:
                    case GumpElementKind.TextEntry:
                        e.FontSize = FontSize;
                        e.Color = art.TextColor(e.Hue);
                        if (e.Kind == GumpElementKind.Label && !IsCropped(e))
                            (e.Width, e.Height) = (Math.Max(1, e.Text.Length * 8), FontSize + 4);
                        elements.Add(e);
                        break;
                    case GumpElementKind.Button:
                    case GumpElementKind.CheckBox:
                    case GumpElementKind.Radio:
                    case GumpElementKind.Image:
                        // The layout gives these no size: they are as big as their picture.
                        (e.Width, e.Height) = art.Size(e.Graphic);
                        if (e.Width <= 0 || e.Height <= 0)
                            return $"no picture {e.Graphic}";
                        elements.Add(e);
                        break;
                    default:
                        elements.Add(e);
                        break;
                }
            }

            if (elements.Count == 0)
                return "nothing to draw";
            Document.Elements = elements;

            // The codec starts from the editor's 640 x 480 canvas; a gump is as big as its pieces.
            // An uncropped line only estimates its width, so it does not widen a gump with a frame.
            int width = 16, height = 16, lineWidth = 16;
            foreach (GumpElement e in elements)
            {
                bool estimated = e.Kind == GumpElementKind.Label && !IsCropped(e);
                if (estimated)
                    lineWidth = Math.Max(lineWidth, e.X + e.Width);
                else
                    width = Math.Max(width, e.X + e.Width);
                height = Math.Max(height, e.Y + e.Height);
            }
            Document.Width = Math.Min(width > 16 ? width : lineWidth, 8192);
            Document.Height = Math.Min(height, 8192);
            return null;
        }

        /// <summary>The commands GUO's codec keeps as they are. False for one with no native control.</summary>
        private bool ResolveRaw(GumpElement e, GumpArt art, List<GumpElement> elements)
        {
            string[] p = Words(e.Raw);
            switch (p[0].ToLowerInvariant())
            {
                case "noclose":
                    CanClose = false;
                    return true;
                case "nomove":
                    CanMove = false;
                    return true;
                case "xmfhtmlgump" when p.Length == 8:
                case "xmfhtmlgumpcolor" when p.Length == 9:
                    string text = art.Cliloc(int.Parse(p[5].TrimStart('#')));
                    if (text == null)
                        return false;
                    Place(e, p);
                    AddHtml(e, text, p.Length == 9 ? int.Parse(p[8]) : 0, p[6], p[7], elements);
                    return true;
                case "checkertrans" when p.Length == 5:
                    Place(e, p);
                    e.Kind = GumpElementKind.Panel;
                    foreach (GumpElement under in elements)
                        if ((under.Page == 0 || under.Page == e.Page) && Overlap(under, e))
                            Faded.Add(under.Id);
                    Shades.Add(e.Id);
                    elements.Add(e);
                    return true;
                default:
                    return false;
            }
        }

        private static void Place(GumpElement e, string[] p)
        {
            (e.X, e.Y) = (int.Parse(p[1]), int.Parse(p[2]));
            (e.Width, e.Height) = (int.Parse(p[3]), int.Parse(p[4]));
        }

        /// <summary>
        /// A block of HTML as ClassicUO's <c>HtmlControl</c> shows it: black, unless it has a colour,
        /// or has a scroll bar and no parchment, which makes it white.
        /// </summary>
        private void AddHtml(GumpElement e, string html, int color, string background, string scrollbar, List<GumpElement> elements)
        {
            bool parchment = background == "1", scrolled = scrollbar != "0";
            (string text, string marked, bool centred) = ReadHtml(html);
            e.Kind = GumpElementKind.Html;
            e.FontSize = FontSize;
            e.Color = marked ?? (color > 0 ? FromColor16(color) : scrolled && !parchment ? White : Black);
            // The view reads tags and entities once more, so what is left of them is text.
            e.Text = WebUtility.HtmlEncode(text);
            if (centred)
                Centred.Add(e.Id);
            if (scrolled)
                Scrolled.Add(e.Id);
            if (parchment)
            {
                elements.Add(new GumpElement
                {
                    Name = "background", Kind = GumpElementKind.Panel, Graphic = HtmlBackground, Page = e.Page,
                    X = e.X, Y = e.Y, Width = Math.Max(1, e.Width - (scrolled ? 16 : 0)), Height = e.Height,
                });
                (e.X, e.Y) = (e.X + 4, e.Y + 4);
                (e.Width, e.Height) = (Math.Max(1, e.Width - 8), Math.Max(1, e.Height - 8));
            }
            elements.Add(e);
        }

        /// <summary>The text of a classic HTML block, the colour its <c>BASEFONT</c> gives, and whether it is centred.</summary>
        public static (string Text, string Color, bool Centred) ReadHtml(string html)
        {
            const RegexOptions Any = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
            Match color = Regex.Match(html, "<basefont[^>]*color\\s*=\\s*[\"']?#([0-9a-f]{6})", Any);
            bool centred = Regex.IsMatch(html, "<center>|<div[^>]*align\\s*=\\s*[\"']?center", Any);
            string text = Regex.Replace(html, "<br\\s*/?>|<p>", "\n", Any);
            text = WebUtility.HtmlDecode(Regex.Replace(text, "<[^>]*>", ""));
            return (text, color.Success ? color.Groups[1].Value.ToLowerInvariant() : null, centred);
        }

        /// <summary>A 15-bit colour of a layout (five bits each of red, green and blue) as <c>RRGGBB</c>.</summary>
        public static string FromColor16(int color)
        {
            int Part(int shift) => ((color >> shift) & 0x1F) * 255 / 31;
            return $"{Part(10):x2}{Part(5):x2}{Part(0):x2}";
        }

        /// <summary>Text hue of a classic label: the layout's hue plus one (ClassicUO's <c>Label</c>).</summary>
        public static ushort LabelHue(int layoutHue) => (ushort) Math.Clamp(layoutHue + 1, 0, ushort.MaxValue);

        /// <summary>An <c>0x00BBGGRR</c> hue colour (HuesLoader's 32-bit form) as <c>RRGGBB</c>.</summary>
        public static string Hex(uint bgr) =>
            $"{bgr & 0xFF:x2}{(bgr >> 8) & 0xFF:x2}{(bgr >> 16) & 0xFF:x2}";

        /// <summary>Whether a label has a box of its own (<c>croppedtext</c>), or runs as long as its text.</summary>
        public static bool IsCropped(GumpElement label) =>
            label.Raw.StartsWith("croppedtext", StringComparison.OrdinalIgnoreCase);

        private static bool Overlap(GumpElement a, GumpElement b) =>
            a.X < b.X + b.Width && b.X < a.X + a.Width && a.Y < b.Y + b.Height && b.Y < a.Y + a.Height;

        private static string[] Words(string raw) =>
            raw.Split((char[]) null, StringSplitOptions.RemoveEmptyEntries);
    }
}
