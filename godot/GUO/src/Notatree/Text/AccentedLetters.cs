// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;

namespace GUO.Notatree.Text
{
    /// <summary>
    /// The accented letters that half of the classic fonts (<c>fonts.mul</c>) leave blank, drawn from
    /// the plain ones: the letter as it is, in its own colours, with the mark over or under it. Those
    /// a font has stay, unless one of them does not stand on the line: the small ones of the font of
    /// the drop-down lists hang below it, and in the two book fonts each capital is in the place of
    /// another. Then all its small letters, or all its capitals, are drawn. Pure: no engine, and no
    /// font data of its own.
    /// </summary>
    internal static class AccentedLetters
    {
        /// <summary>One letter: rows of 16-bit colours, 0 where nothing is drawn.</summary>
        internal readonly record struct Glyph(int Width, int Height, ushort[] Data)
        {
            public bool HasInk => Data != null && Data.Any(pixel => pixel != 0);
        }

        private const string Letters =
            "ÁáÉéÍíÓóÚúÝý ÀàÈèÌìÒòÙù ÂâÊêÎîÔôÛû ÃãÕõÑñ ÄäËëÏïÖöÜüÿ Çç";
        private const string Plain =
            "AaEeIiOoUuYy AaEeIiOoUu AaEeIiOoUu AaOoNn AaEeIiOoUuy Cc";

        // Acute, grave, circumflex, tilde, diaeresis and cedilla, in the order of the words above.
        private static readonly string[][] Thin =
        {
            new[] { ".##", "##." }, new[] { "##.", ".##" }, new[] { ".#.", "#.#" },
            new[] { ".##.#", "#.##." }, new[] { "#.#" }, new[] { ".#.", "..#", "##." },
        };
        private static readonly string[][] Bold =
        {
            new[] { "..###", ".###.", "###.." }, new[] { "###..", ".###.", "..###" }, new[] { "..##..", ".####.", "##..##" },
            new[] { ".###.##", "#######", "##.###." }, new[] { "##.##", "##.##" }, new[] { ".##.", "..##", "###." },
        };
        private const int Cedilla = 5;

        /// <summary>
        /// Fills in the letters <paramref name="font"/> lacks. It gives the letter of a character, and
        /// <paramref name="draw"/> takes the ones made here. The client writes "a" to "z" lower than
        /// any other small letter, by <paramref name="drop"/> rows. Returns how many it made.
        /// </summary>
        public static int Into(int drop, Func<char, Glyph> font, Action<char, Glyph> draw)
        {
            // The heavy fonts are the wide ones; their marks are three rows, the others' two.
            string[][] marks = font('O').Width >= 13 ? Bold : Thin;
            int made = 0;
            bool smallAreRight = Right(small: true), capitalsAreRight = Right(small: false);
            for (int i = 0, mark = 0; i < Letters.Length; i++)
            {
                if (Letters[i] == ' ')
                {
                    mark++;
                    continue;
                }
                Glyph plain = font(Plain[i]);
                bool under = mark == Cedilla, small = char.IsLower(Plain[i]);
                int lower = small ? drop : 0;
                if (!plain.HasInk || font(Letters[i]).HasInk && (small ? smallAreRight : capitalsAreRight))
                    continue;
                // An "i" gives its dot for the mark: what is above the round letters goes.
                int from = Plain[i] == 'i' && font('o').HasInk ? Rows(font('o')).Top : 0;
                Glyph letter = Lowered(plain, from, lower);
                if (!letter.HasInk)
                    continue;
                draw(Letters[i], With(letter, marks[mark], under));
                made++;
            }
            return made;

            bool Right(bool small) => Enumerable.Range(0, Letters.Length)
                .Where(i => Letters[i] != ' ' && char.IsLower(Letters[i]) == small && font(Plain[i]).HasInk && font(Letters[i]).HasInk)
                .All(i => OnTheLine(font(Letters[i]), font(Plain[i]), small ? drop : 0, under: Plain[i] is 'c' or 'C'));
        }

