// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using GUO.Dss.Keys;
using GUO.Dss.ShardUi;
using GUO.Input;
using GUO.Input.Gamepad;

namespace GUO.Dss.Ui
{
    /// <summary>
    /// Goes about in the panel and in a chest with a made-up pad and nothing else, and says what does not answer.
    /// <c>tools/dss_ui/run.py cards --page controle</c> runs it, and draws the foot of a page for three pads.
    /// </summary>
    internal static class PadDrill
    {
        public static async Task<List<string>> Run(Func<Task> frame, Func<string, Task> picture)
        {
            var faults = new List<string>();
            void Check(bool good, string what)
            {
                if (!good)
                    faults.Add(what);
            }
            async Task Settle()
            {
                for (int i = 0; i < 12; i++)
                {
                    WindowKeys.Update();
                    await frame();
                }
            }
            void Send(JoyButton button, bool pressed)
            {
                using var e = new InputEventJoypadButton { ButtonIndex = button, Pressed = pressed, Device = InputMode.PadDevice };
                GamepadInput.Handle(e);
            }
            async Task Press(JoyButton button)
            {
                Send(button, true);
                Send(button, false);
                await Settle();
            }

            PadPreset before = PadBindings.Preset;
            try
            {
                InputMode.StandIn(PadFamily.Xbox, "Xbox");
                foreach (PadPreset preset in Enum.GetValues<PadPreset>())
                {
                    PadBindings.Preset = preset;
                    await Play(preset.ToString());
                }

                foreach (PadFamily family in new[] { PadFamily.PlayStation, PadFamily.Nintendo })
                {
                    GamePanel.Open(PageId.Bag);
                    InputMode.StandIn(family, family.ToString());
                    await Settle();
                    await picture($"controle-{family.ToString().ToLowerInvariant()}");
                    GamePanel.Shut();
                    await Settle();
                }
            }
            finally
            {
                PadBindings.Preset = before;
                InputMode.Switch(InputKind.KeyboardMouse);
            }
            return faults;

            async Task Play(string how)
            {
                // A page that a button opened is the pad's, and its ring is there.
                Send(JoyButton.RightStick, true);
                Send(JoyButton.RightStick, false);
                GamePanel.Open(PageId.Bag);
                await Settle();
                Check(WindowKeys.InPane && WindowKeys.Seen, $"{how}: a page opened with a button does not take the pad");
                object first = WindowKeys.On;
                await Press(JoyButton.DpadRight);
                Check(WindowKeys.On != null && WindowKeys.On != first, $"{how}: the arrows do not go about in the page");
                await picture("controle-xbox");

                object on = WindowKeys.On;
                Send(JoyButton.DpadRight, true);
                ulong until = Godot.Time.GetTicksMsec() + 700;
                var been = new HashSet<object>();
                while (Godot.Time.GetTicksMsec() < until)
                {
                    WindowKeys.Update();
                    been.Add(WindowKeys.On);
                    await frame();
                }
                Send(JoyButton.DpadRight, false);
                Check(been.Count >= 3, $"{how}: an arrow that is held does not go on ({been.Count})");
                object rests = WindowKeys.On;
                await Settle();
                Check(WindowKeys.On == rests, $"{how}: an arrow goes on after it is let go");

                PageId? page = GamePanel.Shown;
                await Press(JoyButton.RightShoulder);
                Check(GamePanel.Shown != page && WindowKeys.InPane, $"{how}: the right shoulder does not turn the page");
                await Press(JoyButton.LeftShoulder);
                Check(GamePanel.Shown == page && WindowKeys.InPane, $"{how}: the left shoulder does not turn back");

                // From window to window and to the world, and there the buttons are the game's.
                await Press(JoyButton.Back);
                Check(!WindowKeys.Active, $"{how}: after the last window the pad does not go back to the world");
                Check(!PadKeys.Take(JoyButton.A, true) && ShardPane.Open.Any(), $"{how}: in the world a button is still the window's");
                await Press(JoyButton.Back);
                Check(WindowKeys.InPane && WindowKeys.Seen, $"{how}: the pad does not come back to the window");

                for (int i = 0; i < 4 && ShardPane.Open.Any(); i++)
                    await Press(JoyButton.B);
                Check(!ShardPane.Open.Any() && !WindowKeys.Active, $"{how}: B does not close the page");

                // One that comes by itself is not pressed before the player sees where the ring is.
                ShardPane chest = ContainerWindow.Sample();
                await Settle();
                Check(WindowKeys.InPane, $"{how}: a chest does not take the pad");
                await Press(JoyButton.RightShoulder);
                Check(ShardPane.Open.Contains(chest) && WindowKeys.InPane, $"{how}: the shoulders do more in a chest than scroll");
                for (int i = 0; i < 4 && ShardPane.Open.Any(); i++)
                    await Press(JoyButton.B);
                Check(!ShardPane.Open.Any(), $"{how}: B does not close the chest");
            }
        }
    }
}
