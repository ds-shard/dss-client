// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using Godot;
using GUO.Input.Touch;

namespace GUO.Dss.Ui.Kit
{
    /// <summary>
    /// How the shard's own windows look: <see cref="UoTheme"/> with other pieces of the same client art.
    /// A window is a scroll unrolled over the world, what stands beside it is black with a gold rim, and
    /// one writes on both in a colour that can be read. GUO's cards keep their grey stone.
    /// </summary>
    internal static class Guise
    {
        /// <summary>A window: the scroll with rollers above and below (0x1432 to 0x143A).</summary>
        private const ushort ScrollFrame = 0x1432;

        /// <summary>What is typed or read beside a window: plain warm paper, without its torn edge.</summary>
        private const ushort PaperSheet = 0x2458;

        /// <summary>What stands over the world without paper: black with a gold rim (0x0A3C to 0x0A44).</summary>
        private const ushort NightFrame = 0x0A3C;

        /// <summary>A heading on paper, red as in a manuscript.</summary>
        public static readonly Color Rubric = new("7c1a10");

        /// <summary>A thin line on paper, around a part or between two.</summary>
        public static readonly Color Rule = new("6b4a28", 0.45f);

        /// <summary>The edge of a slip of paper.</summary>
        private static readonly Color Edge = new("6b4a28");

        /// <summary>The ground of a caption: plain, of what cannot be pressed now, and of what cannot be undone.</summary>
        private static readonly Color Ivory = new("ddd0ae"), Dull = new("b9ad90"), Blood = new("74180f");

        /// <summary>How much of the plate's own stain is left under a caption.</summary>
        private const float Stain = 0.12f;

        /// <summary>The rim of the plate that is left as it is, in art pixels: above and below, and at its round ends.</summary>
        private const int RimHigh = 4, RimWide = 6;

        private static Theme _theme, _from;

        /// <summary>The theme of the shard's windows. It is made anew when the client's own is.</summary>
        public static Theme Theme
        {
            get
            {
                Theme from = UoTheme.Theme;
                if (_theme == null || _from != from)
                    (_theme, _from) = (Build(from), from);
                return _theme;
            }
        }

        /// <summary>A window's card: a scroll. What it holds stands clear of the rollers.</summary>
        public static StyleBox Scroll()
        {
            StyleBox scroll = UoTheme.Frame(ScrollFrame, 0);
            (scroll.ContentMarginLeft, scroll.ContentMarginRight) = (24, 24);
            (scroll.ContentMarginTop, scroll.ContentMarginBottom) = (30, 31);
            return scroll;
        }

        /// <summary>A part of a window with something of its own to read: a line around it and no other paper.</summary>
        public static StyleBox Part()
        {
            var part = new StyleBoxFlat { DrawCenter = false, BorderColor = Rule, AntiAliasing = false };
            part.SetBorderWidthAll(1);
            part.SetContentMarginAll(6);
            return part;
        }

        /// <summary>A slip of paper with a line of ink around it: what is typed on, a tip, a short list beside a thing.</summary>
        public static StyleBox Slip(int margin = 5)
        {
            if (UoTheme.GumpImage(PaperSheet) is not { } sheet)
                return UoTheme.Frame(UoTheme.FieldFrame, margin);
            var slip = (Image) sheet.Duplicate();
            int wide = slip.GetWidth(), high = slip.GetHeight();
            for (int y = 0; y < high; y++)
                for (int x = 0; x < wide; x++)
                    slip.SetPixel(x, y, x == 0 || y == 0 || x == wide - 1 || y == high - 1 ? Edge : slip.GetPixel(x, y).Lerp(UoTheme.Cream, 0.35f));
            return new StyleBoxTexture
            {
                Texture = ImageTexture.CreateFromImage(slip),
                TextureMarginLeft = 1, TextureMarginTop = 1, TextureMarginRight = 1, TextureMarginBottom = 1,
                AxisStretchHorizontal = StyleBoxTexture.AxisStretchMode.Tile, AxisStretchVertical = StyleBoxTexture.AxisStretchMode.Tile,
                ContentMarginLeft = margin, ContentMarginRight = margin, ContentMarginTop = margin, ContentMarginBottom = margin,
            };
        }

        /// <summary>
        /// The button of what is open already: no plate, for it is no button any more, but red letters over a
        /// line, and it reads as the title of what is under it. It has to be disabled too.
        /// </summary>
        public static void Opened(Button button)
        {
            var line = new StyleBoxFlat { DrawCenter = false, BorderColor = Rubric, AntiAliasing = false, BorderWidthBottom = 2 };
            (line.ContentMarginLeft, line.ContentMarginRight, line.ContentMarginTop, line.ContentMarginBottom) = (12, 12, 2, 3);
            button.AddThemeStyleboxOverride("disabled", line);
            button.AddThemeColorOverride("font_disabled_color", Rubric);
        }

