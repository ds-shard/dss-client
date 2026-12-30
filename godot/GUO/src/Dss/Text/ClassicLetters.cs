// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using GUO.Assets;
using GUO.Renderer;

namespace GUO.Dss.Text
{
    /// <summary>
    /// ClassicUO's own text (speech, the journal, classic gumps, tooltips) in our fonts. It lays text
    /// out from the font slots of the client data and draws it a letter at a time from an atlas. Our
    /// letters go into both: into the slots as their sizes, with capitals and baseline where the
    /// client's were, and into the atlas as smooth pictures at the resolution of the screen.
    /// </summary>
    /// <remarks>The slots that hold runes (ASCII 8, Unicode 7 to 12) keep them.</remarks>
    internal sealed class ClassicLetters
    {
        /// <param name="Writes">The font, or null for that of running text.</param>
        /// <param name="Capital">How tall its capitals are, in pixels of the art, or 0 for as tall as they were.</param>
        /// <param name="Raised">How far above the client's own baseline it stands, where a window would cut its tails.</param>
        /// <param name="Line">For a slot of ours, how tall every line of it is, or 0 for one of the client's.</param>
        private readonly record struct Slot(bool Unicode, byte Font, GameFont Writes = null, float Capital = 0f, int Raised = 0, bool Slanted = false, bool Rimmed = false, int Line = 0);

        private static readonly Slot[] Slots =
        {
            new(true, 0), new(true, 1, Capital: 9.4f, Raised: 1), new(true, 2, Capital: 9), new(true, 3), new(true, 4, GameFont.Title), new(true, 5), new(true, 6),
            new(false, 0, Rimmed: true), new(false, 1), new(false, 2), new(false, 3, Rimmed: true), new(false, 4, GameFont.Title, Capital: 13),
            new(false, 5, Slanted: true), new(false, 6, GameFont.Title, Raised: 2), new(false, 7, GameFont.Title), new(false, 9),
        };

        /// <summary>A slot of ours at a size: over its capitals there is room for their accents, and under a line for the tails.</summary>
        private static Slot World(byte font)
        {
            float capital = WorldText.Capital(font);
            return new Slot(true, font, font == WorldText.Speech || font == WorldText.Names ? GameFont.Speech : font == WorldText.Damage ? GameFont.Bold : GameFont.Text,
                capital, Line: (int) MathF.Ceiling(capital * 1.95f));
        }

        /// <summary>The width of a space in Unicode text: the client's 8 pixels are for its own wide letters.</summary>
        public const sbyte SpaceWidth = 4;

        private const uint White = 0xFFFFFF, Black = 0x010101;
        private const int Inked = 110, MostDense = 4;

        /// <summary>How many pixels of the screen one of the client's interface is, a side.</summary>
        public static int Density { get; private set; } = 1;

        /// <summary>The way one slot is written.</summary>
        private sealed record Hand(Face Plain, Face Bold, float Capital, int Baseline, Slot Slot, FontsLoader.CapitalLetter Was);

        private readonly FontsLoader _fonts;
        private readonly Dictionary<(bool Unicode, byte Font), Hand> _hands = new();
        private readonly Dictionary<(bool Unicode, byte Font, char Letter), Array> _written = new();
        private readonly Dictionary<GameFont, Face> _faces = new();
        private readonly Face _own;

        private Face Of(GameFont font) => _faces.TryGetValue(font, out Face face) ? face : _faces[font] = new Face(font.Bytes);

        public ClassicLetters(FontsLoader fonts)
        {
            _fonts = fonts;
            Face own = _own = PlayerFont.Own is { } bytes ? new Face(bytes) : null;

            foreach (Slot slot in Slots)
            {
                if (fonts.Capital(slot.Unicode, slot.Font) is not { } was)
                    continue;
                int before = was.Baseline - was.Top;
                float capital = slot.Capital > 0f ? slot.Capital : before;
                Face plain = slot.Writes != null ? Of(slot.Writes) : own ?? Of(GameFont.Text);
                Face bold = slot.Writes != null || own != null ? plain : Of(GameFont.Bold);
                // Of another height, they keep the middle of the line.
                var hand = new Hand(plain, bold, capital, was.Baseline + (int) ((capital - before + 1f) / 2f) - slot.Raised, slot, was);
                _hands[(slot.Unicode, slot.Font)] = hand;
                if (!slot.Unicode) // where a space is a letter like the others, as wide as the client's were
                {
                    int space = Math.Max(3, (int) MathF.Round(capital * 0.42f));
                    fonts.ApplyContentGlyph(slot.Font, ' ', new FontCharacterData((byte) space, (byte) was.Height, new ushort[space * was.Height]));
                }
                foreach (char c in Face.Letters)
                {
                    if ((slot.Unicode || c < 256) && plain.Draw(c, capital) is { } letter)
                        _written[(slot.Unicode, slot.Font, c)] = Write(hand, c, letter);
                }
            }
            foreach (byte font in WorldText.Slots)
            {
                if (fonts.UnicodeFontExists(font))
                    WriteWorld(font);
            }
        }

        /// <summary>Whether a slot is in our letters, and not in runes.</summary>
        public bool Has(bool unicode, byte font) => _hands.ContainsKey((unicode, font));

        /// <summary>Writes a slot of ours anew, at the size the player has asked for by now.</summary>
        public void WriteWorld(byte font)
        {
            Slot slot = World(font);
            Face plain = _own ?? Of(slot.Writes), bold = _own ?? (slot.Writes == GameFont.Text ? Of(GameFont.Bold) : plain);
            var hand = new Hand(plain, bold, slot.Capital, (int) MathF.Ceiling(slot.Capital * 1.4f), slot, default);
            _hands[(true, font)] = hand;
            foreach (char c in Face.Letters)
            {
                if (plain.Draw(c, slot.Capital) is { } letter)
                    _written[(true, font, c)] = Write(hand, c, letter);
            }
            if (_atlasDensity != 0)
                _atlasDensity = Stale;
        }

