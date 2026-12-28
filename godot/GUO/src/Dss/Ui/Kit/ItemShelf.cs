// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GUO.Dss.Text;
using GUO.Input.Touch;

namespace GUO.Dss.Ui.Kit
{
    /// <summary>
    /// Items in cells, like with like: every group has its name over it, and small groups stand side by side.
    /// It scrolls, and what it shows never leaves its width.
    /// </summary>
    internal sealed partial class ItemShelf : ScrollContainer
    {
        private const int Between = 3, Step = ItemCell.Side + Between;

        private readonly Func<ItemCell> _makes;
        private readonly Color _ink;
        private readonly HFlowContainer _flow;
        private readonly List<Group> _groups = new();
        private int _columns = 1;

        /// <summary><paramref name="ink"/> writes the names of the groups; <paramref name="makes"/> gives a cell that knows what its clicks do.</summary>
        public ItemShelf(Color ink, Func<ItemCell> makes)
        {
            (_ink, _makes) = (ink, makes);
            MouseFilter = MouseFilterEnum.Pass;
            SizeFlagsVertical = SizeFlagsHorizontal = SizeFlags.ExpandFill;
            HorizontalScrollMode = ScrollMode.Disabled;
            _flow = Parts.Grid(0);
            _flow.AddThemeConstantOverride("h_separation", 12);
            _flow.AddThemeConstantOverride("v_separation", 8);
            AddChild(_flow);
            _flow.Resized += Widen;
        }

        /// <summary>The cells with something in them, group by group.</summary>
        public IEnumerable<ItemCell> Cells => _groups.Where(group => group.Visible).SelectMany(group => group.Cells).Where(cell => cell.Visible);

        /// <summary>The cell of an item, or null.</summary>
        public ItemCell Of(uint serial) => serial == 0 ? null : Cells.FirstOrDefault(cell => cell.Serial == serial);

        public void Fill(IReadOnlyList<ItemGroup> groups, uint picked, uint held)
        {
            Parts.Fill(_flow, _groups, groups, () => new Group(_ink, _makes), (box, group) => box.Fill(group, _columns, picked, held));
        }

        /// <summary>As many columns as go into it. Its children may not be told of a size while they are laid out, so they hear of it after.</summary>
        private void Widen()
        {
            int columns = Math.Max(1, (int) (_flow.Size.X + Between) / Step);
            if (columns == _columns)
                return;
            _columns = columns;
            Callable.From(() =>
            {
                foreach (Group group in _groups)
                    group.Widen(_columns);
            }).CallDeferred();
        }

        private sealed partial class Group : VBoxContainer
        {
            private readonly Label _name;
            private readonly GridContainer _grid;
            private readonly Func<ItemCell> _makes;
            private int _count;

            public List<ItemCell> Cells { get; } = new();

            public Group(Color ink, Func<ItemCell> makes)
            {
                _makes = makes;
                MouseFilter = MouseFilterEnum.Ignore;
                AddThemeConstantOverride("separation", 1);
                AddChild(_name = Parts.Text("", ink));
                if (!PlayerFont.Classic)
                {
                    _name.AddThemeFontOverride("font", GameFont.Bold.Open());
                    _name.AddThemeFontSizeOverride("font_size", 14);
                }
                _grid = new GridContainer { MouseFilter = MouseFilterEnum.Ignore };
                _grid.AddThemeConstantOverride("h_separation", Between);
                _grid.AddThemeConstantOverride("v_separation", Between);
                AddChild(_grid);
            }

            public void Fill(ItemGroup group, int columns, uint picked, uint held)
            {
                _name.Visible = group.Name.Length > 0;
                if (_name.Text != group.Name)
                    _name.Text = group.Name;
                _count = group.Items.Count;
                Widen(columns);
                Parts.Fill(_grid, Cells, group.Items, _makes, (cell, item) =>
                    cell.Fill(item.Look, item.Look.Serial == picked, held != 0 && item.Look.Serial == held));
            }

            public void Widen(int columns) => _grid.Columns = Math.Clamp(_count, 1, columns);
        }
    }
}
