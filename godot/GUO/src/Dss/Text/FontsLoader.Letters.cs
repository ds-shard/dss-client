// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using GUO.Dss.Text;

namespace GUO.Assets
{
    /// <summary>What <see cref="ClassicLetters"/> needs of the client's fonts: how the letters it replaces stand in their slots.</summary>
    public sealed partial class FontsLoader
    {
        /// <summary>The rows of a capital, first and one past the last, the height of its box, and its colours.</summary>
        internal readonly record struct CapitalLetter(int Top, int Baseline, int Height, ushort Ink, ushort Edge);

        /// <summary>
        /// Set by the running client before it loads: its text is written in our letters. The editor
        /// and the probes, which look at the client data itself, leave it off.
        /// </summary>
        internal bool OwnLetters { get; set; }

        /// <summary>Our letters, or null when the text is in the client's own.</summary>
        internal ClassicLetters Letters { get; private set; }

        internal HuesLoader Hues => FileManager.Hues;

        private sbyte UNICODE_SPACE_WIDTH => Letters != null ? ClassicLetters.SpaceWidth : (sbyte) 8;

        private void WriteOwnLetters()
        {
            if (!OwnLetters || PlayerFont.Classic)
                return;
            // What they lack, such as Greek, still comes from the client's first font.
            foreach (byte font in WorldText.Slots)
                _unicodeFontAddress[font] = _unicodeFontAddress[0]; // and with no such file, the slots stay empty
            Letters = new ClassicLetters(this);
        }

        /// <summary>The E of a slot, which stands on the line and has no tail, or null when the slot is empty.</summary>
        internal CapitalLetter? Capital(bool unicode, byte font)
        {
            if (unicode)
            {
                SingleGlyphInfo e = UnicodeFontExists(font) ? RenderSingleGlyphUnicode(font, 'E', false, false) : SingleGlyphInfo.Empty;
                return e.Data == null ? null : Standing(e.Data.Select(c => c != 0).ToArray(), e.Width, e.BearingY, 0, 0, 0);
            }
            if (font >= FontCount || _fontDataASCII[font, 'E' - NOPRINT_CHARS] is not { Data: { } data } box || data.All(c => c == 0))
                return null;

            // Its ink is its most common colour, but for an outline, near black, that has more pixels.
            ushort[] colours = data.Where(c => c != 0).GroupBy(c => c).OrderByDescending(g => g.Count()).Select(g => g.Key).Take(2).ToArray();
            ushort ink = colours[0], edge = colours[^1];
            if (NearBlack(ink))
                (ink, edge) = (edge, ink);
            return Standing(data.Select(c => c == ink).ToArray(), box.Width, 0, box.Height, ink, edge);
        }

        private static CapitalLetter Standing(bool[] inked, int width, int from, int height, ushort ink, ushort edge)
            => new(from + Array.IndexOf(inked, true) / width, from + Array.LastIndexOf(inked, true) / width + 1, height, ink, edge);

        private static bool NearBlack(ushort colour) => (colour >> 10 & 31) + (colour >> 5 & 31) + (colour & 31) < 12;

        /// <summary>The pixels of a letter as they are now, to tell whether they are still the ones we wrote.</summary>
        internal Array Data(bool unicode, byte font, char c)
            => unicode ? _fontDataUNICODE[font, c].Data : _fontDataASCII[font, c - NOPRINT_CHARS].Data;

        /// <summary>How far down its line the client draws a letter of an ASCII slot.</summary>
        internal int AsciiOffset(byte font, char c) => GetFontOffsetY(font, (byte) c);

        /// <summary>A colour of an ASCII slot under a hue, as the client works it out.</summary>
        internal uint Colour(byte font, ushort colour, ushort hue)
            => font != 5 && font != 8 && !UnusePartialHue ? FileManager.Hues.GetPartialHueColor(colour, hue) : FileManager.Hues.GetColor(colour, hue);
    }
}