        /// <summary>Black with a gold rim, for cream and gold letters.</summary>
        public static StyleBox Night(int margin = 14) => UoTheme.Frame(NightFrame, margin);

        private static Theme Build(Theme from)
        {
            var theme = (Theme) from.Duplicate();
            theme.SetStylebox("panel", "PanelContainer", Scroll());
            theme.SetStylebox("panel", "Panel", Scroll());

            foreach (string control in new[] { "Button", "OptionButton", "MenuButton" })
            {
                theme.SetStylebox("normal", control, Plate(Ivory));
                theme.SetStylebox("hover", control, Plate(Ivory, 1.08f));
                theme.SetStylebox("pressed", control, Plate(Ivory, 0.80f));
                theme.SetStylebox("hover_pressed", control, Plate(Ivory, 0.80f));
                theme.SetStylebox("disabled", control, Plate(Dull, 0.92f));
                theme.SetColor("font_disabled_color", control, new Color(UoTheme.Ink, 0.78f));
            }

            StyleBox field = Slip();
            foreach (string state in new[] { "normal", "focus", "read_only" })
                theme.SetStylebox(state, "LineEdit", field);
            theme.SetColor("font_placeholder_color", "LineEdit", UoTheme.Muted);

            if (Thumb() is { } thumb)
                foreach (string state in new[] { "grabber", "grabber_highlight", "grabber_pressed" })
                    theme.SetStylebox(state, "VScrollBar", thumb);
            theme.SetStylebox("separator", "HSeparator", new StyleBoxLine { Color = Rule, Thickness = 1 });
            return theme;
        }

        /// <summary>A button that does what cannot be undone, or that says of something grave that it is on: the plate in red, with cream letters.</summary>
        public static void Warn(Button button, bool on = true)
        {
            foreach ((string state, float shade) in new[] { ("normal", 1f), ("hover", 1.18f), ("pressed", 0.80f), ("hover_pressed", 0.80f) })
                if (on)
                    button.AddThemeStyleboxOverride(state, Plate(Blood, shade));
                else
                    button.RemoveThemeStyleboxOverride(state);
            foreach (string state in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color", "font_focus_color" })
                if (on)
                    button.AddThemeColorOverride(state, UoTheme.Cream);
                else
                    button.RemoveThemeColorOverride(state);
        }

        /// <summary>The marble plate with a calm middle: its stains lie right behind the letters and swallow them.</summary>
        private static StyleBox Plate(Color ground, float shade = 1f)
        {
            StyleBox own = UoTheme.Plate(shade);
            if (own is StyleBoxFlat flat)
                flat.BgColor = (ground * shade) with { A = 1f };
            if (own is not StyleBoxTexture plate)
                return own;
            Image calm = plate.Texture.GetImage();
            for (int y = RimHigh; y < calm.GetHeight() - RimHigh; y++)
            {
                for (int x = RimWide; x < calm.GetWidth() - RimWide; x++)
                {
                    Color stained = calm.GetPixel(x, y);
                    if (stained.A > 0)
                        calm.SetPixel(x, y, ground.Lerp(stained, Stain) with { A = stained.A });
                }
            }
            plate.Texture = ImageTexture.CreateFromImage(calm);
            return plate;
        }

        /// <summary>The scrollbar's thumb with its ends whole and a row of its middle between them, for stretched its shading makes bands.</summary>
        private static StyleBox Thumb()
        {
            if (UoTheme.GumpImage(UoTheme.ScrollThumb) is not { } whole)
                return null;
            int end = Math.Min(7, (whole.GetHeight() - 1) / 2), wide = whole.GetWidth(), middle = whole.GetHeight() / 2;
            Image thumb = Image.CreateEmpty(wide, 2 * end + 1, false, Image.Format.Rgba8);
            thumb.BlitRect(whole, new Rect2I(0, 0, wide, end), Vector2I.Zero);
            thumb.BlitRect(whole, new Rect2I(0, middle, wide, 1), new Vector2I(0, end));
            thumb.BlitRect(whole, new Rect2I(0, whole.GetHeight() - end, wide, end), new Vector2I(0, end + 1));
            return new StyleBoxTexture
            {
                Texture = ImageTexture.CreateFromImage(thumb),
                TextureMarginTop = end, TextureMarginBottom = end, ContentMarginLeft = 6, ContentMarginRight = 6,
            };
        }
    }
}
