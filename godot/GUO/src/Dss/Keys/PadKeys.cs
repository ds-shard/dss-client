// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using Godot;
using GUO.Dss.Focus;
using GUO.Dss.ShardUi;
using GUO.Dss.Ui;
using GUO.Input;
using GUO.Input.Gamepad;
using GUO.Input.Touch;

namespace GUO.Dss.Keys
{
    /// <summary>
    /// Our windows by pad: the buttons do what the keys do there (<see cref="WindowKeys"/>), and the gold ring is
    /// the same. <see cref="PadModel"/> says which button does what. The left stick walks all the while, and what
    /// the pad has up of its own, a wheel, the radar or a target cursor, comes first. The client's own windows
    /// keep <see cref="PadGumpNav"/>. The hooks are in <c>Input/Gamepad/GamepadInput.cs</c>.
    /// </summary>
    internal static class PadKeys
    {
        /// <summary>The buttons whose press was taken here, for their release not to reach the game.</summary>
        private static readonly HashSet<JoyButton> Taken = new();

        private static (JoyButton Button, PadDeed Deed, ulong At, int Times)? _held;
        private static ulong _pressedAt;

        /// <summary>Whether a button was pressed a moment ago: a window that comes now is most likely its doing.</summary>
        public static bool JustPressed => InputMode.Current == InputKind.Gamepad && Godot.Time.GetTicksMsec() - _pressedAt < 2500;

        /// <summary>Takes a button, by what is printed on it, when it is for one of our windows.</summary>
        public static bool Take(JoyButton button, bool pressed)
        {
            if (!pressed)
            {
                if (_held?.Button == button)
                    _held = null;
                return Taken.Remove(button);
            }
            Taken.Remove(button);
            _pressedAt = Godot.Time.GetTicksMsec();
            WindowKeys.NotePad();
            if (!Free)
                return false;
            PadDeed deed = PadModel.Of(button.ToString(), WindowKeys.InPane, GamePanel.Keyed, WindowKeys.AnyPane);
            if (deed == PadDeed.None)
                return false;
            Taken.Add(button);
            _held = PadModel.Repeats(deed) ? (button, deed, _pressedAt, 1) : null;
            Do(deed, again: false);
            return true;
        }

        /// <summary>Once a frame: what is held goes on.</summary>
        public static void Update()
        {
            if (_held is not { } held)
                return;
            if (!WindowKeys.InPane || !Free)
                _held = null;
            else if (Godot.Time.GetTicksMsec() >= PadModel.Again(held.At, held.Times))
            {
                _held = held with { Times = held.Times + 1 };
                Do(held.Deed, again: true);
            }
        }

        /// <summary>Whether nothing of the pad's own is up, and no cursor waits for a target.</summary>
        private static bool Free => !PadScreen.IsOpen && !PadWheel.IsOpen && !PadRadar.IsOpen && !PadWizard.IsOpen && !PadCalibration.IsOpen
            && !PadLayeredEditor.IsOpen && !PadTargetPicker.IsOpen && !WindowMenu.IsOpen && GUO.Client.Game?.UO?.World?.TargetManager?.IsTargeting != true;

        private static void Do(PadDeed deed, bool again)
        {
            switch (deed)
            {
                case PadDeed.Up or PadDeed.Down or PadDeed.Left or PadDeed.Right:
                    Key(deed.ToString(), again);
                    break;
                case PadDeed.Press:
                    Key("Enter", again);
                    break;
                case PadDeed.ScrollUp:
                    Key("Pageup", again);
                    break;
                case PadDeed.ScrollDown:
                    Key("Pagedown", again);
                    break;
                case PadDeed.Actions:
                    if (VerbMenu.IsUp)
                        VerbMenu.Shut();
                    else
                        WindowKeys.Actions();
                    break;
                case PadDeed.Back:
                    WindowKeys.Back();
                    break;
                case PadDeed.PageBefore:
                    GamePanel.Step(-1);
                    break;
                case PadDeed.PageAfter:
                    GamePanel.Step(1);
                    break;
                case PadDeed.NextWindow:
                    WindowKeys.NextPane();
                    break;
            }
        }

        /// <summary>As the key itself, which a page may have a use of its own for.</summary>
        private static void Key(string key, bool again)
        {
            if (!VerbMenu.Take(key) && !GamePanel.Take(key, shift: false, again))
                WindowKeys.Take(key, again);
        }
    }
}
