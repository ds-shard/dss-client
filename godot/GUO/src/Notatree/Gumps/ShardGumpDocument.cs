// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.IO;
using GUO.UI.Authoring;

namespace GUO.Notatree.Gumps
{
    /// <summary>
    /// Turns a gump the shard sent (<c>0xB0</c> or <c>0xDD</c>: a classic layout and its text
    /// table) into a <see cref="GumpDocument"/> that <see cref="AuthoredGumpView"/> draws with
    /// Godot Control nodes and the client's own gump art. Pure: no engine, no game state, so
    /// <c>tools/notatree_tests</c> checks it.
    /// </summary>
    /// <remarks>
    /// A gump is taken only when every command has a native equivalent. Anything GUO's codec
    /// keeps raw (a hued <c>gumppic</c>, <c>tooltip</c>, <c>xmfhtmlgump</c>, item art, ...) sends
    /// the whole gump back to the classic renderer, so no server gump ever loses a piece.
    /// </remarks>
    internal static class ShardGumpDocument
    {
        /// <summary>The size UoTheme draws the client's unicode font 1 at, in art pixels.</summary>
        public const int FontSize = 16;

        /// <summary>
        /// The document for a server gump, or null when the classic renderer should draw it.
        /// <paramref name="textColor"/> maps a classic text hue, as the layout gives it, to an
        /// <c>RRGGBB</c> colour; the classic label draws hue + 1, and so must the caller.
        /// </summary>
        public static GumpDocument FromServer(uint gumpId, string layout, string[] lines, Func<int, string> textColor)
        {
            if (string.IsNullOrWhiteSpace(layout))
                return null;

            GumpDocument doc;
            try
            {
                doc = ClassicGumpCodec.Import(layout, lines ?? Array.Empty<string>());
            }
            catch (Exception ex) when (ex is InvalidDataException or FormatException or OverflowException or ArgumentException)
            {
                return null;
            }

            if (!Supported(doc))
                return null;

            // A classic gump has no title; the window shows none rather than an id.
            doc.Name = "";
            doc.Modern = false;
            foreach (GumpElement e in doc.Elements)
            {
                if (e.Kind is GumpElementKind.Label or GumpElementKind.Html or GumpElementKind.TextEntry)
                {
                    e.FontSize = FontSize;
                    if (e.Kind != GumpElementKind.Html)
                        e.Color = textColor?.Invoke(e.Hue) ?? e.Color;
                }
            }
            // The codec starts from the editor's 640 x 480 canvas; a shard gump is as big as its pieces.
            int width = 16, height = 16;
            foreach (GumpElement e in doc.Elements)
            {
                width = Math.Max(width, e.X + e.Width);
                height = Math.Max(height, e.Y + e.Height);
            }
            doc.Width = Math.Min(width, 8192);
            doc.Height = Math.Min(height, 8192);
            doc.Validate();
            return doc;
        }

        /// <summary>Whether every command of the imported gump has a native control.</summary>
        public static bool Supported(GumpDocument doc)
        {
            if (doc == null || doc.Elements.Count == 0)
                return false;

            foreach (GumpElement e in doc.Elements)
            {
                if (e.Kind == GumpElementKind.Raw)
                    return false;
                // Art buttons and switches need their art; the view only falls back to text buttons.
                if (e.Kind is GumpElementKind.Button && e.Graphic <= 0)
                    return false;
            }
            return true;
        }

        /// <summary>The reply id that tells the shard a gump was closed without a choice.</summary>
        public const int CloseReply = 0;

        /// <summary>Text hue of a classic label: the layout's hue plus one (ClassicUO's <c>Label</c>).</summary>
        public static ushort LabelHue(int layoutHue) => (ushort) Math.Clamp(layoutHue + 1, 0, ushort.MaxValue);

        /// <summary>An <c>0x00BBGGRR</c> hue colour (HuesLoader's 32-bit form) as <c>RRGGBB</c>.</summary>
        public static string Hex(uint bgr) =>
            $"{bgr & 0xFF:x2}{(bgr >> 8) & 0xFF:x2}{(bgr >> 16) & 0xFF:x2}";

        /// <summary>Every text element of the document, for callers that style them after the build.</summary>
        public static IEnumerable<GumpElement> TextElements(GumpDocument doc)
        {
            foreach (GumpElement e in doc.Elements)
                if (e.Kind is GumpElementKind.Label or GumpElementKind.TextEntry)
                    yield return e;
        }
    }
}
