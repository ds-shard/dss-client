// SPDX-License-Identifier: AGPL-3.0-or-later

using Godot;
using GUO.Dss.Focus;
using GUO.Dss.Keys;
using GUO.Input;
using GUO.Input.Glyphs;

namespace GUO.Dss.Ui.Kit
{
    /// <summary>
    /// A key and what it does, small and faint. While a pad is in use it is the button that does the same, as it is
    /// printed on that pad, and what no button does is not told of (<see cref="PadModel.Stands"/>). A finger taps
    /// what it sees, and is told of nothing.
    /// </summary>
    internal sealed partial class KeyHint : HBoxContainer
    {
        private readonly string _key;
        private readonly Color _ink;
        private Control _cap;

        public KeyHint(string key, string does, Color ink)
        {
            (_key, _ink) = (key, ink);
            AddThemeConstantOverride("separation", 5);
            MouseFilter = MouseFilterEnum.Ignore;
            SizeFlagsHorizontal = SizeFlags.Fill;
            Label said = Parts.Text(does, new Color(ink, FocusView.HintSeen));
            said.AddThemeFontSizeOverride("font_size", FocusView.HintSize);
            AddChild(said);
            Fill(InputMode.Current);
        }

        public override void _EnterTree()
        {
            InputMode.Changed += Fill;
            Fill(InputMode.Current);
        }

        public override void _ExitTree() => InputMode.Changed -= Fill;

        private void Fill(InputKind by)
        {
            PadDeed button = by == InputKind.Gamepad ? PadModel.Stands(_key) : PadDeed.None;
            Visible = by == InputKind.KeyboardMouse || button != PadDeed.None;
            if (_cap != null)
            {
                RemoveChild(_cap);
                _cap.QueueFree();
            }
            AddChild(_cap = button switch
            {
                PadDeed.Press => Face(JoyButton.A),
                PadDeed.Back => Face(JoyButton.B),
                PadDeed.Actions => Face(JoyButton.Y),
                PadDeed.PageAfter => FocusView.Cap(PadModel.Shoulders(InputMode.PadFamily.ToString()), _ink),
                _ => FocusView.Cap(_key, _ink),
            });
            MoveChild(_cap, 0);
        }

        /// <summary>One of the four round buttons, with the letter or the sign that is on it.</summary>
        private static Control Face(JoyButton button) => new TextureRect
        {
            Texture = InputGlyphs.Load(InputGlyphs.NameFor(PadAction.Confirm, InputKind.Gamepad, InputMode.PadFamily, button)),
            MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkCenter, TextureFilter = TextureFilterEnum.Nearest,
        };
    }
}
