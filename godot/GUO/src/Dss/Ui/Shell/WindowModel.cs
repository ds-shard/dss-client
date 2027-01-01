// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using GUO.Dss.Ui.Kit;

namespace GUO.Dss.Ui
{
    /// <summary>
    /// Where windows go: they stick to each other and to the edges of the screen, and a new one looks for
    /// free room. Pure, so <c>tools/dss_tests</c> checks it. All of it is in client pixels.
    /// </summary>
    internal static class Magnet
    {
        /// <summary>From how near an edge draws another.</summary>
        public const float Reach = 12;

        /// <summary>A window that is dragged to a place, drawn to the nearest edges there are.</summary>
        public static Box Stick(Box window, IReadOnlyCollection<Box> others, float wide, float high)
        {
            List<float> across = new() { -window.Left, wide - window.Right }, down = new() { -window.Top, high - window.Bottom };
            foreach (Box other in others)
            {
                // Its sides draw one that is beside it, and its corners one that touches it already.
                if (Beside(window.Top, window.Bottom, other.Top, other.Bottom))
                    across.AddRange(new[] { other.Right - window.Left, other.Left - window.Right });
                if (Beside(window.Left, window.Right, other.Left, other.Right))
                    down.AddRange(new[] { other.Bottom - window.Top, other.Top - window.Bottom });
                if (Near(window.Left, other.Right) || Near(window.Right, other.Left))
                    down.AddRange(new[] { other.Top - window.Top, other.Bottom - window.Bottom });
                if (Near(window.Top, other.Bottom) || Near(window.Bottom, other.Top))
                    across.AddRange(new[] { other.Left - window.Left, other.Right - window.Right });
            }
            return Box.Of(window.Left + Pull(across), window.Top + Pull(down), window.Width, window.Height);
        }

        /// <summary>A window whose lower right corner is dragged, that corner drawn to the nearest edges.</summary>
        public static Box Stretch(Box window, IReadOnlyCollection<Box> others, float wide, float high)
        {
            List<float> across = new() { wide - window.Right }, down = new() { high - window.Bottom };
            foreach (Box other in others)
            {
                if (Beside(window.Top, window.Bottom, other.Top, other.Bottom))
                    across.AddRange(new[] { other.Left - window.Right, other.Right - window.Right });
                if (Beside(window.Left, window.Right, other.Left, other.Right))
                    down.AddRange(new[] { other.Top - window.Bottom, other.Bottom - window.Bottom });
                if (Near(window.Left, other.Right) || Near(window.Right, other.Left))
                    down.Add(other.Bottom - window.Bottom);
                if (Near(window.Top, other.Bottom) || Near(window.Bottom, other.Top))
                    across.Add(other.Right - window.Right);
            }
            return window with { Right = window.Right + Pull(across), Bottom = window.Bottom + Pull(down) };
        }

        /// <summary>Whether two windows share an edge, or a part of one.</summary>
        public static bool Touch(Box a, Box b)
        {
            Box common = a.Common(b);
            return MathF.Abs(common.Width) <= 1 && common.Height > 1 || MathF.Abs(common.Height) <= 1 && common.Width > 1;
        }

        /// <summary>All that hang together with one window, by their place among <paramref name="all"/>, that one too.</summary>
        public static IReadOnlyList<int> Group(int from, IReadOnlyList<Box> all)
        {
            var group = new List<int> { from };
            for (int at = 0; at < group.Count; at++)
                for (int i = 0; i < all.Count; i++)
                    if (!group.Contains(i) && Touch(all[group[at]], all[i]))
                        group.Add(i);
            return group;
        }

        /// <summary>
        /// Where a window goes that was never placed: beside one that is open, else in a corner, wherever it
        /// covers least of the others. With nothing open it goes to the middle.
        /// </summary>
        public static (float X, float Y) Place(float width, float height, IReadOnlyCollection<Box> others, float wide, float high)
        {
            float right = MathF.Max(0, wide - width), bottom = MathF.Max(0, high - height);
            if (others.Count == 0)
                return (MathF.Floor(right / 2), MathF.Floor(bottom / 2));
            var places = new List<(float X, float Y)>();
            foreach (Box other in others)
                places.AddRange(new[] { (other.Right, other.Top), (other.Left - width, other.Top), (other.Left, other.Bottom), (other.Left, other.Top - height) });
            places.AddRange(new[] { (right, bottom), (right, 0f), (0f, bottom), (0f, 0f) });
            return places.Where(at => at.X >= 0 && at.Y >= 0 && at.X <= right && at.Y <= bottom)
                .MinBy(at => others.Sum(other => Shared(Box.Of(at.X, at.Y, width, height), other)));
        }

        private static float Shared(Box a, Box b) => a.Common(b) is { Width: > 0, Height: > 0 } common ? common.Width * common.Height : 0;

        private static bool Near(float a, float b) => MathF.Abs(a - b) <= Reach;

        private static bool Beside(float from, float to, float otherFrom, float otherTo) => from < otherTo + Reach && otherFrom < to + Reach;

        /// <summary>The shortest of the ways there are, or none when all are too long.</summary>
        private static float Pull(IEnumerable<float> ways)
        {
            float shortest = ways.MinBy(MathF.Abs);
            return MathF.Abs(shortest) <= Reach ? shortest : 0;
        }
    }

    /// <summary>How large a page is in a window of its own, in art pixels: at first, and at least.</summary>
    internal readonly record struct WindowSize(int Wide, int High, int LeastWide, int LeastHigh)
    {
        public static WindowSize Of(PageId id) => id switch
        {
            PageId.Character => new(780, 520, 644, 440),
            PageId.Bag => new(820, 524, 620, 440),
            PageId.Skills or PageId.Labyrinth => new(800, 524, 740, 460),
            PageId.Journal => new(600, 420, 530, 320),
            PageId.Party => new(620, 440, 540, 380),
            PageId.Map => new(420, 400, 316, 346),
            _ => new(700, 500, 560, 360),
        };

        /// <summary>A size the player asked for, as far as the page and the screen allow it.</summary>
        public (int Wide, int High) Fit(int wide, int high, int roomWide, int roomHigh) =>
            (Math.Min(Math.Max(wide, LeastWide), Math.Max(1, roomWide)), Math.Min(Math.Max(high, LeastHigh), Math.Max(1, roomHigh)));
    }
}
