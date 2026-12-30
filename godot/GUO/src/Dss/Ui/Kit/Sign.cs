// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using Godot;
using GUO.Input.Touch;

namespace GUO.Dss.Ui.Kit
{
    /// <summary>The small pictures on a window's own buttons, for what takes too many words, a pixel of the art to a mark.</summary>
    internal static class Sign
    {
        /// <summary>A page goes out of the panel.</summary>
        public static readonly string[] Out =
        {
            "....######",
            ".......###",
            "####..#.##",
            "#....#...#",
            "#...#....#",
            "#..#..#...",
            "#.....#...",
            "#.....#...",
            "#######...",
        };

        /// <summary>A page comes back into it.</summary>
        public static readonly string[] In =
        {
            ".........#",
            "........#.",
            "####.#.#..",
            "#....##...",
            "#....####.",
            "#.........",
            "#.....#...",
            "#.....#...",
            "#######...",
        };

        public static Button Press(string[] sign, Action does, float width)
        {
            Button button = Parts.Press("", does, width);
            button.Icon = Draw(sign);
            button.IconAlignment = HorizontalAlignment.Center;
            foreach (string state in new[] { "icon_normal_color", "icon_hover_color", "icon_pressed_color", "icon_hover_pressed_color", "icon_focus_color" })
                button.AddThemeColorOverride(state, Colors.White);
            return button;
        }

        private static ImageTexture Draw(string[] sign)
        {
            Image image = Image.CreateEmpty(sign[0].Length, sign.Length, false, Image.Format.Rgba8);
            for (int y = 0; y < sign.Length; y++)
                for (int x = 0; x < sign[y].Length; x++)
                    if (sign[y][x] == '#')
                        image.SetPixel(x, y, UoTheme.Ink);
            return ImageTexture.CreateFromImage(image);
        }
    }

    /// <summary>The corner by which a window is made larger or smaller.</summary>
    internal sealed partial class Grip : Control
    {
        private const int Side = 14;

        public Grip()
        {
            CustomMinimumSize = new Vector2(Side, Side);
            SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
            SizeFlagsVertical = SizeFlags.ShrinkEnd;
            MouseFilter = MouseFilterEnum.Stop;
            MouseDefaultCursorShape = CursorShape.Fdiagsize;
            Parts.Tip(this, "Arraste para mudar o tamanho");
        }

        public override void _Draw()
        {
            for (int line = 0; line < 3; line++)
                for (int i = 0; i <= 3 + 4 * line; i++)
                    DrawRect(new Rect2(Side - 1 - i, Side - 4 - 4 * line + i, 1, 1), new Color(UoTheme.Ink, 0.55f));
        }
    }
}
