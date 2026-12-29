// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GUO.Game.Managers;
using GUO.Game.UI.Controls;
using GUO.Game.UI.Gumps;
using GUO.Input;
using GUO.Dss.Focus;
using GUO.Dss.ShardUi;
using GUO.Dss.Ui.Kit;
using GumpButton = GUO.Game.UI.Controls.Button;
using GumpControl = GUO.Game.UI.Controls.Control;

namespace GUO.Dss.Keys
{
    /// <summary>
    /// The windows on the keyboard. A window opened by key takes the arrows: they move a gold ring from
    /// one thing in it to the next, Enter clicks it (and uses an item), Escape closes the window. Space
    /// goes from window to window and back to the world, and a step in the world leaves them.
    /// </summary>
    /// <remarks>
    /// The ring takes the client's pointer along, so what a window does under the mouse, such as an
    /// item's words, it does under the keyboard too.
    /// </remarks>
    internal static class WindowKeys
    {
        /// <summary>How long a window may take to come after the key that asked for it, in milliseconds.</summary>
        private const ulong ComesWithin = 2500;

        private static object _window, _spot;

        /// <summary>Where the keyboard was before a window that came over it, to go back there when that is done.</summary>
        private static (object Window, object Spot)? _under;
        private static HashSet<object> _before;
        private static ulong _until;
        private static KeyRing _ring;

        /// <summary>Whether the click that is being handled is Enter's.</summary>
        public static bool Pressing { get; private set; }

        /// <summary>A window is asked for: when it comes, the arrows are its.</summary>
        public static void Expect()
        {
            _before = Windows().ToHashSet();
            _until = Godot.Time.GetTicksMsec() + ComesWithin;
        }

        /// <summary>Whether the keyboard is currently holding focus inside a window.</summary>
        public static bool Active => _window != null;

        /// <summary>Whether the keyboard is in a window.</summary>
        public static bool IsIn(object window) => window != null && _window == window;

        /// <summary>Puts the keyboard in a window once what was just made in it has found its place.</summary>
        public static void GoSoon(object window) => Callable.From(() =>
        {
            if (Windows().Contains(window))
                Go(window);
        }).CallDeferred();

        /// <summary>Gives the arrows back to the world.</summary>
        public static void Leave()
        {
            _window = _spot = null;
            _under = null;
            _before = null;
            _ring?.Show(null, null);
        }

        /// <summary>Goes to the next window, and after the last one back to the world.</summary>
        public static void Next()
        {
            List<object> all = Windows().ToList();
            int at = _window == null ? 0 : all.IndexOf(_window) + 1;
            Leave();
            if (at < all.Count)
                Go(all[at]);
        }

        /// <summary>Closes the window the keyboard is in, else the one in front. False when none is open.</summary>
        public static bool CloseFront()
        {
            object window = _window ?? Windows().FirstOrDefault(CanClose);
            if (window == null || !CanClose(window))
                return false;
            Leave();
            if (window is ShardPane pane)
                pane.Dismiss();
            else if (window is Gump gump)
                Close(gump);
            return true;
        }

        /// <summary>Escape puts windows away, not what the player keeps on the screen to look at.</summary>
        private static bool CanClose(object window) => window is ShardPane { Stays: false }
            || window is Gump { CanCloseWithRightClick: true } and not (BaseHealthBarGump or BuffGump) or WorldMapGump;

        private static void Close(Gump gump)
        {
            if (gump.CanCloseWithRightClick)
                gump.InvokeMouseCloseGumpWithRClick();
            else
                gump.Dispose();
        }

        /// <summary>Once a frame: a window that came or went, and where the ring stands.</summary>
        public static void Update()
        {
            if (_before != null)
            {
                object came = Windows().FirstOrDefault(w => !_before.Contains(w));
                if (came != null)
                    Go(came);
                else if (Godot.Time.GetTicksMsec() > _until)
                    _before = null;
            }
            if (_window == null)
                return;
            if (!Windows().Contains(_window))
            {
                (object Window, object Spot)? under = _under;
                Leave();
                if (under is not { } back || !Windows().Contains(back.Window))
                    return;
                _window = back.Window;
                if (Spots(_window).Contains(back.Spot))
                    Stand(back.Spot);
                else
                    Go(_window);
            }
            if (_spot == null || !Spots(_window).Contains(_spot))
                _spot = null;
            Ring().Show(Bounds(_window), _spot == null ? null : Where(_window, _spot));
        }

