// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using Godot;
using GUO.Input.Touch;

namespace GUO.Dss.Ui.Kit
{
    /// <summary>
    /// The open book of the classic client (0x08AC), for what one looks things up in: what there is on the
    /// left page, and what is said of the one picked on the right. Its parts are bookmarks that stand out
    /// over its pages.
    /// </summary>
    internal static class Book
    {
        /// <summary>From the middle of the book to where a page can be written on, in art pixels.</summary>
        public const int Gutter = 17;

        /// <summary>How high its bookmarks are.</summary>
        public const int MarkHeight = 26;

        private const ushort Open = 0x08AC;

        /// <summary>Its strap and its clasp, at either side, are left out: they would only take room.</summary>
        private static readonly Grown.Way Across = new(406, new[] { (75, 150), (255, 335) }, new[] { (0, 28), (380, 406) }),
            Down = new(229, new[] { (30, 85), (125, 180) }, Array.Empty<(int, int)>());

        /// <summary>The leather of its cover in its own picture: a strip at its left with nothing on it.</summary>
        private static readonly Rect2I Leather = new(29, 50, 11, 120);

        /// <summary>How far its paper is lightened, for ink to be read on it as well as on the scroll. The right page lies in the shade.</summary>
        private const float Lighter = 0.30f, LighterRight = 0.48f;

        private static readonly Color Dark = new("1c0508"), Brass = new("b98b3a"), Paper = new("e2d3a8"), Light = new("f3e2b8");

        /// <summary>The book, as large as the page of the panel it is for. What it holds stands inside its paper.</summary>
        public static StyleBox Sheet(Vector2I size)
        {
            StyleBox book = Grown.Picture(Open, Across, Down, size, Lighten) is { } picture ? new StyleBoxTexture { Texture = picture } : Guise.Scroll();
            (book.ContentMarginLeft, book.ContentMarginRight) = (34, 34);
            (book.ContentMarginTop, book.ContentMarginBottom) = (18, 40);
            return book;
        }

        private static void Lighten(byte[] pixels)
        {
            for (int at = 0; at < pixels.Length; at += 4)
            {
                // Paper is light and hardly red: neither the cover nor the brass is.
                if (pixels[at] < 120 || pixels[at + 1] < 105 || pixels[at + 2] < 70)
                    continue;
                float far = at / 4 % Across.Own < 203 ? Lighter : LighterRight;
                for (int i = 0; i < 3; i++)
                    pixels[at + i] = (byte) Mathf.Lerp(pixels[at + i], Light[i] * 255f, far);
            }
        }

        /// <summary>Makes tabs the bookmarks of a book: of its leather, and the open one of its paper.</summary>
        public static PartTabs Marks(PartTabs tabs)
        {
            foreach (Button tab in tabs.Tabs)
            {
                tab.CustomMinimumSize = new Vector2(0, MarkHeight);
                tab.AddThemeStyleboxOverride("normal", Mark(1f));
                tab.AddThemeStyleboxOverride("hover", Mark(1.35f));
                tab.AddThemeStyleboxOverride("pressed", Mark(0.8f));
                tab.AddThemeStyleboxOverride("hover_pressed", Mark(0.8f));
                tab.AddThemeStyleboxOverride("disabled", Mark(0f));
                foreach (string state in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color", "font_focus_color" })
                    tab.AddThemeColorOverride(state, UoTheme.Cream);
                tab.AddThemeColorOverride("font_disabled_color", Guise.Rubric);
            }
            return tabs;
        }

        /// <summary>A bookmark: a line of brass inside a dark one, and no edge where it goes into the book. A shade of 0 is one of paper.</summary>
        private static StyleBox Mark(float shade)
        {
            const int Wide = 48;
            Image cover = shade > 0f ? UoTheme.GumpImage(Open) : null;
            Image mark = Image.CreateEmpty(Wide, MarkHeight, false, Image.Format.Rgba8);
            for (int y = 0; y < MarkHeight; y++)
                for (int x = 0; x < Wide; x++)
                {
                    int edge = Math.Min(y, Math.Min(x, Wide - 1 - x));
                    Color ground = shade == 0f ? Paper : cover == null ? new Color("4c1820") * shade
                        // The strip lies on its side, there and back, so its light falls from above.
                        : cover.GetPixel(Leather.Position.X + (y % (2 * Leather.Size.X) is var row && row < Leather.Size.X ? row : 2 * Leather.Size.X - 1 - row),
                            Leather.Position.Y + x) * shade;
                    mark.SetPixel(x, y, (edge == 0 ? Dark : edge == 1 ? Brass : ground) with { A = y == 0 && (x == 0 || x == Wide - 1) ? 0f : 1f });
                }
            return new StyleBoxTexture
            {
                Texture = ImageTexture.CreateFromImage(mark),
                TextureMarginLeft = 2, TextureMarginRight = 2, TextureMarginTop = 2, TextureMarginBottom = 0,
                AxisStretchHorizontal = StyleBoxTexture.AxisStretchMode.Tile,
                ContentMarginLeft = 12, ContentMarginRight = 12, ContentMarginTop = 3, ContentMarginBottom = 2,
            };
        }
    }

    /// <summary>
    /// Two things on the two pages of a <see cref="Book"/>, with the fold between them. It finds the fold by the
    /// sheet it is on, so it need not be as wide as the book: at its top the name of the page stands before it.
    /// </summary>
    internal sealed partial class Spread : Container
    {
        private readonly Control _left, _right;

        public Spread(Control left, Control right)
        {
            (_left, _right) = (left, right);
            MouseFilter = MouseFilterEnum.Ignore;
            SizeFlagsHorizontal = SizeFlags.ExpandFill;
            SizeFlagsVertical = SizeFlags.ExpandFill;
            AddChild(left);
            AddChild(right);
            ItemRectChanged += QueueSort;
        }

        public override Vector2 _GetMinimumSize()
        {
            Vector2 left = _left.GetCombinedMinimumSize(), right = _right.GetCombinedMinimumSize();
            return new Vector2(left.X + right.X + 2 * Book.Gutter, Math.Max(left.Y, right.Y));
        }

        public override void _Notification(int what)
        {
            if (what != NotificationSortChildren)
                return;
            float fold = Fold();
            FitChildInRect(_left, new Rect2(0, 0, Math.Max(0, fold - Book.Gutter), Size.Y));
            FitChildInRect(_right, new Rect2(fold + Book.Gutter, 0, Math.Max(0, Size.X - fold - Book.Gutter), Size.Y));
        }

        /// <summary>Where the middle of the sheet is, from its own left edge.</summary>
        private float Fold()
        {
            Node above = GetParent();
            while (above != null && above is not PanelContainer)
                above = above.GetParent();
            if (above is not PanelContainer sheet)
                return MathF.Round(Size.X / 2f);
            Transform2D here = GetGlobalTransform();
            return MathF.Round((sheet.GetGlobalTransform().Origin.X - here.Origin.X) / here.X.X + sheet.Size.X / 2f);
        }
    }
}
