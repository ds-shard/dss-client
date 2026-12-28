// SPDX-License-Identifier: AGPL-3.0-or-later

using System;

namespace GUO.Dss.Ui.Kit
{
    /// <summary>
    /// An item as a page shows it: which it is, what it looks like, how many there are and what it is
    /// called. Pure: no engine, so a page's model can hold it and <c>tools/dss_tests</c> can check that.
    /// </summary>
    internal readonly record struct ItemLook(uint Serial, ushort Graphic, ushort Hue = 0, bool Partial = false, int Amount = 1, string Name = "");

    /// <summary>What a line of a list says (<c>ListRow</c>).</summary>
    /// <param name="Name">What the line is about. It is cut at a word when it does not fit.</param>
    /// <param name="Said">What stands at its end: a number, a time, a key.</param>
    /// <param name="Below">A second line in smaller letters, or nothing for a line that has none.</param>
    /// <param name="Far">How far something has come, from 0 to 1, as a bar before the end; null for no bar.</param>
    internal readonly record struct RowText(string Name, string Said = "", string Below = "", float? Far = null);

    /// <summary>A place on the screen or on a page, from corner to corner.</summary>
    internal readonly record struct Box(float Left, float Top, float Right, float Bottom)
    {
        public static Box Of(float x, float y, float width, float height) => new(x, y, x + width, y + height);

        public float Width => Right - Left;

        public float Height => Bottom - Top;

        public float MiddleX => (Left + Right) / 2f;

        public float MiddleY => (Top + Bottom) / 2f;

        /// <summary>What two places have in common; its width or height is below zero when they do not meet.</summary>
        public Box Common(Box other) => new(MathF.Max(Left, other.Left), MathF.Max(Top, other.Top), MathF.Min(Right, other.Right), MathF.Min(Bottom, other.Bottom));

        public override string ToString() => $"{Width:0}x{Height:0} at {Left:0},{Top:0}";
    }
}