        /// <summary>Takes a key that is for the window the keyboard is in.</summary>
        public static bool Take(string key, bool echo)
        {
            if (_window == null)
                return false;
            switch (key)
            {
                case "Up": return Move(0, -1);
                case "Down": return Move(0, 1);
                case "Left": return Move(-1, 0);
                case "Right": return Move(1, 0);
                case "Enter" or "KpEnter" when !echo && _spot != null: return Press();
                case "Pageup": return Wheel(MouseButton.WheelUp);
                case "Pagedown": return Wheel(MouseButton.WheelDown);
            }
            switch (GameKeys.Map.ActionOf(key, Keyboard.Shift))
            {
                case KeyAction.Next: return Along(1);
                case KeyAction.Previous: return Along(-1);
                case KeyAction.Interact when !echo && _spot != null: return Press();
                case KeyAction.Actions:
                    if (!echo && (_spot as ItemGump)?.LocalSerial is { } item)
                        WorldFocus.ActionsOf(item, byKey: true);
                    else if (!echo && _spot is ItemCell { Serial: not 0 } cell)
                        WorldFocus.ActionsOf(cell.Serial, byKey: true);
                    return true;
                default: return false;
            }
        }

        // --- which windows, and what is in them ------------------------------------------------

        /// <summary>The windows the keyboard can be in, the front one first.</summary>
        private static IEnumerable<object> Windows()
        {
            foreach (ShardPane pane in ShardPane.Open)
                if (!pane.Stays)
                    yield return pane;
            for (LinkedListNode<Gump> node = UIManager.Gumps.First; node != null; node = node.Next)
                if (IsWindow(node.Value) && (node.Value is WorldMapGump || Spots(node.Value).Any()))
                    yield return node.Value;
            // What is part of the screen, as the bar of keys, comes after every window.
            foreach (ShardPane pane in ShardPane.Open)
                if (pane.Stays)
                    yield return pane;
        }

        private static bool IsWindow(Gump gump) => gump is { IsDisposed: false, IsVisible: true, IsEnabled: true }
            and not (WorldViewportGump or TopBarGump or NameOverHeadHandlerGump or NameOverheadGump);

        /// <summary>Whether one of the client's own windows lies over a part of the screen, in its pixels.</summary>
        public static bool Covers(Rect2 area)
        {
            for (LinkedListNode<Gump> node = UIManager.Gumps.First; node != null; node = node.Next)
                if (IsWindow(node.Value) && Device(node.Value).Intersects(area))
                    return true;
            return false;
        }

        private static IEnumerable<object> Spots(object window) => window switch
        {
            ShardPane pane => pane.Spots,
            Gump gump => Within(gump).Where(c => c != gump && Clickable(c)),
            _ => Array.Empty<object>(),
        };

        private static IEnumerable<GumpControl> Within(GumpControl root)
        {
            if (root is not { IsDisposed: false, IsVisible: true, IsEnabled: true })
                yield break;
            yield return root;
            foreach (GumpControl child in root.Children)
                if (child.Page == 0 || child.Page == root.ActivePage)
                    foreach (GumpControl held in Within(child))
                        yield return held;
        }

        private static bool Clickable(GumpControl c) => c.AcceptMouseInput && c.Width > 0 && c.Height > 0
            // The little button that folds a bag up is only in the way of what is in it.
            && c is not HitBox { Parent: ContainerGump }
            && (c is GumpButton or NiceButton or Checkbox or StbTextBox or HitBox or HSliderBar or Combobox or ClickableColorBox or ItemGump
                // The windows' own rows and slots are private classes of theirs.
                || c.GetType().Name is "GridSlot" or "ShopItem" or "TransactionItem" or "SkillItemControl");

        private static Rect2 Where(object window, object spot) => spot switch
        {
            Godot.Control control => ((ShardPane) window).Where(control),
            GumpControl c => Device(c),
            _ => default,
        };

        private static Rect2 Bounds(object window) => window switch
        {
            ShardPane pane => pane.Bounds,
            Gump gump => Device(gump),
            _ => default,
        };

        private static Rect2 Device(GumpControl c) =>
            new(new Vector2(c.ScreenCoordinateX, c.ScreenCoordinateY) * Scale, new Vector2(c.Width, c.Height) * Scale);

        private static float Scale => GUO.Client.Game.DpiScale;

        // --- moving about ------------------------------------------------------------------------

        /// <summary>Puts the keyboard in a window, on the first thing in it.</summary>
        public static void Go(object window)
        {
            _before = null;
            if (_window != null && _window != window)
                _under = (_window, _spot);
            _window = window;
            if (window is Gump gump)
                UIManager.MakeTopMostGump(gump);
            Stand((window as ShardPane)?.Start ?? InOrder().FirstOrDefault());
        }

        /// <summary>The things in the window as one reads them: by lines, from left to right.</summary>
        private static List<object> InOrder()
        {
            List<object> spots = Spots(_window).ToList();
            return WalkModel.InOrder(Boxes(spots), spots.ConvertAll(s => Opening(_window as ShardPane, s as Godot.Control)), Scale).ConvertAll(i => spots[i]);
        }

        /// <summary>Where what a control is scrolled in is, in device pixels; null for one that does not scroll.</summary>
        internal static Box? Opening(ShardPane pane, Godot.Control spot) =>
            spot != null && Scrolls(spot).LastOrDefault() is { } scroll ? Box(pane.Where(scroll)) : null;

