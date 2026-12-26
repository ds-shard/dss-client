// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace GUO.Notatree.Text
{
    /// <summary>The letters of one font file, drawn by Godot at any size and read back.</summary>
    internal sealed class Face
    {
        /// <summary>What the client's Unicode and ASCII slots get from us.</summary>
        public static readonly char[] Letters = Enumerable.Range(33, 94).Concat(Enumerable.Range(161, 95)).Select(c => (char) c)
            .Concat("–—‘’‚“”„†•…‹›€™ŒœŠšŸŽž").ToArray();

        private const int Measured = 200;

        private readonly FontFile _font;
        private readonly float _capital; // the height of E, to a size of 1
        private readonly Dictionary<int, Dictionary<char, Drawing>> _sizes = new();

        public Face(byte[] bytes)
        {
            _font = new FontFile
            {
                Data = bytes, Antialiasing = TextServer.FontAntialiasing.Gray, Hinting = TextServer.Hinting.Light,
                SubpixelPositioning = TextServer.SubpixelPositioning.Disabled, AllowSystemFallback = false,
            };
            _capital = Math.Max(0.2f, -_font.GetGlyphOffset(0, new Vector2I(Measured, 0), Index('E', Measured)).Y / Measured);
        }

        /// <summary>A letter with its capitals so many pixels tall, or null when the font has not got it.</summary>
        public Drawing Draw(char c, float capital)
        {
            int size = Math.Max(1, Mathf.RoundToInt(capital / _capital));
            if (!_sizes.TryGetValue(size, out Dictionary<char, Drawing> drawn))
                _sizes[size] = drawn = DrawAll(size);
            return drawn.GetValueOrDefault(c);
        }

        private int Index(char c, int size) => (int) _font.GetGlyphIndex(size, c, 0);

        /// <summary>All at once: they share a page or two, and reading one back copies it whole.</summary>
        private Dictionary<char, Drawing> DrawAll(int height)
        {
            var size = new Vector2I(height, 0);
            char[] letters = Letters.Where(c => _font.HasChar(c)).ToArray();
            foreach (char c in letters)
                _font.RenderGlyph(0, size, Index(c, height));

            var pages = new (byte[] Cover, int Width)[_font.GetTextureCount(0, size)];
            for (int i = 0; i < pages.Length; i++)
            {
                using Image page = _font.GetTextureImage(0, size, i);
                page.Convert(Image.Format.La8);
                byte[] pixels = page.GetData();
                var cover = new byte[pixels.Length / 2];
                for (int p = 0; p < cover.Length; p++)
                    cover[p] = pixels[p * 2 + 1];
                pages[i] = (cover, page.GetWidth());
            }

            var drawn = new Dictionary<char, Drawing>();
            foreach (char c in letters)
            {
                int glyph = Index(c, height), page = (int) _font.GetGlyphTextureIdx(0, size, glyph);
                var at = (Rect2I) _font.GetGlyphUVRect(0, size, glyph);
                if (page < 0 || at.Size.X <= 0 || at.Size.Y <= 0)
                    continue;
                var cover = new byte[at.Size.X * at.Size.Y];
                for (int y = 0; y < at.Size.Y; y++)
                    Array.Copy(pages[page].Cover, (at.Position.Y + y) * pages[page].Width + at.Position.X, cover, y * at.Size.X, at.Size.X);
                Vector2 offset = _font.GetGlyphOffset(0, size, glyph);
                drawn[c] = new Drawing(Mathf.RoundToInt(offset.X), Mathf.RoundToInt(offset.Y), at.Size.X, at.Size.Y, cover,
                    _font.GetGlyphAdvance(0, height, glyph).X);
            }
            _font.ClearSizeCache(0);
            return drawn;
        }
    }
}
