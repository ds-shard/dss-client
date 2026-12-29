// SPDX-License-Identifier: AGPL-3.0-or-later

using GUO.Assets;
using GUO.Configuration;
using GUO.Dss.Ui;
using GUO.Game;
using GUO.Game.GameObjects;

namespace GUO.Dss.Text
{
    /// <summary>
    /// The text over the world (what is said, names, damage) and the lines of the chat. ClassicUO writes
    /// them in the font slots of its windows. Here each has a slot of its own, past those of the client
    /// data, so it can have its own letters and its own size. The player chooses the size of speech and
    /// of the chat. With the letters of the client data, everything stays as the client has it.
    /// </summary>
    internal static class WorldText
    {
        public const byte Chat = 16, Damage = 17, Names = 18, Speech = 19;

        public static readonly byte[] Slots = { Chat, Damage, Names, Speech };

        private const string SpeechKept = "letras.falas", ChatKept = "letras.chat";

        private static FontsLoader Fonts => Client.Game?.UO?.FileManager?.Fonts;

        public static int SpeechSize
        {
            get => TextSize.Known(Remembered.Get(SpeechKept, TextSize.Medium));
            set => Resize(SpeechKept, value, Speech);
        }

        public static int ChatSize
        {
            get => TextSize.Known(Remembered.Get(ChatKept, TextSize.Medium));
            set => Resize(ChatKept, value, Chat);
        }

        /// <summary>How tall the capitals of a slot are, in pixels of the art.</summary>
        public static float Capital(byte font) => font switch
        {
            Speech => TextSize.Speech(SpeechSize),
            Chat => TextSize.Chat(ChatSize),
            Damage => TextSize.Damage,
            _ => TextSize.Names,
        };

        private static bool Ours(byte font) => Fonts?.Letters?.Has(true, font) == true;

        private static void Resize(string kept, int size, byte font)
        {
            Remembered.Set(kept, TextSize.Known(size));
            if (Ours(font))
                Fonts.Letters.WriteWorld(font);
        }

        /// <summary>Speech in its own slot, unless it is in runes.</summary>
        public static void Say(ref byte font, ref bool unicode) => Move(Speech, ref font, ref unicode);

        /// <summary>A line of the chat in its own slot, unless it is in runes.</summary>
        public static void Tell(ref byte font, ref bool unicode) => Move(Chat, ref font, ref unicode);

        private static void Move(byte to, ref byte font, ref bool unicode)
        {
            // Who has one font for all messages in the classic options keeps it.
            if (ProfileManager.CurrentProfile?.OverrideAllFonts != true && Ours(to) && Fonts.Letters.Has(unicode, font))
                (font, unicode) = (to, true);
        }

        /// <summary>The slot of name plates, or the client's own choice.</summary>
        public static byte NameFont => Ours(Names) ? Names : (byte) 0xFF;

        /// <summary>The number that rises from a hit.</summary>
        public static RenderedText Hit(string number, ushort hue)
            => Ours(Damage) ? RenderedText.Create(number, hue, Damage, true, FontStyle.BlackBorder) : RenderedText.Create(number, hue, 3, false);
    }
}