        private static List<Box> Boxes(List<object> spots) => spots.ConvertAll(s => Box(Where(_window, s)));

        internal static Box Box(Rect2 place) => new(place.Position.X, place.Position.Y, place.End.X, place.End.Y);

        private static bool Along(int by)
        {
            List<object> all = InOrder();
            if (all.Count > 0)
                Stand(all[((_spot == null ? -1 : all.IndexOf(_spot)) + by + all.Count) % all.Count]);
            return true;
        }

        private static bool Move(int dx, int dy)
        {
            if (_spot == null)
                return Along(1);
            if ((_window as ShardPane)?.Toward(_spot as Godot.Control, dx, dy) is { } told)
            {
                Stand(told);
                return true;
            }
            List<object> spots = Spots(_window).ToList();
            int from = spots.IndexOf(_spot);
            if (from < 0)
                return Along(1); // what it stood on is gone since the last frame
            int best = WalkModel.Nearest(Boxes(spots), from, dx, dy);
            if (best >= 0)
                Stand(spots[best]);
            else
                Wheel(dy > 0 ? MouseButton.WheelDown : dy < 0 ? MouseButton.WheelUp : MouseButton.None);
            return true;
        }

        private static void Stand(object spot)
        {
            _spot = spot;
            if (spot is Godot.Control control)
                foreach (ScrollContainer scroll in Scrolls(control))
                    scroll.EnsureControlVisible(control);
            (_window as ShardPane)?.Stood(spot as Godot.Control);
            if (spot != null)
                Point();
        }

        /// <summary>What a control is scrolled in, the nearest first.</summary>
        internal static IEnumerable<ScrollContainer> Scrolls(Node control)
        {
            for (Node held = control.GetParent(); held != null; held = held.GetParent())
                if (held is ScrollContainer scroll)
                    yield return scroll;
        }

        // --- the pointer goes along ----------------------------------------------------------------

        private static Vector2 At => _window is ShardPane pane && _spot is Godot.Control control ? pane.Pressed(control) : Where(_window, _spot).GetCenter();

        private static void Point()
        {
            using var motion = new InputEventMouseMotion { Position = At, GlobalPosition = At };
            Feed(motion);
            WorldFocus.PointerWasPut();
        }

        private static bool Press()
        {
            if (_spot == null)
                return true;
            // An item in a window is used with a double click; anything else answers to one.
            int clicks = _spot is ItemGump or ItemCell || _spot.GetType().Name is "GridSlot" ? 2 : 1;
            Point();
            Pressing = true;
            try
            {
                for (int i = 0; i < clicks; i++)
                    foreach (bool pressed in new[] { true, false })
                        Button(MouseButton.Left, pressed);
            }
            finally
            {
                Pressing = false;
            }
            return true;
        }

        private static bool Wheel(MouseButton way)
        {
            if (_spot == null || way == MouseButton.None)
                return true;
            Point();
            Button(way, true);
            Button(way, false);
            return true;
        }

        private static void Button(MouseButton which, bool pressed)
        {
            using var button = new InputEventMouseButton { ButtonIndex = which, Pressed = pressed, Position = At, GlobalPosition = At, Factor = 1 };
            Feed(button);
        }

        private static void Feed(InputEvent e)
        {
            if (!ShardPane.HandleInput(e))
                GodotInput.Handle(e);
        }

        private static KeyRing Ring()
        {
            if (_ring != null && GodotObject.IsInstanceValid(_ring))
                return _ring;
            var layer = new CanvasLayer { Layer = 66, Name = "DssKeyRing" };
            GUO.Client.Game.AddChild(layer);
            layer.AddChild(_ring = new KeyRing());
            return _ring;
        }
    }

    /// <summary>Draws the window the keyboard is in and the thing in it that Enter would click.</summary>
    internal sealed partial class KeyRing : Godot.Control
    {
        private static readonly Color Gold = new("f2c14e"), Dim = new("f2c14e", 0.45f);

        private Rect2? _window, _spot;

        public KeyRing() => MouseFilter = MouseFilterEnum.Ignore;

        public void Show(Rect2? window, Rect2? spot)
        {
            if (window == _window && spot == _spot)
                return;
            (_window, _spot) = (window, spot);
            QueueRedraw();
        }

        public override void _Draw()
        {
            float line = Math.Max(1f, MathF.Round(GUO.Client.Game.DpiScale));
            if (_window is Rect2 window)
                DrawRect(window.Grow(line), Dim, filled: false, width: line);
            if (_spot is Rect2 spot)
            {
                DrawRect(spot.Grow(2 * line), Colors.Black, filled: false, width: 3 * line);
                DrawRect(spot.Grow(2 * line), Gold, filled: false, width: line);
            }
        }
    }
}
