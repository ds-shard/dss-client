// SPDX-License-Identifier: AGPL-3.0-or-later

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
}
