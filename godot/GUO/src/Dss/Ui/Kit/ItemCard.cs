// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using Godot;
using GUO.Dss.Text;
using GUO.Input.Touch;

namespace GUO.Dss.Ui.Kit
{
    /// <summary>
    /// What there is to know of a thing, to be read at a glance: its name large, what it is in red, its
    /// numbers in columns and its other words under them.
    /// </summary>
    internal sealed partial class ItemCard : VBoxContainer
    {
        private readonly Label _name, _kind, _words;
        private readonly HSeparator _line;
        private readonly GridContainer _grid;
        private readonly List<FigureLine> _lines = new();
        private (string, string, string) _filled;

        /// <summary>A <paramref name="small"/> one stands under another, to be compared with it.</summary>
        public ItemCard(bool small = false, int columns = 2)
        {
            MouseFilter = MouseFilterEnum.Ignore;
            SizeFlagsHorizontal = SizeFlags.ExpandFill;
            AddThemeConstantOverride("separation", 3);
            AddChild(_name = Wraps(Parts.Text("", UoTheme.Ink), small ? GameFont.Bold : GameFont.Title, small ? 16 : 22));
            AddChild(_kind = Wraps(Parts.Text("", Guise.Rubric), GameFont.Bold, 14));
            _line = new HSeparator { MouseFilter = MouseFilterEnum.Ignore };
            AddChild(_line);
            _grid = new GridContainer { Columns = columns, MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
            _grid.AddThemeConstantOverride("h_separation", 20);
            _grid.AddThemeConstantOverride("v_separation", 3);
            AddChild(_grid);
            AddChild(_words = Wraps(Parts.Text("", Guise.Rubric), GameFont.Bold, 14));
        }

        /// <summary>Shows a thing: <paramref name="lines"/> is what the shard tells of it. With no number and no word there, <paramref name="otherwise"/> stands in their place.</summary>
        public void Fill(string name, string kind, string lines, string otherwise = "")
        {
            if (_filled == (name, kind, lines + otherwise))
                return;
            _filled = (name, kind, lines + otherwise);
            ItemFactsModel facts = ItemFactsModel.Read(lines);
            _name.Text = name;
            _kind.Text = kind;
            _kind.Visible = kind.Length > 0;
            _grid.Visible = facts.Figures.Count > 0;
            Parts.Fill(_grid, _lines, facts.Figures, () => new FigureLine(), (line, figure) => line.Fill(figure));
            bool none = facts.Figures.Count == 0 && facts.Words.Count == 0;
            _words.Text = none ? otherwise : string.Join('\n', facts.Words);
            _words.AddThemeColorOverride("font_color", none ? UoTheme.Muted : Guise.Rubric);
            _words.Visible = _words.Text.Length > 0;
        }

        private static Label Wraps(Label label, GameFont font, int size)
        {
            label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            label.CustomMinimumSize = new Vector2(1, 0);
            label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            if (PlayerFont.Classic)
                return label;
            label.AddThemeFontOverride("font", font.Open());
            label.AddThemeFontSizeOverride("font_size", size);
            label.AddThemeConstantOverride("line_spacing", -4);
            return label;
        }

        /// <summary>A number at the end of its line, under the one before it.</summary>
        private sealed partial class FigureLine : HBoxContainer
        {
            private readonly Label _name, _value;

            public FigureLine()
            {
                MouseFilter = MouseFilterEnum.Ignore;
                SizeFlagsHorizontal = SizeFlags.ExpandFill;
                AddThemeConstantOverride("separation", 6);
                AddChild(_name = Parts.Text("", UoTheme.Muted));
                _name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                _name.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                _name.CustomMinimumSize = new Vector2(1, 0);
                AddChild(_value = Parts.Text("", UoTheme.Ink));
                if (PlayerFont.Classic)
                    return;
                _name.AddThemeFontSizeOverride("font_size", 14);
                _name.AddThemeConstantOverride("line_spacing", -4);
                _value.AddThemeFontOverride("font", GameFont.Bold.Open());
                _value.AddThemeFontSizeOverride("font_size", 16);
            }

            public void Fill(ItemFigure figure) => (_name.Text, _value.Text) = (figure.Name, figure.Value);
        }
    }
}
