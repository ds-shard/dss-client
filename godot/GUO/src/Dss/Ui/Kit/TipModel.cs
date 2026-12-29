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

        public const string WornTag = "em uso";

        /// <summary>
        /// Equipment layers to compare a hovered item against. Returns empty for equipped or non-wearable
        /// items; returns both weapon hands for one-handed and two-handed items so conflicts show side by side.
        /// </summary>
        public static byte[] CompareLayers(byte itemLayer, bool isEquipped)
        {
            if (isEquipped || itemLayer is 0x00 or 0x0B or 0x0F or 0x10 or 0x15 or >= 0x19)
                return Array.Empty<byte>();
            return itemLayer switch
            {
                0x01 => new byte[] { 0x01, 0x02 },
                0x02 => new byte[] { 0x02, 0x01 },
                _ => new[] { itemLayer },
            };
        }

        /// <summary>
        /// Places two cards side by side beside <paramref name="it"/>, keeping both whole on screen and off
        /// <paramref name="it"/> whenever the screen has room (at 1x, 2x, or any scale).
        /// </summary>
        public static ((float X, float Y) First, (float X, float Y) Second) BesidePair(
            (float Left, float Top, float Right, float Bottom) it,
            (float X, float Y) first,
            (float X, float Y) second,
            (float X, float Y) screen,
            float gap = 4f)
        {
            float Within(float at, float length, float most) => Math.Max(0, Math.Min(at, most - length));
            float totalW = first.X + gap + second.X;
            float maxH = Math.Max(first.Y, second.Y);

            if (it.Right + totalW <= screen.X)
            {
                float x = Math.Max(0, it.Right);
                float y = Within(it.Top, maxH, screen.Y);
                return ((x, y), (x + first.X + gap, y));
            }
            if (it.Left - totalW >= 0)
            {
                float x = Math.Min(it.Left, screen.X) - totalW;
                float y = Within(it.Top, maxH, screen.Y);
                return ((x, y), (x + first.X + gap, y));
            }
            if (totalW <= screen.X && it.Bottom + maxH <= screen.Y)
            {
                float x = Within((it.Left + it.Right - totalW) / 2f, totalW, screen.X);
                float y = Within(it.Bottom, maxH, screen.Y);
                return ((x, y), (x + first.X + gap, y));
            }
            if (totalW <= screen.X && it.Top - maxH >= 0)
            {
                float x = Within((it.Left + it.Right - totalW) / 2f, totalW, screen.X);
                float y = it.Top - maxH;
                return ((x, y), (x + first.X + gap, y));
            }
            (float fx, float fy) = Beside(it, first, screen);
            float sx = fx + first.X + gap + second.X <= screen.X
                ? fx + first.X + gap
                : fx - gap - second.X >= 0
                    ? fx - gap - second.X
                    : Within(fx, second.X, screen.X);
            float sy = sx != Within(fx, second.X, screen.X) || (sx != fx && sx >= 0)
                ? Within(fy, second.Y, screen.Y)
                : Within(fy + first.Y + gap, second.Y, screen.Y);
            return ((fx, fy), (sx, sy));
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
