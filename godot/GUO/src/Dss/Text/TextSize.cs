// SPDX-License-Identifier: AGPL-3.0-or-later

using System;

namespace GUO.Dss.Text
{
    /// <summary>
    /// The sizes of text over the world and in the chat, as the height of a capital in pixels of the art.
    /// Pure, so <c>tools/dss_tests</c> checks it.
    /// </summary>
    internal static class TextSize
    {
        public const int Small = 0, Medium = 1, Large = 2;

        public const float Names = 9.3f, Damage = 12f;

        public static readonly string[] Called = { "Pequeno", "Médio", "Grande" };

        public static int Known(int size) => Math.Clamp(size, Small, Large);

        public static float Speech(int size) => Known(size) switch { Small => 9.3f, Large => 13.3f, _ => 10.6f };

        public static float Chat(int size) => Known(size) switch { Small => 9f, Large => 12.2f, _ => 10.3f };

        /// <summary>The chat as the journal's page writes it, in the size of a font.</summary>
        public static int Page(int size) => Known(size) switch { Small => 14, Large => 19, _ => 16 };
    }
}
