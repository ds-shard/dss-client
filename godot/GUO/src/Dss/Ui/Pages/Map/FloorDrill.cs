// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using GUO.Dss.LiveMap;

namespace GUO.Dss.Ui
{
    /// <summary>
    /// Goes down to a made-up floor with the map open, walks, and has the floor dug anew, and says what the map
    /// shows wrong. <c>tools/dss_ui/run.py cards --page andar</c> runs it.
    /// </summary>
    internal static class FloorDrill
    {
        private const int City = 0, Floor = 1;

        public static async Task<List<string>> Run(Func<Task> frame, Func<string, Task> picture)
        {
            var faults = new List<string>();
            async Task<int> Shown(string called)
            {
                ShardUi.ShardPane pane = GamePanel.Alone(PageId.Map, least: false);
                for (int i = 0; i < 12; i++)
                    await frame();
                if (called != null)
                    await picture(called);
                using Image image = pane.Portrait();
                pane.Remove();
                await frame();
                int rock = 0;
                for (int y = 0; y < image.GetHeight(); y += 2)
                    for (int x = 0; x < image.GetWidth(); x += 2)
                        if (image.GetPixel(x, y).ToRgba32() is Ground or Lit or Shaded)
                            rock++;
                return rock;
            }
            void Check(bool good, string what)
            {
                if (!good)
                    faults.Add(what);
            }

            (LandPicture.Reader land, int blocks) = (MapPage.SampleLand, MapPage.SampleBlocks);
            try
            {
                OwnBase.Take(new() { [City] = default, [Floor] = default });
                MapPage.SampleLand = Cavern;
                ExploredLand.Here.Asked(City, 32, 32);
                Check(await Shown("andar-antes") == 0, "a floor nobody went down to is on the map");
                ExploredLand.Here.Asked(Floor, 32, 32);
                int arrived = await Shown("andar-chegada");
                Check(arrived > 0, "the chamber where the player came out is not on the map");
                for (int step = 1; step <= 2; step++)
                {
                    ExploredLand.Here.Asked(Floor, 32 + step * 5, 32);
                    ExploredLand.Here.Asked(Floor, 32, 32 - step * 5);
                }
                int walked = await Shown("andar-andou");
                Check(walked > arrived * 3 / 2, $"the map does not grow as the player walks ({arrived} and then {walked})");
                ExploredLand.Here.Asked(Floor, 32, 32);
                int dug = await Shown(null);
                Check(dug == arrived, $"something is left of the floor before it was dug anew ({arrived} and now {dug})");
            }
            finally
            {
                (MapPage.SampleLand, MapPage.SampleBlocks) = (land, blocks);
                OwnBase.Reset();
                ExploredLand.Here.Reset();
            }
            return faults;
        }

        private const uint Ground = 0x6b5f52ff, Lit = 0x857666ff, Shaded = 0x554c41ff;

        /// <summary>Round chambers a long way apart, and crooked tunnels between them, in dark rock.</summary>
        private static bool Cavern(int blockX, int blockY, Span<uint> colors, Span<sbyte> heights)
        {
            for (int i = 0; i < colors.Length; i++)
            {
                int x = blockX * 8 + i % 8, y = blockY * 8 + i / 8;
                float edge = 24 + MathF.Sin(x * 0.31f) * 2.5f + MathF.Cos(y * 0.27f) * 2.5f;
                bool open = new Vector2(x - 256 - MathF.Round((x - 256) / 72f) * 72, y - 256 - MathF.Round((y - 256) / 72f) * 72).Length() < edge
                    || MathF.Abs(y - 256 - MathF.Sin(x * 0.09f) * 7) < 4 || MathF.Abs(x - 256 - MathF.Sin(y * 0.11f) * 7) < 4;
                heights[i] = (sbyte) (open ? 0 : 20);
                colors[i] = open ? 0xFF_52_5f_6b : 0xFF_1a_1e_22;
            }
            return true;
        }
    }
}
