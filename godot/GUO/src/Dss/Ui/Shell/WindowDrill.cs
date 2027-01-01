// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using GUO.Dss.ShardUi;

namespace GUO.Dss.Ui
{
    /// <summary>
    /// Takes the map out of the panel with a made-up mouse, sticks it to another window, drags both, makes one
    /// larger and puts it back, then goes to every page from the compact panel's menu, and says what went wrong. <c>tools/dss_ui/run.py cards --page janelas</c> runs it.
    /// </summary>
    internal static class WindowDrill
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
            async Task Settle()
            {
                for (int i = 0; i < 12; i++)
                    await frame();
            }
            Vector2 at = default;
            void Button(Vector2 to, bool down, bool shift = false)
            {
                at = to;
                using var press = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = down, Position = to, GlobalPosition = to, ShiftPressed = shift };
                ShardPane.HandleInput(press);
            }
            async Task Drag(Vector2 to, bool shift = false)
            {
                Vector2 from = at;
                for (int i = 1; i <= 8; i++)
                {
                    at = from.Lerp(to, i / 8f);
                    using var motion = new InputEventMouseMotion { Position = at, GlobalPosition = at, ButtonMask = MouseButtonMask.Left, ShiftPressed = shift };
                    ShardPane.HandleInput(motion);
                    await frame();
                }
            }
            Rect2 Of(PageId id, string what = "") => GamePanel.PlaceOf(id, what) ?? default;

            // The map does not take the player out of the page that is open.
            GamePanel.AsPlayed = true;
            GamePanel.Open(PageId.Character);
            await Settle();
            GamePanel.Open(PageId.Map);
            await Settle();
            Check(GamePanel.Shows(PageId.Map) && GamePanel.Shows(PageId.Character), "the map closes the page that was open");
            await picture("janelas-ao-abrir");
            GamePanel.Shut(PageId.Map);
            GamePanel.AsPlayed = false;

            // At their least the two stand side by side on a screen of 1920x1080 at a scale of 2.
            GamePanel.Sized(PageId.Map, least: true);
            GamePanel.Sized(PageId.Character, least: true);

            // The map comes off the rail, and the page that was open stays.
            GamePanel.Open(PageId.Character);
            await Settle();
            Button(Of(PageId.Character, "aba").GetCenter(), true);
            await Drag(Of(PageId.Character, "aba").GetCenter() + new Vector2(420, 60) * dpi);
            Button(at, false);
            await Settle();
            Check(GamePanel.Shows(PageId.Map) && GamePanel.Shows(PageId.Character), "the map does not come off the rail beside the page that was open");
            Check(GamePanel.IsOut(PageId.Map), "the map is not kept as a window of its own");

            // The character gets a window of its own too, by the button.
            Button(Of(PageId.Character, "voltar").GetCenter(), true);
            Button(at, false);
            await Settle();
            Check(GamePanel.IsOut(PageId.Character) && GamePanel.Shows(PageId.Character) && GamePanel.Shows(PageId.Map), "the button does not take the page out of the panel");

            // Both to the upper left, the map near the right side of the character, which draws it.
            Button(Of(PageId.Character, "nome").Position + new Vector2(4, -8 * dpi), true);
            await Drag(at - Of(PageId.Character).Position + new Vector2(5, 6) * dpi);
            Button(at, false);
            Check(Of(PageId.Character).Position == Vector2.Zero, $"the character does not stick to the corner of the screen ({Of(PageId.Character).Position})");
            GamePanel.Open(PageId.Map); // it may lie under the character
            Button(Of(PageId.Map, "nome").Position + new Vector2(4, -8 * dpi), true);
            await Drag(new Vector2(Of(PageId.Character).End.X, 0) + at - Of(PageId.Map).Position + new Vector2(7, 8) * dpi);
            Button(at, false);
            await Settle();
            Check(Of(PageId.Map).Position == new Vector2(Of(PageId.Character).End.X, 0), $"the map does not stick to the character ({Of(PageId.Map).Position} at {Of(PageId.Character).End.X})");
            await picture("janelas");

            // Shift drags what hangs together, and without it one comes off.
            Vector2 apart = Of(PageId.Map).Position - Of(PageId.Character).Position;
            Button(Of(PageId.Character, "nome").Position + new Vector2(4, -8 * dpi), true, shift: true);
            await Drag(at + new Vector2(40, 60) * dpi, shift: true);
            Button(at, false);
            Check(Of(PageId.Character).Position.Y > 0 && Of(PageId.Map).Position - Of(PageId.Character).Position == apart, "Shift does not drag both");

            // The corner makes it larger, and what is asked for is kept.
            Vector2 was = Of(PageId.Map).Size;
            Button(Of(PageId.Map, "canto").GetCenter(), true);
            await Drag(at + new Vector2(0, 50) * dpi);
            Button(at, false);
            Check(Of(PageId.Map).Size.Y > was.Y && Of(PageId.Map).Size.X == was.X, $"the corner does not make it larger ({was} to {Of(PageId.Map).Size})");

            Button(Of(PageId.Map, "voltar").GetCenter(), true);
            Button(at, false);
            await Settle();
            Check(!GamePanel.IsOut(PageId.Map) && GamePanel.Shows(PageId.Map) && GamePanel.Shows(PageId.Character), "the map does not go back into the panel");
            GamePanel.Shut(PageId.Map);
            GamePanel.Shut(PageId.Character);

            // From the compact panel every page is a press on the menu and one on its name away.
            GamePanel.Unset(PageId.Character);
            GamePanel.Unset(PageId.Map);
            GamePanel.Tight(true);
            GamePanel.Open(PageId.Character);
            PageId open = PageId.Character;
            foreach (PageId to in PanelMap.All.Select(entry => entry.Id).Where(id => id != PageId.Character).Append(PageId.Character))
            {
                await Settle();
                Rect2 window = Of(open);
                Check(GamePanel.TabOf(to) == null, $"{open}: the menu of a compact panel stands before it is asked for");
                Button(Of(open, "menu").GetCenter(), true);
                Button(at, false);
                await Settle();
                if (GamePanel.TabOf(to) is not { } tab)
                {
                    Check(false, $"{open}: the button does not bring the menu");
                    break;
                }
                Check(Of(open).End.IsEqualApprox(window.End) || Of(open).Position.X == 0, $"{open}: the menu moves the page from {window.End} to {Of(open).End}");
                if (to == PageId.Bag)
                    await picture("menu-do-compacto");
                Button(tab.GetCenter(), true);
                Button(at, false);
                await Settle();
                Check(GamePanel.Shows(to) && GamePanel.TabOf(to) == null, $"{to}: its name in the menu does not open it, or leaves the menu there");
                Check(Of(to) == window, $"{to}: with the menu away the panel is at {Of(to)}, and it was at {window}");
                open = to;
            }

            // A page's own window has the way to the menu as well.
            GamePanel.Tight(false);
            GamePanel.Shut();
            GamePanel.AsPlayed = true;
            GamePanel.Unset(PageId.Map);
            GamePanel.Open(PageId.Map);
            await Settle();
            Button(Of(PageId.Map, "menu").GetCenter(), true);
            Button(at, false);
            await Settle();
            Check(GamePanel.TabOf(PageId.Bag) != null && GamePanel.Shows(PageId.Map), "the map's own window does not lead to the menu");
            GamePanel.AsPlayed = false;
            GamePanel.Shut();
            ShardPane.Open.OfType<GamePanel>().ToList().ForEach(pane => pane.Remove());
            return faults;
        }
    }
}