        /// <summary>
        /// The density for a scale of the interface. A broken scale is drawn finer and shrunk. A second
        /// screen has a target of its own, which is as coarse as the art.
        /// </summary>
        public static int SetScale(float scale)
            => Density = PlayerFont.Classic || Platform.Android.DualScreen.Active ? 1 : Math.Clamp((int) MathF.Ceiling(scale), 1, MostDense);

        /// <summary>
        /// The atlas, begun again when the density is another. The old one is left to the collector: what
        /// was drawn from it in the last frame may still be on the screen.
        /// </summary>
        public static FontGlyphAtlas AtDensity(ref FontGlyphAtlas atlas, FontsLoader fonts)
        {
            if (atlas != null && fonts.Letters is { } letters && letters._atlasDensity != Density)
            {
                if (letters._atlasDensity != 0)
                    atlas = new FontGlyphAtlas(fonts);
                letters._atlasDensity = Density;
            }
            return atlas;
        }

        private const int Stale = -1;
        private int _atlasDensity;

        /// <summary>The colour the client's shader would give a whole letter it is told to hue.</summary>
        public static uint Hued(FontsLoader fonts, bool unicode, ushort hue)
            => unicode ? fonts.Hues.GetPolygoneColor(31, hue) | 0xFF000000 : hue;

        /// <summary>Puts a letter of ours in the atlas. False for the client's own, and for one a content pack replaced.</summary>
        /// <param name="colour">Of Unicode text, or 0 for white; the hue of ASCII text.</param>
        public bool Paint(TextureAtlas atlas, byte font, char c, bool unicode, bool border, bool bold, bool italic, uint colour, out GlyphAtlasEntry entry)
        {
            entry = default;
            if (Paint(font, c, unicode, border, bold, italic, colour, Density, out int advance) is not { } picture)
                return false;
            entry = new GlyphAtlasEntry
            {
                Texture = atlas.AddSprite(picture.Pixels, picture.Width * Density, picture.Height * Density, out Compat.Rectangle at),
                UV = at,
                BearingX = picture.Left,
                BearingY = picture.Top,
                AdvanceWidth = advance,
                GlyphWidth = picture.Width,
                GlyphHeight = picture.Height,
            };
            return true;
        }

        /// <summary>The picture of a letter, or null when the letter in its slot is not ours.</summary>
        internal Picture Paint(byte font, char c, bool unicode, bool border, bool bold, bool italic, uint colour, int density, out int advance)
        {
            advance = 0;
            if (!_written.TryGetValue((unicode, font, c), out Array written) || !ReferenceEquals(written, _fonts.Data(unicode, font, c)))
                return null;

            Hand hand = _hands[(unicode, font)];
            Drawing letter = (bold ? hand.Bold : hand.Plain).Draw(c, hand.Capital * density);
            if (letter == null)
                return null;
            if (italic || hand.Slot.Slanted)
                letter = letter.Slanted();

            advance = Advance(hand.Plain.Draw(c, hand.Capital));
            uint ink = unicode ? colour == 0 ? White : colour : _fonts.Colour(font, hand.Was.Ink, (ushort) colour);
            uint outline = unicode ? Black : _fonts.Colour(font, hand.Was.Edge, (ushort) colour);
            // The client outlines an ASCII slot by its own drawing, and only that.
            float rim = (unicode ? border : hand.Slot.Rimmed) ? density * 0.5f + 0.9f : 0f;
            int pen = (int) MathF.Round((advance * density - letter.Advance) / 2f);
            advance += unicode && bold ? 1 : 0; // as the client lays it out
            return letter.Paint(density, pen, hand.Baseline * density, ink, outline, rim);
        }

        private static int Advance(Drawing letter) => Math.Max(2, (int) MathF.Round(letter.Advance));

        /// <summary>Puts a letter in its slot, for the client to measure text by.</summary>
        private Array Write(Hand hand, char c, Drawing letter)
        {
            int advance = Advance(letter);
            // The client draws some ASCII letters further down their line than others.
            int down = hand.Slot.Unicode ? 0 : _fonts.AsciiOffset(hand.Slot.Font, c);
            int top = hand.Slot.Unicode ? Math.Max(0, hand.Baseline + letter.Top) : down;
            int bottom = hand.Slot.Unicode ? Math.Max(Math.Max(top + 1, hand.Slot.Line), hand.Baseline + letter.Top + letter.Height) : hand.Was.Height;
            bool Ink(int x, int y) => letter[x - Math.Max(0, letter.Left), y + top - hand.Baseline - letter.Top] >= Inked;

            if (hand.Slot.Unicode)
            {
                // It leaves an empty column before each letter, which its width here goes without.
                int width = advance - 1, height = bottom - top, stride = (width + 7) / 8;
                var bits = new byte[stride * height];
                for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    if (Ink(x, y))
                        bits[y * stride + x / 8] |= (byte) (0x80 >> (x % 8));
                }
                _fonts.ApplyContentGlyph(hand.Slot.Font, c, new FontCharacterDataUnicode((sbyte) width, (sbyte) height, 0, (sbyte) top, bits));
                return bits;
            }

            var colours = new ushort[advance * (bottom - top)];
            for (int i = 0; i < colours.Length; i++)
                colours[i] = Ink(i % advance, i / advance) ? hand.Was.Ink : (ushort) 0;
            _fonts.ApplyContentGlyph(hand.Slot.Font, c, new FontCharacterData((byte) advance, (byte) (bottom - top), colours));
            return colours;
        }
    }
}
