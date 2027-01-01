// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using Godot;
using GUO.Dss.Ui.Kit;

namespace GUO.Dss.ShardUi
{
    /// <summary>
    /// Our windows by touch. A tap presses what is under the finger, or a button close beside it; a push moves a
    /// list; a long press does what the right button does to a thing, and shows the words that come up beside it.
    /// Any other drag is the mouse's: it takes a thing out of a list, moves a window or pulls at its corner.
    /// <see cref="FingerModel"/> tells them apart.
    /// </summary>
    internal abstract partial class ShardPane
    {
        private static class Finger
        {
            private static readonly FingerModel Model = new();

            /// <summary>Fingers that came down on a window while another was there: they do nothing, there or in the world.</summary>
            private static readonly HashSet<int> Idle = new();

            private static int? _index;
            private static int _presses;
            private static ShardPane _pane;
            private static Vector2 _from, _at;
            private static ScrollContainer _list;
            private static int _listFrom;

            public static bool Down(int index, Vector2 at)
            {
                if (At(at) is not { } pane)
                    return false;
                if (_index != null && _pane is { Gone: false })
                {
                    Idle.Add(index);
                    return true;
                }
                (_index, _pane, _from, _at) = (index, pane, at, at);
                // What is held is put down where the finger comes down next, and not before it lifts.
                bool carries = Hand.Full;
                Control on = carries ? null : pane.ControlAt(at);
                _list = carries || on is Slider or ScrollBar ? null : pane.ListAt(at);
                _listFrom = _list?.ScrollVertical ?? 0;
                bool waits = on != null ? on != pane.Corner && on is not (Slider or ScrollBar) : !carries && pane.Meant(at) != at;
                Vector2 client = at / Dpi;
                Model.Down(client.X, client.Y, waits: waits, scrolls: _list != null);
                if (Model.Now == Touching.Pressing)
                    Button(at, true);
                int press = ++_presses;
                pane.GetTree().CreateTimer(FingerModel.Long).Timeout += () =>
                {
                    if (press == _presses && _pane is { Gone: false } && Model.Held())
                        _pane.LongPressed(_at);
                };
                return true;
            }

            public static bool Moves(int index, Vector2 at)
            {
                if (index != _index)
                    return Idle.Contains(index);
                Touching before = Model.Now;
                Vector2 client = at / Dpi;
                Touching now = Model.Move(client.X, client.Y);
                if (_pane.Gone)
                    return true;
                if (now == Touching.Scrolling && IsInstanceValid(_list))
                    _list.ScrollVertical = _listFrom - (int) ((at.Y - _from.Y) / Dpi);
                if (now == Touching.Pressing)
                {
                    if (before == Touching.Resting)
                        Button(_from, true);
                    using var motion = new InputEventMouseMotion { Position = at, GlobalPosition = at, Relative = at - _at, ButtonMask = MouseButtonMask.Left };
                    HandleInput(motion);
                }
                _at = at;
                return true;
            }

            public static bool Up(int index, Vector2 at)
            {
                if (index != _index)
                    return Idle.Remove(index);
                _index = null;
                _presses++;
                bool pressed = Model.Now == Touching.Pressing;
                if (Model.Up() && !_pane.Gone)
                {
                    at = _pane.Meant(at);
                    // The pointer first, for what a control does when it comes over it.
                    using (var motion = new InputEventMouseMotion { Position = at, GlobalPosition = at })
                        HandleInput(motion);
                    Button(at, true);
                    pressed = true;
                }
                if (pressed)
                    Button(at, false);
                // No finger rests anywhere: the words beside it go, and nothing stays lit.
                Pointer = Nowhere;
                using var away = new InputEventMouseMotion { Position = Nowhere, GlobalPosition = Nowhere };
                if (_pane is { Gone: false })
                    _pane.Push(away);
                return true;
            }

            private static readonly Vector2 Nowhere = new(-4096, -4096);

            private static void Button(Vector2 at, bool down)
            {
                using var button = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = down, Position = at, GlobalPosition = at };
                HandleInput(button);
            }
        }

        /// <summary>The list under a point that has more in it than it shows, the innermost; or null.</summary>
        private ScrollContainer ListAt(Vector2 device)
        {
            Vector2 at = ToViewport(device);
            ScrollContainer found = null;
            void Look(Node node)
            {
                if (node is Control { Visible: false })
                    return;
                if (node is ScrollContainer list && list.GetGlobalRect().HasPoint(at) && list.GetVScrollBar() is { } bar && bar.MaxValue > bar.Page + 1)
                    found = list;
                foreach (Node child in node.GetChildren())
                    Look(child);
            }
            Look(_viewport.GetChild(0));
            return found;
        }

        /// <summary>Where a tap was meant: on the nearest button, when it was close beside one and on nothing else.</summary>
        private Vector2 Meant(Vector2 device)
        {
            if (ControlAt(device) != null)
                return device;
            float reach = FingerModel.Beside * Dpi;
            return Spots.Select(Where).Select(place => (Place: place, Near: device.Clamp(place.Position, place.End - Vector2.One)))
                .Where(spot => spot.Near.DistanceTo(device) <= reach && ControlAt(spot.Place.GetCenter()) != null)
                .OrderBy(spot => spot.Near.DistanceTo(device))
                .Select(spot => (Vector2?) spot.Place.GetCenter()).FirstOrDefault() ?? device;
        }

        /// <summary>A finger rested on a control: what the right button does to it, and else the words beside it. It never shuts the window.</summary>
        private void LongPressed(Vector2 device)
        {
            if (ControlAt(device) is not { } on || RightClicked(on))
                return;
            using var motion = new InputEventMouseMotion { Position = device, GlobalPosition = device };
            HandleInput(motion);
        }
    }
}
