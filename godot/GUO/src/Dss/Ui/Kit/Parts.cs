// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using Godot;
using GUO.Dss.Focus;
using GUO.Dss.Text;
using GUO.Input.Touch;

namespace GUO.Dss.Ui.Kit
{
    /// <summary>
    /// The pieces a page is put together from, in the client's own art (<see cref="UoTheme"/>) and in art
    /// pixels. Whatever answers to a click has to be named by the page too (<see cref="PanelPage.Controls"/>),
    /// or a press on it drags the window.
    /// </summary>
    internal static class Parts
    {
        /// <summary>The least that something to press measures either way, in art pixels: the height of a button's plate.</summary>
        public const int Smallest = UoTheme.ButtonHeight;

        private const string TipMeta = "dss_tip";

        /// <summary>Things under each other.</summary>
        public static VBoxContainer Column(int separation = 6)
        {
            var column = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            column.AddThemeConstantOverride("separation", separation);
            return column;
        }

        /// <summary>Things beside each other.</summary>
        public static HBoxContainer Row(int separation = 8)
        {
            var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            row.AddThemeConstantOverride("separation", separation);
            return row;
        }

        /// <summary>Things beside each other that go on in the next line where the page ends, as the cells of a bag.</summary>
        public static HFlowContainer Grid(int separation = 3)
        {
            var grid = new HFlowContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            grid.AddThemeConstantOverride("h_separation", separation);
            grid.AddThemeConstantOverride("v_separation", separation);
            return grid;
        }

        /// <summary>Takes the room that is left in a row, so what comes after stands at the end.</summary>
        public static Control Gap() => new() { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };

        /// <summary>A part that scrolls. Its bar is <c>GetVScrollBar()</c>, one of the controls to name.</summary>
        public static ScrollContainer Scroll(Control held)
        {
            var scroll = new ScrollContainer
            {
                MouseFilter = Control.MouseFilterEnum.Pass,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            };
            scroll.AddChild(held);
            return scroll;
        }

        /// <summary>A sheet of parchment for ink to be read on. A width of 0 takes the room there is.</summary>
        public static PanelContainer Sheet(Control held, float width = 0)
        {
            var sheet = new PanelContainer
            {
                MouseFilter = Control.MouseFilterEnum.Ignore,
                CustomMinimumSize = new Vector2(width, 0),
                SizeFlagsVertical = Control.SizeFlags.ExpandFill,
                SizeFlagsHorizontal = width > 0 ? Control.SizeFlags.Fill : Control.SizeFlags.ExpandFill,
            };
            sheet.AddThemeStyleboxOverride("panel", Guise.Part());
            sheet.AddChild(held);
            return sheet;
        }

        /// <summary>A heading over a part of a page.</summary>
        public static Label Heading(string text) => GameFont.Heading(text);

        /// <summary>A line of text.</summary>
        public static Label Text(string text, Color? color = null)
        {
            Label label = UoTheme.Label(text, color ?? UoTheme.Ink);
            label.MouseFilter = Control.MouseFilterEnum.Ignore;
            return label;
        }

        /// <summary>A text that goes on in the next line where the page ends.</summary>
        public static Label Prose(string text, Color? color = null)
        {
            Label label = Text(text, color);
            label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            label.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            label.CustomMinimumSize = new Vector2(1, 0);
            return label;
        }

        /// <summary>A button. The keyboard goes to it with the arrows, so Godot's own focus stays out of it.</summary>
        public static Button Press(string text, Action does, float width = 0, bool danger = false)
        {
            Button button = UoTheme.Button(text, width);
            button.FocusMode = Control.FocusModeEnum.None;
            if (danger)
                Guise.Warn(button);
            button.Pressed += does;
            return button;
        }

        /// <summary>A box to tick.</summary>
        public static CheckBox Tick(string text, bool on, Action<bool> does)
        {
            var box = new CheckBox { Text = text, FocusMode = Control.FocusModeEnum.None };
            box.SetPressedNoSignal(on);
            box.Toggled += pressed => does(pressed);
            return box;
        }

        /// <summary>
        /// The field one searches a page with. Enter is done with the words and goes to what they found.
        /// A page that has one gives it as <see cref="PanelPage.Search"/>, and Ctrl+F goes there.
        /// </summary>
        public static LineEdit Search(string text, Action<string> changed, string asks = "Procurar...")
        {
            var search = new LineEdit
            {
                Text = text, PlaceholderText = asks, MaxLength = 40, ClearButtonEnabled = false,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(120, 0),
            };
            search.TextChanged += looked => changed(looked);
            search.TextSubmitted += _ =>
            {
                search.ReleaseFocus();
                GamePanel.ToThePage();
            };
            return search;
        }

        /// <summary>The row with what a page says when it has nothing to show, and what one can do about it.</summary>
        public static VBoxContainer Empty(string what, string why = "")
        {
            VBoxContainer empty = Column(4);
            empty.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
            empty.Alignment = BoxContainer.AlignmentMode.Center;
            Label head = Heading(what);
            head.HorizontalAlignment = HorizontalAlignment.Center;
            empty.AddChild(head);
            if (why.Length > 0)
            {
                Label more = Prose(why, UoTheme.Muted);
                more.HorizontalAlignment = HorizontalAlignment.Center;
                empty.AddChild(more);
            }
            return empty;
        }

