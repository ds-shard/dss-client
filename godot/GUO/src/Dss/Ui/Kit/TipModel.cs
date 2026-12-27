// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Text.RegularExpressions;

namespace GUO.Dss.Ui.Kit
{
    /// <summary>
    /// What the shard says of a thing, made ready to be read, and where a card with it goes. Pure: no
    /// engine, so <c>tools/dss_tests</c> checks it.
    /// </summary>
    internal static partial class TipModel
    {
        /// <summary>The marks the client's own readers of these texts know. Anything else between angles is the shard's words.</summary>
        [GeneratedRegex(@"</?(?:basefont|bodytextcolor|center|left|right|div|big|small|body|font|em|h[1-6]|[abipu])(?:\s[^<>]*)?/?>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex Marks();

        [GeneratedRegex(@"<br\s*/?>|\r\n?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex Breaks();

        /// <summary>The lines of a property list as they read: in the shard's order, without marks of colour or empty lines.</summary>
        public static string Plain(string said)
        {
            if (string.IsNullOrWhiteSpace(said))
                return "";
            string[] lines = Marks().Replace(Breaks().Replace(said, "\n"), "").Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            return string.Join('\n', lines);
        }

        /// <summary>
        /// The corner of a card that stands beside something, on the screen and off what it is about: at its
        /// right, else at its left, else under or over it. Only a card larger than the screen lies over it.
        /// </summary>
        public static (float X, float Y) Beside((float Left, float Top, float Right, float Bottom) it, (float X, float Y) size, (float X, float Y) screen)
        {
            float Within(float at, float length, float most) => Math.Max(0, Math.Min(at, most - length));
            if (it.Right + size.X <= screen.X)
                return (Math.Max(0, it.Right), Within(it.Top, size.Y, screen.Y));
            if (it.Left - size.X >= 0)
                return (Math.Min(it.Left, screen.X) - size.X, Within(it.Top, size.Y, screen.Y));
            float x = Within((it.Left + it.Right - size.X) / 2f, size.X, screen.X);
            return (x, it.Bottom + size.Y <= screen.Y || it.Top < size.Y ? Within(it.Bottom, size.Y, screen.Y) : it.Top - size.Y);
        }

        /// <summary>
        /// The corner of a card over something's head, or beside it where there is no room for the card
        /// between the head and <paramref name="top"/>.
        /// </summary>
        public static (float X, float Y) Over((float Left, float Top, float Right, float Bottom) it, (float X, float Y) size, (float X, float Y) screen, float top)
        {
            float x = (it.Left + it.Right - size.X) / 2f, y = it.Top - size.Y;
            if (y < top)
                (x, y) = Beside(it, size, screen);
            return (Math.Max(0, Math.Min(x, screen.X - size.X)), Math.Max(top, Math.Min(y, screen.Y - size.Y)));
        }
    }
}
