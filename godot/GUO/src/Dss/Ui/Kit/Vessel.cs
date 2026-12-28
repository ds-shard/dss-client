// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using Godot;
using GUO.Dss.Text;
using GUO.Input.Touch;

namespace GUO.Dss.Ui.Kit
{
    /// <summary>
    /// The open backpack or chest of the classic client, grown to any size: its flap or lid, its clasp, its
    /// corners and its straps stay as they are, and only the leather or the wood between them goes on. Its
    /// name is on the lid and what it holds lies in its opening.
    /// </summary>
    internal sealed partial class Vessel : Control
    {
        /// <param name="Own">The size of the picture that it is grown from.</param>
        /// <param name="Across">The runs of columns that may be repeated: nothing but leather, or plain wood.</param>
        /// <param name="Down">The runs of rows that may be.</param>
        /// <param name="Left">The runs of rows that are left out, for the lid not to take the room of what is inside.</param>
        /// <param name="Side">From either edge to the opening.</param>
        /// <param name="Top">From the top to the opening, with what is left out gone.</param>
        /// <param name="Foot">From the opening to the bottom.</param>
        /// <param name="Name">Where the name goes: from the top, and how high.</param>
        private sealed record Shape(ushort Gump, Vector2I Own, (int, int)[] Across, (int, int)[] Down, (int, int)[] Left, int Side, int Top, int Foot, (int From, int High) Name);

        private static readonly Shape Pack = new(0x003C, new(230, 204), new[] { (88, 103), (128, 146) }, new[] { (119, 146) }, Array.Empty<(int, int)>(), 40, 54, 47, (8, 34));

        private static readonly Shape Chest = new(0x0049, new(180, 240), new[] { (44, 66), (114, 136) }, new[] { (146, 176) }, new[] { (0, 26), (44, 70), (212, 232) }, 19, 50, 41, (9, 29));

        private static readonly Shape Strongbox = Chest with { Gump = 0x004A };

        /// <summary>A coffin does not grow, for its sides lean: what lies on a corpse is on black with a gold rim, under the skull of the coffin's lid.</summary>
        private static readonly Shape Corpse = new(0x0009, new(144, 212), null, null, null, 16, 84, 34, (46, 32));

        /// <summary>The ground of a cell in it.</summary>
        public static readonly Color Bed = new("c9a97a", 0.40f);

        private static readonly Color Deep = new("160d06", 0.45f), Shade = new("140a04"), Warning = new("ff9a7a");

        private readonly Shape _shape;
        private readonly Texture2D _picture, _skull;
        private readonly Label _left, _right;

        public Vessel(VesselKind kind, Vector2I size)
        {
            _shape = kind switch
            {
                VesselKind.Pack => Pack,
                VesselKind.Chest => Chest,
                VesselKind.Strongbox => Strongbox,
                _ => Corpse,
            };
            CustomMinimumSize = Size = size;
            MouseFilter = MouseFilterEnum.Ignore;
            SizeFlagsVertical = SizeFlags.ShrinkBegin;
            if (kind == VesselKind.Corpse)
                _skull = Skull();
            else
                _picture = Grown(_shape, size);

            int wide = size.X - 2 * _shape.Side;
            Put(Lid = Parts.Row(6), _shape.Name.From, _shape.Name.High, kind == VesselKind.Corpse ? wide - 130 : wide);
            Put(Inside = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore }, _shape.Top, size.Y - _shape.Top - _shape.Foot, wide);
            HBoxContainer foot = Parts.Row(44);
            foot.AddChild(_left = Written("", GameFont.Bold, 16, UoTheme.Cream));
            foot.AddChild(_right = Written("", GameFont.Bold, 16, UoTheme.Cream));
            _right.HorizontalAlignment = HorizontalAlignment.Right;
            Put(foot, size.Y - _shape.Foot + 5, _shape.Foot - 12, wide);

            void Put(Control part, int top, int high, int across)
            {
                part.Position = new Vector2(_shape.Side, top);
                part.Size = new Vector2(across, high);
                AddChild(part);
            }
        }

        /// <summary>The flap or the lid, for its name.</summary>
        public HBoxContainer Lid { get; }

        /// <summary>The opening: what is in it goes here.</summary>
        public Container Inside { get; }

        /// <summary>What is written under the opening, at either side of the clasp.</summary>
        public void Say(string left, string right, bool warns = false)
        {
            (_left.Text, _right.Text) = (left, right);
            _right.AddThemeColorOverride("font_color", warns ? Warning : UoTheme.Cream);
        }