        /// <summary>A key and what it does, for the foot of a window.</summary>
        public static HBoxContainer Hint(string key, string does, Color? ink = null)
        {
            HBoxContainer hint = Row(5);
            hint.SizeFlagsHorizontal = Control.SizeFlags.Fill;
            hint.AddChild(FocusView.Cap(key, ink ?? UoTheme.Ink));
            Label said = Text(does, new Color(ink ?? UoTheme.Ink, FocusView.HintSeen));
            said.AddThemeFontSizeOverride("font_size", FocusView.HintSize);
            hint.AddChild(said);
            return hint;
        }

        /// <summary>Gives a control some words that come up when the pointer or the keyboard rests on it.</summary>
        public static T Tip<T>(T control, string text) where T : Control
        {
            control.SetMeta(TipMeta, text);
            return control;
        }

        /// <summary>The words given to a control, or an empty text.</summary>
        public static string TipOf(Control control) => control.HasMeta(TipMeta) ? control.GetMeta(TipMeta).AsString() : "";

        /// <summary>Takes everything out of a box, to be filled anew.</summary>
        public static void Clear(Node box)
        {
            foreach (Node old in box.GetChildren())
            {
                box.RemoveChild(old);
                old.QueueFree();
            }
        }

        /// <summary>
        /// Keeps as many children of a kind in a box as there are things to show, and fills each. Lines and
        /// cells are kept, so the one under the pointer, or under the keyboard, stays the same.
        /// </summary>
        public static void Fill<TThing, TControl>(Node box, List<TControl> made, IReadOnlyList<TThing> things, Func<TControl> make, Action<TControl, TThing> fill)
            where TControl : Control
        {
            while (made.Count < things.Count)
            {
                TControl control = make();
                made.Add(control);
                box.AddChild(control);
            }
            for (int i = 0; i < made.Count; i++)
            {
                made[i].Visible = i < things.Count;
                if (i < things.Count)
                    fill(made[i], things[i]);
            }
        }
    }

    /// <summary>A bar with how much there is of how much, and words over it: the life of a companion, the weight of a bag.</summary>
    internal sealed partial class Meter : Control, IReadOut
    {
        private static readonly Color Bed = new("2a1a10");

        private readonly Color _colour;
        private float _far;
        private string _said = "";

        public Meter(Color colour, float width = 0, int height = 16)
        {
            _colour = colour;
            MouseFilter = MouseFilterEnum.Pass;
            CustomMinimumSize = new Vector2(width, height);
            SizeFlagsHorizontal = width > 0 ? SizeFlags.Fill : SizeFlags.ExpandFill;
            SizeFlagsVertical = SizeFlags.ShrinkCenter;
        }

        public string ReadOut => _said;

        public void Fill(long now, long most, string said = null) => Fill(most > 0 ? now / (float) most : 0f, said ?? $"{Words.Number(now)} / {Words.Number(most)}");

        public void Fill(float far, string said)
        {
            if (far == _far && said == _said)
                return;
            (_far, _said) = (far, said);
            QueueRedraw();
        }

        public override void _Draw()
        {
            DrawRect(new Rect2(Vector2.Zero, Size), Bed);
            DrawRect(new Rect2(1, 1, MathF.Round((Size.X - 2) * Math.Clamp(_far, 0f, 1f)), Size.Y - 2), _colour);
            if (_said.Length == 0 || Size.Y < 12)
                return;
            Font font = UoTheme.Font;
            float line = MathF.Round((Size.Y - font.GetHeight(14)) / 2f + font.GetAscent(14));
            this.Write(font, new Vector2(1, line + 1), _said, HorizontalAlignment.Center, Size.X, 14, new Color(0, 0, 0, 0.7f));
            this.Write(font, new Vector2(0, line), _said, HorizontalAlignment.Center, Size.X, 14, UoTheme.Cream);
        }
    }

    /// <summary>The parts of a page, side by side at its top; one is open. The keyboard goes along them with the arrows.</summary>
    internal sealed partial class PartTabs : HBoxContainer
    {
        private readonly List<Button> _tabs = new();

        public PartTabs(IEnumerable<string> names, Action<int> turn)
        {
            MouseFilter = MouseFilterEnum.Ignore;
            AddThemeConstantOverride("separation", 4);
            foreach (string name in names)
            {
                int at = _tabs.Count;
                Button tab = Parts.Press(name, () => turn(at));
                // The open one is no button any more, and reads as the title of what is under it.
                Guise.Opened(tab);
                _tabs.Add(tab);
                AddChild(tab);
            }
        }

        /// <summary>What the page names among its controls.</summary>
        public IReadOnlyList<Button> Tabs => _tabs;

        public void Open(int at)
        {
            for (int i = 0; i < _tabs.Count; i++)
                _tabs[i].Disabled = i == at;
        }
    }
}