        /// <summary>Whether the font's own letter stands where the plain one does, give or take a row.</summary>
        private static bool OnTheLine(Glyph own, Glyph plain, int lower, bool under)
        {
            (int Top, int Bottom) has = Rows(own), wants = Rows(plain);
            return Math.Abs(under ? has.Top - wants.Top - lower : has.Bottom - wants.Bottom - lower) <= 1;
        }

        /// <summary>A copy of the letter without its rows before <paramref name="from"/>, moved down.</summary>
        private static Glyph Lowered(Glyph plain, int from, int rows)
        {
            ushort[] data = new ushort[plain.Data.Length];
            int first = Math.Min(from * plain.Width, data.Length), to = Math.Min((from + rows) * plain.Width, data.Length);
            Array.Copy(plain.Data, first, data, to, data.Length - to);
            return plain with { Data = data };
        }

        /// <summary>Draws the mark into <paramref name="letter"/>.</summary>
        private static Glyph With(Glyph letter, string[] mark, bool under)
        {
            ushort[] data = letter.Data;
            (int top, int bottom) = Rows(letter);
            (int left, int right) = Columns(letter);
            (ushort ink, ushort edge) = Colours(letter);

            int x0 = left + (right - left + 1 - mark[0].Length) / 2;
            // One empty row between, where there is room; an outline is what parts them otherwise.
            int gap = edge == 0 && !under && top > mark.Length ? 1 : 0;
            int y0 = under ? bottom + 1 : top - gap - mark.Length;

            void Put(int x, int y, ushort colour, bool over)
            {
                if (x >= 0 && x < letter.Width && y >= 0 && y < letter.Height && (over || data[y * letter.Width + x] == 0))
                    data[y * letter.Width + x] = colour;
            }

            List<(int X, int Y)> dots = new();
            for (int y = 0; y < mark.Length; y++)
                for (int x = 0; x < mark[y].Length; x++)
                    if (mark[y][x] == '#')
                        dots.Add((x0 + x, y0 + y));
            foreach ((int x, int y) in dots)
                Put(x, y, ink, over: true);
            if (edge != 0)
                foreach ((int x, int y) in dots)
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                            Put(x + dx, y + dy, edge, over: false);
            return letter;
        }

        private static (int Top, int Bottom) Rows(Glyph glyph)
        {
            int[] rows = Enumerable.Range(0, glyph.Height).Where(y => glyph.Data.AsSpan(y * glyph.Width, glyph.Width).ContainsAnyExcept((ushort) 0)).ToArray();
            return (rows[0], rows[^1]);
        }

        private static (int Left, int Right) Columns(Glyph glyph)
        {
            int[] columns = Enumerable.Range(0, glyph.Data.Length).Where(i => glyph.Data[i] != 0).Select(i => i % glyph.Width).ToArray();
            return (columns.Min(), columns.Max());
        }

        /// <summary>
        /// What the letter is drawn in, and what it is outlined with (0 if it is not): an outlined
        /// letter has one colour wherever it meets the page, and another inside.
        /// </summary>
        private static (ushort Ink, ushort Edge) Colours(Glyph glyph)
        {
            HashSet<ushort> rim = new();
            Dictionary<ushort, int> all = new();
            for (int y = 0; y < glyph.Height; y++)
            {
                for (int x = 0; x < glyph.Width; x++)
                {
                    ushort pixel = At(x, y);
                    if (pixel == 0)
                        continue;
                    all[pixel] = all.GetValueOrDefault(pixel) + 1;
                    if (At(x - 1, y) == 0 || At(x + 1, y) == 0 || At(x, y - 1) == 0 || At(x, y + 1) == 0)
                        rim.Add(pixel);
                }
            }
            ushort edge = rim.Count == 1 && all.Count > 1 ? rim.First() : (ushort) 0;
            return (all.Where(colour => colour.Key != edge).MaxBy(colour => colour.Value).Key, edge);

            ushort At(int x, int y) =>
                x < 0 || y < 0 || x >= glyph.Width || y >= glyph.Height ? (ushort) 0 : glyph.Data[y * glyph.Width + x];
        }
    }
}