        /// <summary>A line of light letters with a shadow, for leather and wood. It takes the room there is, and ends in dots when that is not enough.</summary>
        public static Label Written(string text, GameFont font, int size, Color ink)
        {
            Label label = Parts.Text(text, ink);
            label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            label.SizeFlagsVertical = SizeFlags.Fill;
            label.VerticalAlignment = VerticalAlignment.Center;
            label.ClipText = true;
            label.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            label.AddThemeColorOverride("font_shadow_color", Shade);
            label.AddThemeConstantOverride("shadow_offset_x", 1);
            label.AddThemeConstantOverride("shadow_offset_y", 1);
            if (PlayerFont.Classic)
                return label;
            label.AddThemeFontOverride("font", font.Open());
            label.AddThemeFontSizeOverride("font_size", size);
            return label;
        }

        public override void _Draw()
        {
            int rim = _shape == Corpse ? 26 : 0;
            if (_picture == null)
                DrawStyleBox(Guise.Night(), new Rect2(0, rim, Size.X, Size.Y - rim));
            else
                DrawTexture(_picture, Vector2.Zero);
            if (_skull != null)
                DrawTexture(_skull, new Vector2(Size.X - _skull.GetWidth() - 14, 0));
            // A little darker inside, for the things in it to stand out.
            if (_picture != null)
                DrawRect(new Rect2(_shape.Side - 3, _shape.Top + 2, Size.X - 2 * _shape.Side + 6, Size.Y - _shape.Top - _shape.Foot - 4), Deep);
        }

        /// <summary>The picture with its plain parts repeated until it is as large as asked, or null without the client's art.</summary>
        private static Texture2D Grown(Shape shape, Vector2I size)
        {
            if (UoTheme.GumpImage(shape.Gump) is not { } own || own.GetSize() != shape.Own || own.GetFormat() != Image.Format.Rgba8)
                return null;
            int[] across = Axis(shape.Own.X, shape.Across, Array.Empty<(int, int)>(), size.X), down = Axis(shape.Own.Y, shape.Down, shape.Left, size.Y);
            byte[] from = own.GetData(), to = new byte[across.Length * down.Length * 4];
            int at = 0;
            foreach (int y in down)
                foreach (int x in across)
                {
                    Array.Copy(from, (y * shape.Own.X + x) * 4, to, at, 4);
                    at += 4;
                }
            return ImageTexture.CreateFromImage(Image.CreateFromData(across.Length, down.Length, false, Image.Format.Rgba8, to));
        }

        /// <summary>Which of its own lines is drawn at each line of the larger picture. A run is drawn there and back, so no seam is seen.</summary>
        private static int[] Axis(int own, (int From, int To)[] runs, (int From, int To)[] without, int size)
        {
            var lines = new List<int>();
            int more = size - own, next = 0;
            foreach ((int from, int to) in without)
                more += to - from;
            more = Math.Max(0, more);
            for (int run = 0; run < runs.Length; run++)
            {
                (int from, int to) = runs[run];
                Own(to);
                int share = more / runs.Length + (run < more % runs.Length ? 1 : 0), length = to - from;
                for (int i = 0; i < share; i++)
                {
                    int step = i % (2 * length);
                    lines.Add(step < length ? to - 1 - step : from + step - length);
                }
            }
            Own(own);
            return lines.ToArray();

            void Own(int until)
            {
                for (; next < until; next++)
                    if (!Array.Exists(without, gone => next >= gone.From && next < gone.To))
                        lines.Add(next);
            }
        }

        /// <summary>The skull and the bones of the coffin, without its wood.</summary>
        private static Texture2D Skull()
        {
            if (UoTheme.GumpImage(Corpse.Gump) is not { } coffin || coffin.GetSize() != Corpse.Own)
                return null;
            const int High = 85;
            Image skull = Image.CreateEmpty(Corpse.Own.X, High, false, Image.Format.Rgba8);
            for (int y = 0; y < High; y++)
                for (int x = 0; x < Corpse.Own.X; x++)
                {
                    Color pixel = coffin.GetPixel(x, y);
                    bool head = x is >= 47 and <= 97 && y is >= 4 and <= 72;
                    if (pixel.A > 0.5f && (head || pixel.B >= pixel.R))
                        skull.SetPixel(x, y, pixel);
                }
            return ImageTexture.CreateFromImage(skull.GetRegion(skull.GetUsedRect()));
        }
    }
}
