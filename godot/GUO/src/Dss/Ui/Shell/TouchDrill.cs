// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using GUO.Dss.ShardUi;
using GUO.Dss.Ui.Kit;
using GUO.Input;

namespace GUO.Dss.Ui
{
    /// <summary>
    /// Goes about in the panel with made-up fingers, and says what they do that they should not, or do not and
    /// should. <c>tools/dss_ui/run.py cards --page toque --size 2560x1600 --scale 3</c> runs it on a tablet.
    /// </summary>
    internal static class TouchDrill
    {
        public static async Task<List<string>> Run(Func<Task> frame, Func<string, Task> picture)
        {
            var faults = new List<string>();
            float dpi = ShardPane.Staged?.Scale ?? 1f;
            void Check(bool good, string what)
            {
                if (!good)
                    faults.Add(what);
            }
            async Task Settle(int frames = 12)
            {
                for (int i = 0; i < frames; i++)
                    await frame();
            }
            bool Touch(Vector2 at, bool down, int index = 0)
            {
                using var e = new InputEventScreenTouch { Index = index, Position = at, Pressed = down };
                return ShardPane.HandleInput(e);
            }
            async Task Slide(Vector2 from, Vector2 to, bool lift = true)
            {
                Touch(from, true);
                for (int i = 1; i <= 8; i++)
                {
                    using var e = new InputEventScreenDrag { Position = from.Lerp(to, i / 8f), Relative = (to - from) / 8 };
                    ShardPane.HandleInput(e);
                    await frame();
                }
                if (lift)
                    Touch(to, false);
                await Settle(4);
            }
            async Task Tap(Vector2 at)
            {
                Touch(at, true);
                await frame();
                Touch(at, false);
                await Settle();
            }
            async Task Rest(Vector2 at)
            {
                Touch(at, true);
                ulong until = Godot.Time.GetTicksMsec() + (ulong) (FingerModel.Long * 1000) + 150;
                while (Godot.Time.GetTicksMsec() < until)
                    await frame();
            }
            IEnumerable<T> All<T>(Node under) where T : Node =>
                under.GetChildren().SelectMany(child => All<T>(child).Prepend(child as T)).Where(found => found != null);

            InputMode.Switch(InputKind.Touch);
            try
            {
                // The bag: a push moves the list and picks nothing.
                GamePanel.Open(PageId.Bag);
                await Settle();
                ShardPane bag = ShardPane.Open.First();
                await picture("toque-bolsa");
                Node root = bag.Made.Root;
                ItemCell[] cells = All<ItemCell>(root).Where(cell => cell.Serial != 0).ToArray();
                ScrollContainer shelf = (ScrollContainer) WindowOf(cells[0]);
                string Told() => string.Join('|', All<ItemCard>(root).SelectMany(All<Label>).Where(label => label.IsVisibleInTree()).Select(label => label.Text));
                string told = Told();
                Rect2 list = bag.Where(shelf);
                await Slide(list.GetCenter() + new Vector2(0, 60) * dpi, list.GetCenter() - new Vector2(0, 60) * dpi);
                Check(shelf.ScrollVertical is > 100 and < 140, $"a push over the bag does not move it along with the finger ({shelf.ScrollVertical})");
                Check(Told() == told && !Hand.Full, "a push over the bag picks what is under the finger");
                await Slide(list.GetCenter() - new Vector2(0, 60) * dpi, list.GetCenter() + new Vector2(0, 90) * dpi);
                Check(shelf.ScrollVertical == 0, "the bag does not go back to its top");

                ItemCell third = cells[2];
                await Tap(bag.Where(third).GetCenter());
                Check(Told() != told, "a tap does not pick the item");
                told = Told();

                // A long press picks the item it is on, as the right button does, and the window stays.
                await Rest(bag.Where(cells[5]).GetCenter());
                Check(Told() != told, "a long press on an item does nothing");
                Touch(bag.Where(cells[5]).GetCenter(), false);
                await Settle();
                Vector2 blank = (GamePanel.PlaceOf(PageId.Bag, "nome") ?? default).Position + new Vector2(6, -6) * dpi;
                await Rest(blank);
                Touch(blank, false);
                await Settle();
                Check(ShardPane.Open.Contains(bag), "a long press on the paper shuts the window");

                // Another finger does nothing while the first is there.
                told = Told();
                Touch(blank, true);
                Check(Touch(bag.Where(third).GetCenter(), true, index: 1) && Touch(bag.Where(third).GetCenter(), false, index: 1), "a second finger on a window goes through to the world");
                Touch(blank, false);
                await Settle();
                Check(Told() == told, "a second finger presses what it is on");
                Check(!Touch(new Vector2(2, ShardPane.Staged!.Value.Size.Y - 2), true), "a finger beside the window is not the game's");

                // No keys are told of to whoever uses a finger.
                Check(!All<KeyHint>(root).Any(hint => hint.IsVisibleInTree()), "the foot of the page tells of keys");

                // A little beside the button is the button.
                Button close = All<Button>(root).First(button => button.Text == "Fechar");
                Rect2 at = bag.Where(close);
                await Tap(new Vector2(at.GetCenter().X, at.Position.Y - 5 * dpi));
                Check(!ShardPane.Open.Contains(bag), "a tap just above a button misses it");

                // A page of its own is moved by its paper, sticks to the corner, and its own corner makes it larger.
                GamePanel.Alone(PageId.Map, least: false);
                await Settle();
                Vector2 grip = (GamePanel.PlaceOf(PageId.Map, "nome") ?? default).Position + new Vector2(6, -6) * dpi;
                await Slide(grip, grip - (GamePanel.PlaceOf(PageId.Map) ?? default).Position + new Vector2(4, 5) * dpi);
                Rect2 map = GamePanel.PlaceOf(PageId.Map) ?? default;
                Check(map.Position == Vector2.Zero, $"a window does not stick to the corner when a finger drags it ({map.Position})");
                Vector2 corner = (GamePanel.PlaceOf(PageId.Map, "canto") ?? default).GetCenter();
                await Slide(corner, corner + new Vector2(60, 30) * dpi);
                Check((GamePanel.PlaceOf(PageId.Map) ?? default).Size.X >= map.Size.X + 50 * dpi, "a finger on the corner does not make the window larger");
                await picture("toque-mapa");
                GamePanel.Shut(PageId.Map);
            }
            finally
            {
                while (ShardPane.Open.FirstOrDefault() is { } left)
                    left.Remove();
                InputMode.Switch(InputKind.KeyboardMouse);
            }
            return faults;
        }

        private static Node WindowOf(Node control)
        {
            while (control is not ScrollContainer)
                control = control.GetParent();
            return control;
        }
    }
}
