// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using Godot;
using GUO.Dss.ShardUi;
using GUO.Input.Touch;

namespace GUO.Dss.Ui
{
    /// <summary>
    /// Writes the pictures the classic windows are made of (the paperdoll's arch, the bags, the books, the
    /// scrolls) to files beside the cards, to draw a new look from. Only
    /// <c>tools/dss_ui/run.py cards --page arte</c> calls it. They are the client data's: never commit them.
    /// </summary>
    internal static class ArtBook
    {
        private static readonly (int From, int To)[] Shelves =
        {
            (0x0003, 0x000D), (0x003C, 0x006F), (0x00D0, 0x0104), (0x01F4, 0x0201), (0x07D0, 0x0862), (0x0898, 0x08DF), (0x0938, 0x0943),
            (0x098B, 0x09E4), (0x0A28, 0x0A44), (0x0BB8, 0x0BD5), (0x0DAC, 0x0DB4), (0x0E10, 0x0E18), (0x13BE, 0x13C6), (0x13EC, 0x13F4),
            (0x1400, 0x1408), (0x1432, 0x143A), (0x15E0, 0x15E8), (0x1F40, 0x1F44), (0x23F0, 0x23F8), (0x2422, 0x243E), (0x2454, 0x245C),
            (0x2486, 0x248E), (0x24A4, 0x24AC), (0x2B00, 0x2B1D),
        };

        public static ShardPane Write()
        {
            const string flag = "--dss-cards=";
            string to = OS.GetCmdlineUserArgs().Last(arg => arg.StartsWith(flag, StringComparison.Ordinal))[flag.Length..];
            int written = 0;
            foreach ((int from, int last) in Shelves)
                for (int id = from; id <= last; id++)
                    if (UoTheme.GumpTexture((ushort) id)?.GetImage() is { } image && image.SavePng($"{to}/gump-{id:X4}.png") == Error.Ok)
                        written++;
            GD.Print($"[cards] arte: {written} pictures");
            return null;
        }
    }
}
