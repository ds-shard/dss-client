// SPDX-License-Identifier: AGPL-3.0-or-later

using Godot;
using GUO.Input.Gamepad;

namespace GUO.Dss.Keys
{
    /// <summary>
    /// The way out of "Set controls" (<see cref="PadWizard"/>) for who holds no controller. The client offers
    /// it at the first sign of one, which may be another device that passes for one, and only a controller
    /// answers it. Escape leaves it at any step, and a click puts the offer away. Nothing is changed.
    /// </summary>
    internal static class PadWizardExit
    {
        // What closed it is still down: its repeats and its release are not the game's.
        private static bool _escape;
        private static MouseButton _click = MouseButton.None;

        /// <summary>True when the event was taken.</summary>
        public static bool HandleInput(InputEvent e)
        {
            switch (e)
            {
                case InputEventKey { Keycode: Key.Escape } key:
                    if (_escape && (key.Echo || !key.Pressed))
                    {
                        _escape = key.Pressed;
                        return true;
                    }
                    _escape = key.Pressed && Leave();
                    return _escape;

                // Not the click Godot makes of a finger: the buttons drawn on a touch screen answer the offer.
                case InputEventMouseButton { ButtonIndex: MouseButton.Left or MouseButton.Right } click
                    when click.Device != InputEvent.DeviceIdEmulation:
                    if (!click.Pressed)
                    {
                        if (_click != click.ButtonIndex)
                            return false;
                        _click = MouseButton.None;
                        return true;
                    }
                    _click = PadWizard.Offering && Leave() ? click.ButtonIndex : MouseButton.None;
                    return _click != MouseButton.None;

                default:
                    return false;
            }
        }

        private static bool Leave()
        {
            if (!PadWizard.IsOpen)
                return false;
            PadWizard.Cancel();
            // Its word of goodbye stays up for a moment, on a clock that stops when the controller is off in the options.
            PadWizard.Update(1);
            return true;
        }
    }
}
