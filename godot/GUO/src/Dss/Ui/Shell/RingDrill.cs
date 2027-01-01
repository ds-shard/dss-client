// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using GUO.Dss.Keys;
using GUO.Dss.ShardUi;

namespace GUO.Dss.Ui
{
    /// <summary>
    /// Goes about in windows with made-up keys and a made-up mouse, and says when the ring of the keyboard is
    /// there and should not be, or the other way round. <c>tools/dss_ui/run.py cards --page anel</c> runs it, and
    /// draws the ring on parchment, on leather and in a book.
    /// </summary>
    internal static class RingDrill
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
                    await frame();
                WindowKeys.Update();
                await frame();
            }
            void Key(string name)
            {
                using var key = new InputEventKey { Keycode = Enum.Parse<Key>(name), Pressed = true };
                WindowKeys.Note(key);
                WindowKeys.Take(name, echo: false);
                WindowKeys.Update();
            }
            void Mouse(float far)
            {
                using var motion = new InputEventMouseMotion { Relative = new Vector2(far, 0), Position = new Vector2(5, 5), GlobalPosition = new Vector2(5, 5) };
                WindowKeys.Note(motion);
                WindowKeys.Update();
            }

            foreach ((PageId page, string called, int downs) in new[] { (PageId.Character, "anel-pergaminho", 2), (PageId.Bag, "anel-couro", 2), (PageId.Skills, "anel-livro", 3) })
            {
                // By key, as GamePanel.Press does.
                GamePanel.Open(page);
                WindowKeys.GoSoon(ShardPane.Open.First());
                await Settle();
                Check(WindowKeys.Active && !WindowKeys.Seen, $"{page}: a page opened by key shows the ring before it is asked for");
                Key("Down");
                Check(WindowKeys.Seen, $"{page}: an arrow does not bring the ring");
                for (int i = 0; i < downs; i++)
                    Key("Down");
                await Settle();
                await picture(called);
                Mouse(40);
                Check(WindowKeys.Active && !WindowKeys.Seen, $"{page}: the mouse does not put the ring away");
                Key("Enter");
                Check(WindowKeys.Seen && ShardPane.Open.Count() == 1, $"{page}: Enter presses what the player does not see");
                GamePanel.Shut();
                await Settle();
            }

            // A chest that is opened with the mouse leaves the keyboard alone.
            using (var press = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true })
                WindowKeys.Note(press);
            WindowKeys.Leave();
            ShardPane chest = ContainerWindow.Sample();
            await Settle();
            Check(!WindowKeys.Active, "a chest opened with the mouse takes the keyboard");
            chest.Remove();
            return faults;
        }
    }
}
