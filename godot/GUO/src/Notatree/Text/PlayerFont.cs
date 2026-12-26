// SPDX-License-Identifier: AGPL-3.0-or-later

using System.IO;
using Godot;
using GUO.Utility.Logging;

namespace GUO.Notatree.Text
{
    /// <summary>
    /// The font of running text, in what the client draws with Godot and, through
    /// <see cref="ClassicLetters"/>, in ClassicUO's own text: <see cref="GameFont.Text"/>, or the file of
    /// <c>--font=PATH</c> after <c>--</c>, else of <c>NOTATREE_FONT</c>, when it can write Portuguese.
    /// <c>--font=classic</c> leaves the letters of the client data everywhere.
    /// </summary>
    internal static class PlayerFont
    {
        private static bool _looked, _classic;
        private static FontFile _font;

        /// <summary>Whether the player wants the letters of the client data, and none of ours.</summary>
        public static bool Classic
        {
            get
            {
                Look();
                return _classic;
            }
        }

        /// <summary>The font of running text, or null for the client's own. Looked for once.</summary>
        public static Font Get()
        {
            Look();
            return _font;
        }

        /// <summary>The bytes of the player's own file, or null when the text is in ours.</summary>
        public static byte[] Own { get; private set; }

        /// <summary>
        /// The size to write a shard's gump at. Its boxes are made for the client's own letters,
        /// whose line is <see cref="ClassicLine"/> tall, so the font is as big as fits one.
        /// </summary>
        public static int GumpSize(int classicSize)
        {
            if (Get() is not { } font)
                return classicSize;
            int size = classicSize;
            while (size > SmallestSize && font.GetHeight(size) > ClassicLine)
                size--;
            return size;
        }

        private const int ClassicLine = 19, SmallestSize = 8;

        private static void Look()
        {
            if (_looked)
                return;
            _looked = true;

            string asked = FontPath.Asked(OS.GetCmdlineUserArgs(), System.Environment.GetEnvironmentVariable("NOTATREE_FONT"));
            if (_classic = FontPath.IsClassic(asked))
                return;

            _font = asked == null ? null : Load(asked);
            if (_font != null)
                Own = _font.Data;
            _font ??= GameFont.Text.Open();
        }

        private static FontFile Load(string path)
        {
            var font = new FontFile { SubpixelPositioning = TextServer.SubpixelPositioning.Disabled };
            if (!File.Exists(path) || font.LoadDynamicFont(path) != Error.Ok || string.IsNullOrEmpty(font.GetFontName()))
            {
                Log.Warn($"player font: cannot read a font from {path}; the game's own is used");
                return null;
            }
            string missing = FontPath.Missing(c => font.HasChar(c));
            if (missing.Length > 0)
            {
                Log.Warn($"player font: {path} lacks {missing}; the game's own is used");
                return null;
            }
            return font;
        }
    }
}
