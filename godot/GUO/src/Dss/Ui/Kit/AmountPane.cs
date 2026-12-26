// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GUO.Dss.ShardUi;
using GUO.Dss.Text;
using GUO.Input.Touch;

namespace GUO.Dss.Ui.Kit
{
    /// <summary>
    /// Asks how many: of a pile to take, of a thing to buy. By the pointer with a bar and the buttons beside
    /// it, by the keyboard with the number itself, and Enter.
    /// </summary>
    internal sealed partial class AmountPane : ShardPane
    {
        private const int Wide = 300;

        private readonly List<Control> _controls = new();
        private readonly int _most;
        private readonly Action<int> _then;
        private HSlider _bar;
        private LineEdit _number;
        private Button _take;
        private int _amount;

        private AmountPane(int most, int first, Action<int> then) => (_most, _amount, _then) = (most, first, then);

        /// <summary>Asks, from 1 to <paramref name="most"/>. <paramref name="then"/> is told, unless the player goes away.</summary>
        public static AmountPane Ask(string what, int most, Action<int> then, int? first = null, string does = "Pegar")
        {
            Front<AmountPane>(_ => true)?.Remove();
            var pane = new AmountPane(most, Math.Clamp(first ?? (most + 1) / 2, 1, most), then) { Name = "DssAmount" };
            pane.Build(what, does);
            return pane;
        }

        protected override IEnumerable<Control> Controls => _controls;

        public override Control Start => _take;

        protected override void CloseByPlayer() => Remove();

        protected override void PressedElsewhere() => Remove();

        protected override void Moved(Compat.Point at) { }

        private T Own<T>(T control) where T : Control
        {
            _controls.Add(control);
            return control;
        }

        private void Build(string what, string does)
        {
            var card = new PanelContainer { Theme = UoTheme.Theme, MouseFilter = Control.MouseFilterEnum.Ignore };
            VBoxContainer body = Parts.Column(8);
            Label head = GameFont.Heading(what);
            head.AddThemeColorOverride("font_color", UoTheme.Ink);
            head.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            head.CustomMinimumSize = new Vector2(Wide - 36, 0);
            body.AddChild(head);

            HBoxContainer row = Parts.Row(6);
            row.AddChild(Own(Parts.Press("-", () => Set(_amount - 1), 34)));
            row.AddChild(_bar = Own(new HSlider
            {
                MinValue = 1, MaxValue = _most, Value = _amount, Step = 1, FocusMode = Control.FocusModeEnum.None,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            }));
            _bar.ValueChanged += value => Set((int) value);
            row.AddChild(Own(Parts.Press("+", () => Set(_amount + 1), 34)));
            row.AddChild(_number = Own(new LineEdit { MaxLength = 6, CustomMinimumSize = new Vector2(64, 0), Alignment = HorizontalAlignment.Right }));
            _number.TextChanged += Typed;
            _number.TextSubmitted += _ => Take();
            body.AddChild(row);

            HBoxContainer foot = Parts.Row(6);
            foot.AddChild(Own(Parts.Press("Um", () => Set(1), 60)));
            foot.AddChild(Own(Parts.Press("Tudo", () => Set(_most), 60)));
            foot.AddChild(Parts.Gap());
            foot.AddChild(_take = Own(Parts.Press(does, Take, 90)));
            body.AddChild(foot);
            card.AddChild(body);
            Set(_amount);

            // Add to the viewport first so children inherit UoTheme before measuring their minimum height.
            Show(card, Vector2I.One, new Compat.Point());
            card.Size = new Vector2(Wide, 0);
            var size = new Vector2I(Wide, (int) MathF.Ceiling(card.GetCombinedMinimumSize().Y));
            card.Size = size;
            Resize(size);
            Vector2 at = Pointer / Math.Max(0.01f, Client.Game.DpiScale) - (Vector2) size / ClientToArt / 2f;
            MoveTo(Whole(size, at));
        }

        /// <summary>A place near the one that is asked for that has all of it on the screen.</summary>
        private Compat.Point Whole(Vector2I size, Vector2 at)
        {
            Vector2 free = Screen - (Vector2) size / ClientToArt;
            return new Compat.Point((int) Math.Clamp(at.X, 0, Math.Max(0, free.X)), (int) Math.Clamp(at.Y, 0, Math.Max(0, free.Y)));
        }

        private void Set(int amount)
        {
            _amount = Math.Clamp(amount, 1, _most);
            _bar.SetValueNoSignal(_amount);
            if (_number.Text != _amount.ToString())
                _number.Text = _amount.ToString();
        }

        /// <summary>What is typed counts as it stands; an empty field, on the way to another number, is left alone.</summary>
        private void Typed(string text)
        {
            string digits = new(text.Where(char.IsAsciiDigit).ToArray());
            if (digits.Length == 0)
                return;
            int caret = _number.CaretColumn;
            Set(int.Parse(digits));
            _number.CaretColumn = Math.Min(caret, _number.Text.Length);
        }

        private void Take()
        {
            Remove();
            _then(_amount);
        }
    }
}
