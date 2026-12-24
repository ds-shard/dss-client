// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.IO;
using Godot;
using GUO.Utility.Logging;

namespace GUO.Notatree.Text
{
    /// <summary>
    /// The font of what the client draws with Godot (the orbs, the shard's gumps, GUO's cards), from
    /// the player's own computer: the file of <c>--font=PATH</c> after <c>--</c>, else of
    /// <c>NOTATREE_FONT</c>, else <see cref="Family"/> when it is installed. None of them leaves the
    /// client's own bitmap font.
    /// </summary>
    /// <remarks>
    /// An Corp (Blaze Type, 2025) redraws the letters of Ultima Online's 1997 text font. It is a
    /// commercial font whose license forbids passing the file on, so it is never in this repository
    /// or in a build: each player installs their own copy.
    /// </remarks>
    internal static class PlayerFont
    {
        public const string Family = "An Corp";

        private static bool _looked;
        private static FontFile _font;

        /// <summary>The player's font, or null for the client's own. Looked for once.</summary>
        public static Font Get()
        {
            if (!_looked)
            {
                _looked = true;
                _font = Find();
            }
            return _font;
        }

        /// <summary>
        /// The size to write a shard's gump at. Its boxes are made for the client's own letters,
        /// whose line is <see cref="ClassicLine"/> tall, so the player's font is as big as fits one.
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

        private const int ClassicLine = 18, SmallestSize = 8;

        private static FontFile Find()
        {
            string asked = FontPath.Asked(OS.GetCmdlineUserArgs(), System.Environment.GetEnvironmentVariable("NOTATREE_FONT"));
            if (asked != null)
            {
                FontFile font = Load(asked);
                if (font == null)
                    Log.Warn($"player font: cannot read a font from {asked}; the client's own is used");
                return font;
            }

            string installed = OS.GetSystemFontPath(Family);
            // The system may answer with the nearest font it has.
            return Load(installed) is { } found && FontPath.SameFamily(found.GetFontName(), Family) ? found : null;
        }

        private static FontFile Load(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
                return null;

            var font = new FontFile { SubpixelPositioning = TextServer.SubpixelPositioning.Disabled };
            if (font.LoadDynamicFont(path) != Error.Ok || string.IsNullOrEmpty(font.GetFontName()))
                return null;
            Log.Trace($"player font: {font.GetFontName()}");
            return font;
        }
    }
}
