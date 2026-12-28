// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using Godot;
using GUO.Input.Touch;

namespace GUO.Dss.Ui.Kit
{
    /// <summary>
    /// A picture of the classic client made larger without being stretched: its corners, clasps and straps
    /// stay as they are, and only the plain leather, wood or paper between them goes on.
    /// </summary>
    internal static class Grown
    {
        /// <summary>One way along a picture: how long it is, the runs of lines that may be repeated, and those that are left out.</summary>
        public readonly record struct Way(int Own, (int From, int To)[] Runs, (int From, int To)[] Without);

        /// <summary>A gump grown to a size, or null without the client's art. <paramref name="retouch"/> changes the pixels of its own (RGBA) before.</summary>
        public static Texture2D Picture(ushort gump, Way across, Way down, Vector2I size, Action<byte[]> retouch = null)
        {
            if (UoTheme.GumpImage(gump) is not { } own || own.GetSize() != new Vector2I(across.Own, down.Own) || own.GetFormat() != Image.Format.Rgba8)
                return null;
            int[] columns = Lines(across, size.X), rows = Lines(down, size.Y);
            byte[] from = own.GetData(), to = new byte[columns.Length * rows.Length * 4];
            retouch?.Invoke(from);
            int at = 0;
            foreach (int y in rows)
                foreach (int x in columns)
                {
                    Array.Copy(from, (y * across.Own + x) * 4, to, at, 4);
                    at += 4;
                }
            return ImageTexture.CreateFromImage(Image.CreateFromData(columns.Length, rows.Length, false, Image.Format.Rgba8, to));
        }

        /// <summary>Which of its own lines is drawn at each line of the larger picture. A run is drawn there and back, so no seam is seen.</summary>
        private static int[] Lines(Way way, int size)
        {
            var lines = new List<int>();
            int more = size - way.Own, next = 0;
            foreach ((int from, int to) in way.Without)
                more += to - from;
            more = Math.Max(0, more);
            for (int run = 0; run < way.Runs.Length; run++)
            {
                (int from, int to) = way.Runs[run];
                Own(to);
                int share = more / way.Runs.Length + (run < more % way.Runs.Length ? 1 : 0), length = to - from;
                for (int i = 0; i < share; i++)
                {
                    int step = i % (2 * length);
                    lines.Add(step < length ? to - 1 - step : from + step - length);
                }
            }
            Own(way.Own);
            return lines.ToArray();

            void Own(int until)
            {
                for (; next < until; next++)
                    if (!Array.Exists(way.Without, gone => next >= gone.From && next < gone.To))
                        lines.Add(next);
            }
        }
    }
}
