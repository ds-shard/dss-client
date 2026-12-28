// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using Godot;
using GUO.Dss.ShardUi;

namespace GUO.Dss.Ui.Kit
{
    /// <summary>
    /// How a control that draws itself writes its words. In the game it is <c>DrawString</c>. On the made-up
    /// screen of <c>tools/dss_ui</c> it also keeps what was written and the room there was, for
    /// <see cref="LayoutCheck"/>: nobody else can tell that such words are cut.
    /// </summary>
    internal static class Lettering
    {
        private static readonly Dictionary<Control, List<Written>> Drawn = new();

        /// <summary>Writes a line. With no width it has the room up to the control's right edge.</summary>
        public static void Write(this Control on, Font font, Vector2 at, string text, HorizontalAlignment how, float width, int size, Color ink)
        {
            on.DrawString(font, at, text, how, width, size, ink);
            if (ShardPane.Staged != null && !string.IsNullOrEmpty(text))
                Keep(on, new Written(text, font.GetStringSize(text, HorizontalAlignment.Left, -1, size).X, width >= 0 ? width : on.Size.X - at.X));
        }

        /// <summary>Writes a text that goes on in the next line, which has the room down to the control's foot.</summary>
        public static void WriteLines(this Control on, Font font, Vector2 at, string text, float width, int size, Color ink, TextServer.LineBreakFlag breaks)
        {
            font.DrawMultilineString(on.GetCanvasItem(), at, text, HorizontalAlignment.Left, width, size, -1, ink, breaks);
            if (ShardPane.Staged != null && !string.IsNullOrEmpty(text))
                Keep(on, new Written(text, font.GetMultilineStringSize(text, HorizontalAlignment.Left, width, size, -1, breaks).Y, on.Size.Y - (at.Y - font.GetAscent(size))));
        }

        /// <summary>What a control wrote when it was last drawn.</summary>
        public static IReadOnlyList<Written> Of(Control on) => Drawn.TryGetValue(on, out List<Written> kept) ? kept : Array.Empty<Written>();

        /// <summary>The page is gone, and its controls with it.</summary>
        public static void Forget() => Drawn.Clear();

        private static void Keep(Control on, Written words)
        {
            if (!Drawn.TryGetValue(on, out List<Written> kept))
            {
                Drawn[on] = kept = new List<Written>();
                on.Draw += kept.Clear; // Godot says so before it asks the control to draw itself again
            }
            kept.Add(words);
        }
    }
}
