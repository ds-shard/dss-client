// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GUO.Game.Managers;
using GUO.Game.UI.Controls;
using GUO.Game.UI.Gumps;
using GUO.Input;
using GUO.Input.Touch;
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
    /// goes from window to window and back to the world, and a step in the world leaves them. The ring is
    /// there for who goes about by key: <see cref="RingModel"/> says when it is seen.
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
        private static readonly RingModel Shown = new();

        /// <summary>Whether the last thing the player pressed was a button of the mouse. A window that comes of that leaves the keyboard where it is.</summary>
        public static bool ByMouse { get; private set; }

        /// <summary>Whether the player sees what the keyboard is on.</summary>
        public static bool Seen => _window != null && Shown.Seen;

        /// <summary>Tells of what the player presses and how the mouse moves, before it is done. What the ring does to the pointer does not come here.</summary>
        public static void Note(InputEvent e)
        {
            switch (e)
            {
                case InputEventMouseButton { Pressed: true }:
                    ByMouse = true;
                    break;
                case InputEventKey { Pressed: true }:
                    ByMouse = false;
                    break;
                case InputEventMouseMotion motion:
                    Shown.Mouse(motion.Relative.Length() / Math.Max(0.01f, Scale));
                    break;
            }
        }

        /// <summary>The player pressed a button of a pad.</summary>
        public static void NotePad() => ByMouse = false;

        /// <summary>Whether the keyboard, or the pad, is in one of our own windows.</summary>
        public static bool InPane => _window is ShardPane;

        /// <summary>What the ring is on, or null.</summary>
        public static object On => _spot;

        /// <summary>Whether one of our own windows is open, and not only what is part of the screen.</summary>
        public static bool AnyPane => ShardPane.Open.Any(pane => !pane.Stays);

        /// <summary>A key goes about in the windows. False when it only brought the ring, on what it was on already.</summary>
        public static bool Navigate()
        {
            bool seen = Shown.Key();
            if (!seen && _spot != null)
                Point();
            return seen || _spot == null;
        }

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
            Shown.Hide();
            _ring?.Show(null);
        }

        /// <summary>Goes to the next window, and after the last one back to the world.</summary>
        public static void Next()
        {
            List<object> all = Windows().ToList();
            int at = _window == null ? 0 : all.IndexOf(_window) + 1;
            Leave();
            if (at >= all.Count)
                return;
            Shown.Key();
            Go(all[at]);
        }

        /// <summary>Goes to the next of our own windows, and after the last one back to the world.</summary>
        public static void NextPane()
        {
            List<ShardPane> all = ShardPane.Open.Where(pane => !pane.Stays).ToList();
            int at = _window is ShardPane now ? all.IndexOf(now) + 1 : 0;
            Leave();
            if (at >= all.Count)
                return;
            Shown.Key();
            Go(all[at]);
        }

        /// <summary>One step back in the window the keyboard is in, which closes it in the end. It stays there as long as the window does.</summary>
        public static void Back() => (_window as ShardPane)?.Dismiss();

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

        /// <summary>Our windows at the last frame, while a pad is in use.</summary>
        private static List<ShardPane> _panes = new();

        /// <summary>
        /// Whoever holds a pad has no pointer to go to a window with, so one that comes takes the arrows. The ring
        /// is seen at once in a window that a button opened; in another, as a trade that somebody offers, the
        /// first press only brings it.
        /// </summary>
        private static void MeetPanes()
        {
            List<ShardPane> open = ShardPane.Open.Where(pane => !pane.Stays).ToList();
            if (InputMode.Current == InputKind.Gamepad && open.Find(pane => !_panes.Contains(pane)) is { } came)
            {
                if (PadKeys.JustPressed)
                    Shown.Key();
                if (_window != came)
                    Go(came);
            }
            _panes = open;
        }

        /// <summary>Once a frame: a window that came or went, and where the ring stands.</summary>
        public static void Update()
        {
            MeetPanes();
            PadKeys.Update();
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
                bool seen = Shown.Seen;
                Leave();
                if (under is not { } back || !Windows().Contains(back.Window))
                    return;
                _window = back.Window;
                if (seen)
                    Shown.Key();
                if (Spots(_window).Contains(back.Spot))
                    Stand(back.Spot);
                else
                    Go(_window);
            }
            if (_spot == null || !Spots(_window).Contains(_spot))
                _spot = null;
            // A window with nothing in it to go to, as the client's own map, is told by its edge.
            Ring().Show(!Shown.Seen ? null : _spot != null ? Where(_window, _spot) : Spots(_window).Any() ? null : Bounds(_window));
        }

        /// <summary>Takes a key that is for the window the keyboard is in.</summary>
        public static bool Take(string key, bool echo)
        {
            if (_window == null)
                return false;
            switch (key)
            {
                case "Up": return !Navigate() || Move(0, -1);
                case "Down": return !Navigate() || Move(0, 1);
                case "Left": return !Navigate() || Move(-1, 0);
                case "Right": return !Navigate() || Move(1, 0);
                case "Enter" or "KpEnter" when !echo && _spot != null: return !Navigate() || Press();
                case "Pageup": return Wheel(MouseButton.WheelUp);
                case "Pagedown": return Wheel(MouseButton.WheelDown);
            }
            switch (GameKeys.Map.ActionOf(key, Keyboard.Shift))
            {
                case KeyAction.Next: return !Navigate() || Along(1);
                case KeyAction.Previous: return !Navigate() || Along(-1);
                case KeyAction.Interact when !echo && _spot != null: return !Navigate() || Press();
                case KeyAction.Actions:
                    if (!echo)
                        Actions();
                    return true;
                default: return false;
            }
        }

        /// <summary>Shows what can be done with the item that the ring is on.</summary>
        public static void Actions()
        {
            if ((_spot as ItemGump)?.LocalSerial is { } item)
                WorldFocus.ActionsOf(item, byKey: true);
            else if (_spot is ItemCell { Serial: not 0 } cell)
                WorldFocus.ActionsOf(cell.Serial, byKey: true);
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
            if (spot != null && Shown.Seen)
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

    /// <summary>Draws a thin line around what Enter would click: gold, with a dark edge so that it is seen on parchment as well as on leather.</summary>
    internal sealed partial class KeyRing : Godot.Control
    {
        private static readonly Color Edge = new(UoTheme.Ink, 0.75f);

        private Rect2? _spot;

        public KeyRing() => MouseFilter = MouseFilterEnum.Ignore;

        public void Show(Rect2? spot)
        {
            if (spot == _spot)
                return;
            _spot = spot;
            QueueRedraw();
        }

        public override void _Draw()
        {
            float line = Math.Max(1f, MathF.Round(GUO.Client.Game.DpiScale));
            if (_spot is not Rect2 spot)
                return;
            DrawRect(spot.Grow(2.5f * line), Edge, filled: false, width: line);
            DrawRect(spot.Grow(1.5f * line), UoTheme.Gold, filled: false, width: line);
        }
    }
}
