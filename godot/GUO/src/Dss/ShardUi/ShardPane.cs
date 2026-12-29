// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GUO.Dss.Ui.Kit;
using GUO.Game.Managers;
using GUO.Input;
using GUO.Network;

namespace GUO.Dss.ShardUi
{
    /// <summary>
    /// A window the shard put on the screen, drawn with Godot controls and with the manners of a
    /// classic gump: the player drags it by any part that is not a control, a right-click closes it,
    /// and the world goes on around it. Several can be open; the last one touched is in front.
    /// </summary>
    /// <remarks>
    /// GameController takes every event before Godot's own controls see it, so the window is a
    /// <see cref="SubViewport"/> that is handed its events (<see cref="HandleInput"/>), as GUO's
    /// <c>ModernGump</c> is. It is drawn over the classic gumps and the orbs, below GUO's cards.
    /// </remarks>
    internal abstract partial class ShardPane : Node
    {
        private const int LayerIndex = 65;

        private static readonly List<ShardPane> Panes = new();

        /// <summary>Who was given the press of each mouse button that is down; null is the game. Its release goes there too.</summary>
        private static readonly Dictionary<MouseButton, ShardPane> Held = new();

        private SubViewport _viewport;
        private CanvasLayer _layer;
        private TextureRect _picture;
        private Compat.Point _at;
        private Vector2? _dragFrom;

        /// <summary>Its size in art pixels.</summary>
        protected Vector2I Size { get; private set; }

        /// <summary>Whether it is off the screen for good.</summary>
        protected bool Gone { get; private set; }

        /// <summary>The controls that take a click for themselves; a drag starts on any other part.</summary>
        protected abstract IEnumerable<Control> Controls { get; }

        /// <summary>Whether it is part of the screen, as a bar of buttons is, and no window that Escape puts away.</summary>
        public virtual bool Stays => false;

        /// <summary>Where the pointer is, in device pixels.</summary>
        public static Vector2 Pointer { get; private set; }

        /// <summary>Whether the pointer is over a pane, and not over the game.</summary>
        public static bool PointerIsOver => At(Pointer) != null;

        /// <summary>Whether the player can drag it.</summary>
        protected virtual bool CanMove => true;

        /// <summary>
        /// Whether there is something of it at a point, in device pixels from its corner. A pane made of
        /// more than one thing lets the world have what lies between them.
        /// </summary>
        protected virtual bool Covers(Vector2 at) => true;

        /// <summary>Where the keyboard begins in it; null for the first control as one reads them.</summary>
        public virtual Control Start => null;

        /// <summary>Where an arrow takes the keyboard from a control; null for the nearest one that way.</summary>
        public virtual Control Toward(Control from, int dx, int dy) => null;

        /// <summary>The keyboard stands on a control of it now.</summary>
        public virtual void Stood(Control on) { }

        /// <summary>The field that looks for something in it, which Escape empties before it closes the window; or null.</summary>
        public virtual LineEdit Finder => null;

        /// <summary>The player asks to close it, with a right-click or Escape.</summary>
        protected abstract void CloseByPlayer();

        /// <summary>The player let go of it at a new place, in client pixels.</summary>
        protected abstract void Moved(Compat.Point at);

        /// <summary>
        /// A right-click on a control of it, or null beside them all. False leaves it to what a right-click
        /// does to every pane, which is to close it.
        /// </summary>
        protected virtual bool RightClicked(Control on) => false;

        /// <summary>
        /// The player lets go, over a control of it or beside them all, of what they hold (<see cref="Hand"/>).
        /// False when it is not to be had here: then it goes back to where it was.
        /// </summary>
        protected virtual bool Dropped(Control on) => false;

        /// <summary>A mouse button went down outside of it.</summary>
        protected virtual void PressedElsewhere() { }

        /// <summary>The front pane that <paramref name="which"/> picks, or null.</summary>
        protected static T Front<T>(Predicate<T> which) where T : ShardPane =>
            Panes.FindLast(pane => pane is T it && which(it)) as T;

        /// <summary>The open panes, the front one first.</summary>
        public static IEnumerable<ShardPane> Open => Enumerable.Reverse(Panes);

        /// <summary>The controls the keyboard can stand on: what is on the screen and answers to a click.</summary>
        public IEnumerable<Control> Spots =>
            Controls.Where(c => c is LineEdit or BaseButton { Disabled: false } && c.IsVisibleInTree());

        /// <summary>Where a control of it is, in device pixels.</summary>
        public Rect2 Where(Control control)
        {
            Rect2 own = control.GetGlobalRect();
            return new Rect2(_picture.Position + own.Position, own.Size);
        }

        /// <summary>Where the keyboard presses a control of it, in device pixels: the middle, or a point that is of its shape.</summary>
        public Vector2 Pressed(Control control) =>
            control is IShaped shaped ? _picture.Position + control.GetGlobalTransform() * shaped.Inside : Where(control).GetCenter();

        /// <summary>The whole of it, in device pixels.</summary>
        public Rect2 Bounds => new(_picture.Position, _picture.Size);

        /// <summary>Closes it as the player would.</summary>
        public void Dismiss() => CloseByPlayer();

        /// <summary>The place that puts it in the middle of the client's window, in client pixels.</summary>
        protected Compat.Point Centred(Vector2I size)
        {
            Vector2 free = Screen - (Vector2) size / ClientToArt;
            return new Compat.Point((int) free.X / 2, (int) free.Y / 2);
        }

        /// <summary>How many panes of a kind are open.</summary>
        protected static int Count<T>() where T : ShardPane => Panes.FindAll(pane => pane is T).Count;

        /// <summary>Takes it off the screen without a word to the shard.</summary>
        public void Remove()
        {
            if (Gone)
                return;
            Gone = true;
            Panes.Remove(this);
            Removed();
            QueueFree();
        }

        /// <summary>
        /// A screen made up for <c>tools/dss_ui</c>, in device pixels and with the interface's scale: panes
        /// stand on it without a world behind them. Null in the game.
        /// </summary>
        internal static (Vector2 Size, float Scale)? Staged { get; set; }

        /// <summary>It is off the screen: what it holds on to is let go here, for its nodes live until the end of the frame.</summary>
        protected virtual void Removed() { }

        private static float Dpi => Math.Max(0.01f, Staged?.Scale ?? Client.Game?.DpiScale ?? 1f);
        private static int RenderScale(float dpi) => Math.Max(1, (int) MathF.Ceiling(dpi));

        private float _dpi = Dpi;

        /// <summary>
        /// The size of what the player sees, in client pixels. The client resizes its window behind the back
        /// of Godot's viewport, and either can be the smaller one.
        /// </summary>
        protected static Vector2 Screen => Staged is { } stage ? stage.Size / stage.Scale
            : new Vector2(Client.Game.ClientBounds.Width, Client.Game.ClientBounds.Height).Min(Client.Game.GetViewport().GetVisibleRect().Size / Dpi);

        /// <summary>What it looks like, for <c>tools/dss_ui</c>.</summary>
        internal Image Portrait() => _viewport.GetTexture().GetImage();

        /// <summary>What it is made of, its size in art pixels and their scale, for <see cref="GUO.Dss.Ui.LayoutCheck"/>.</summary>
        internal (Control Root, Vector2I Size, int Scale) Made => (_viewport.GetChild<Control>(0), Size, Scale);

        /// <summary>All that it says answers to the mouse, for <see cref="GUO.Dss.Ui.LayoutCheck"/>.</summary>
        internal IEnumerable<Control> Named => Controls;

        /// <summary>Art pixels to sub-viewport pixels, a whole number so that pixel art stays sharp before scaling to <see cref="_dpi"/>.</summary>
        protected int Scale { get; private set; } = RenderScale(Dpi);

        /// <summary>Client pixels to art pixels (1:1 now that <see cref="_picture"/> scales by <see cref="Dpi"/>).</summary>
        protected float ClientToArt => 1f;

        /// <summary>Re-applies the current UI scale to all open panes immediately.</summary>
        internal static void RescaleAll()
        {
            foreach (ShardPane pane in Panes.ToArray())
            {
                if (!pane.Gone)
                    pane.ApplyScale();
            }
        }

        private void ApplyScale()
        {
            float dpi = Dpi;
            int scale = RenderScale(dpi);
            _dpi = dpi;
            Scale = scale;
            _viewport.OversamplingOverride = scale;
            if (_viewport.GetChildCount() > 0 && _viewport.GetChild(0) is Control root)
                root.Scale = new Vector2(scale, scale);
            Resize(Size);
        }

        /// <summary>Maps a device-space position over <see cref="_picture"/> into <see cref="_viewport"/> coordinates.</summary>
        private Vector2 ToViewport(Vector2 device)
        {
            Vector2 local = device - _picture.Position;
            if (_picture.Size.X <= 0f || _picture.Size.Y <= 0f)
                return local;
            return new Vector2(
                local.X * (_viewport.Size.X / _picture.Size.X),
                local.Y * (_viewport.Size.Y / _picture.Size.Y));
        }

        /// <summary>Puts it on the screen, in front, around <paramref name="root"/>.</summary>
        protected void Show(Control root, Vector2I size, Compat.Point at)
        {
            Client.Game.AddChild(this);
            _viewport = new SubViewport
            {
                TransparentBg = true,
                Disable3D = true,
                HandleInputLocally = true,
                GuiEmbedSubwindows = true,
                CanvasItemDefaultTextureFilter = Viewport.DefaultCanvasItemTextureFilter.Nearest,
                OversamplingOverride = Scale, // letters are drawn at the size they are seen
            };
            AddChild(_viewport);
            root.Scale = new Vector2(Scale, Scale);
            root.Name = "DssPaneRoot"; // tools/dss_ui finds a pane's controls between this and its picture
            _viewport.AddChild(root);

            _layer = new CanvasLayer { Layer = LayerIndex };
            AddChild(_layer);
            _picture = new TextureRect
            {
                Name = "DssPanePicture",
                Texture = _viewport.GetTexture(),
                MouseFilter = Control.MouseFilterEnum.Ignore,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
            };
            _layer.AddChild(_picture);
            _at = at;
            Resize(size);
            // What is part of the screen lies under the windows from the start.
            Panes.Insert(Stays ? 0 : Panes.Count, this);
            Restack();
        }

        /// <summary>Gives it a size in art pixels.</summary>
        protected void Resize(Vector2I size)
        {
            Size = size;
            _viewport.Size = size * Scale;
            _picture.Size = ((Vector2) size * _dpi).Round();
            _picture.TextureFilter = MathF.Abs(_dpi - Scale) < 0.001f
                ? CanvasItem.TextureFilterEnum.Nearest
                : CanvasItem.TextureFilterEnum.Linear;
            MoveTo(_at);
        }

        /// <summary>Puts it at a place in client pixels, with a part of it always on the screen.</summary>
        protected void MoveTo(Compat.Point at)
        {
            const int Handle = 40;
            Vector2 screen = Screen;
            at.X = Math.Clamp(at.X, Math.Min(0, Handle - Size.X), Math.Max(0, (int) screen.X - Handle));
            at.Y = Math.Clamp(at.Y, Math.Min(0, Handle - Size.Y), Math.Max(0, (int) screen.Y - Handle));
            _at = at;
            _picture.Position = new Vector2(at.X, at.Y) * _dpi;
        }

        private static void Restack()
        {
            // Of layers with the same index Godot goes by the place each has under its own parent, which is the
            // same for all panes, so it has to be told which is over which.
            for (int i = 0; i < Panes.Count; i++)
            {
                ShardPane pane = Panes[i];
                pane.GetParent()?.MoveChild(pane, -1);
                RenderingServer.ViewportSetCanvasStacking(pane.GetViewport().GetViewportRid(), pane._layer.GetCanvas(), LayerIndex, i);
            }
        }

        public override void _Process(double delta)
        {
            // A lost connection leaves the world up until the player answers the box that says so.
            if (Staged == null && (!(Client.Game?.UO?.World?.InGame ?? false) || !NetClient.Socket.IsConnected))
            {
                Remove();
                return;
            }
            if (Staged == null && MathF.Abs(Dpi - _dpi) > 0.001f)
                ApplyScale();
        }

        // --- input ---------------------------------------------------------------------------

        /// <summary>The pane that has the pointer to itself: a button went down in it, and is not up yet.</summary>
        private static ShardPane Holder =>
            Held.GetValueOrDefault(MouseButton.Left) ?? Held.GetValueOrDefault(MouseButton.Right);

        /// <summary>Hands an event to the pane it is for. False when it is the game's.</summary>
        public static bool HandleInput(InputEvent e)
        {
            if (e is InputEventMouse mouse)
                Pointer = mouse.Position;
            if (Panes.Count == 0 && Held.Count == 0)
                return false;

            switch (e)
            {
                case InputEventScreenTouch touch:
                    using (var button = new InputEventMouseButton
                    {
                        ButtonIndex = MouseButton.Left,
                        Pressed = touch.Pressed,
                        Position = touch.Position,
                        GlobalPosition = touch.Position,
                    })
                        return HandleInput(button);
                case InputEventScreenDrag drag:
                    using (var motion = new InputEventMouseMotion
                    {
                        Position = drag.Position,
                        GlobalPosition = drag.Position,
                        Relative = drag.Relative,
                        ButtonMask = MouseButtonMask.Left,
                    })
                        return HandleInput(motion);
                case InputEventKey key:
                    return Panes.Count > 0 && HandleKey(key);
                case InputEventMouseMotion motion:
                    // What is in the hand goes over everything, and the game draws it over its own part.
                    ShardPane over = Hand.Full ? At(motion.Position) : Holder ?? At(motion.Position);
                    over?.Move(motion);
                    // The game keeps following the cursor, unless the pane holds it.
                    return Holder != null && !Hand.Full;
                case InputEventMouseButton { Pressed: true } press:
                    ShardPane hit = Holder ?? At(press.Position);
                    foreach (ShardPane other in Panes.ToArray())
                    {
                        if (other == hit)
                            continue;
                        other._viewport.GuiReleaseFocus();
                        other.PressedElsewhere();
                    }
                    Held[press.ButtonIndex] = hit;
                    hit?.Press(press);
                    return hit != null;
                case InputEventMouseButton release:
                    // A button that went down before there was a pane is the game's.
                    Held.Remove(release.ButtonIndex, out ShardPane held);
                    if (release.ButtonIndex == MouseButton.Left && Hand.Full && LetGo(release, held))
                        return true;
                    held?.Release(release);
                    return held != null;
                default:
                    return false;
            }
        }

        /// <summary>The player lets go of what they hold. False when that is the game's to see to.</summary>
        private static bool LetGo(InputEventMouseButton release, ShardPane from)
        {
            ShardPane onto = At(release.Position);
            // The control it was taken from is not pressed any more, wherever it goes.
            if (from is { Gone: false })
                from.Release(release);
            if (onto == null && Hand.Carried == null)
            {
                if (from == null)
                    return false;
                // The press was the pane's, so the game has none to match this with: the thing is put down for it.
                Hand.PutDownInTheWorld();
                return true;
            }
            if (onto == null || !onto.Dropped(onto.ControlAt(release.Position)))
                Hand.PutBack();
            Hand.Empty();
            if (from == null)
            {
                // The game saw the button go down, and must see it come up, but not what is under the pane.
                UIManager.OnMouseButtonUp(MouseButtonType.Left);
                Mouse.ButtonRelease(MouseButtonType.Left);
                Mouse.Refresh();
            }
            return true;
        }

        private static ShardPane At(Vector2 device) =>
            Panes.FindLast(pane => new Rect2(pane._picture.Position, pane._picture.Size).HasPoint(device) && pane.Covers(pane.ToViewport(device)));

        private static bool HandleKey(InputEventKey key)
        {
            ShardPane typing = Panes.FindLast(pane => pane._viewport.GuiGetFocusOwner() is LineEdit);
            if (key.Keycode == Key.Escape && key.Pressed)
            {
                // A target cursor is what Escape is for first, and the game sees to that.
                if (typing == null && Client.Game.UO.World.TargetManager.IsTargeting)
                    return false;
                if (typing != null)
                    typing._viewport.GuiReleaseFocus();
                else if (Hand.Full)
                {
                    Hand.PutBack();
                    Hand.Empty();
                }
                else if (Panes.FindLast(pane => !pane.Stays) is { } front)
                    front.CloseByPlayer();
                else
                    return false;
                return true;
            }
            typing?._viewport.PushInput(key, true);
            return typing != null;
        }

        private void Move(InputEventMouseMotion motion)
        {
            if (_dragFrom is Vector2 grip)
            {
                Vector2 to = (motion.Position - grip) / Dpi;
                MoveTo(new Compat.Point((int) to.X, (int) to.Y));
                return;
            }
            Push(motion);
        }

        /// <summary>Brings it in front of the others.</summary>
        protected void Raise()
        {
            Panes.Remove(this);
            Panes.Add(this);
            Restack();
        }

        /// <summary>Puts it under the others, where a part of the screen has its place (<see cref="Stays"/>).</summary>
        protected void Lower()
        {
            Panes.Remove(this);
            Panes.Insert(0, this);
            Restack();
        }

        private void Press(InputEventMouseButton press)
        {
            if (!Stays)
                Raise();
            if (press.ButtonIndex == MouseButton.Right)
                return;
            // Dropping an item picked up earlier (such as from AmountPane) happens on release: do not drag the window or press what lies underneath.
            if (press.ButtonIndex == MouseButton.Left && Hand.Full)
                return;
            if (press.ButtonIndex == MouseButton.Left && !OnControl(press.Position))
            {
                _viewport.GuiReleaseFocus();
                if (CanMove)
                    _dragFrom = press.Position - _picture.Position;
                return;
            }
            Push(press);
        }

        /// <summary>
        /// The control that answers to the mouse at a point, or null. The viewport's own hovered control
        /// is no help: it has none until the frame after the cursor first came in.
        /// </summary>
        private Control ControlAt(Vector2 device)
        {
            Vector2 at = ToViewport(device);
            return Controls.LastOrDefault(control => control.IsVisibleInTree() && control.MouseFilter != Control.MouseFilterEnum.Ignore
                && control.GetGlobalRect().HasPoint(at) && !ScrolledAway(control, at)
                && (control is not IShaped shaped || shaped.Covers(control.GetGlobalTransform().AffineInverse() * at)));
        }

        private bool OnControl(Vector2 device) => ControlAt(device) != null;

        /// <summary>The control under the pointer in the pane it is over, or null.</summary>
        public static Control Hovered =>
            At(Pointer) is { } pane ? pane._viewport.GuiGetHoveredControl() : null;

        /// <summary>Whether what a control is scrolled in does not show it at a point.</summary>
        private static bool ScrolledAway(Control control, Vector2 at)
        {
            for (Node held = control.GetParent(); held != null; held = held.GetParent())
                if (held is ScrollContainer scroll)
                    return control is not ScrollBar && !scroll.GetGlobalRect().HasPoint(at);
            return false;
        }

        private void Release(InputEventMouseButton release)
        {
            if (Gone)
                return;
            if (release.ButtonIndex is not (MouseButton.Left or MouseButton.Right))
            {
                Push(release);
                return;
            }
            if (_dragFrom != null)
            {
                _dragFrom = null;
                Moved(_at);
            }
            else if (release.ButtonIndex == MouseButton.Left)
            {
                Push(release);
            }
            else if (At(release.Position) == this && !RightClicked(ControlAt(release.Position)))
            {
                CloseByPlayer();
            }
        }

        private void Push(InputEventMouse e)
        {
            using var routed = (InputEventMouse) e.Duplicate();
            routed.Position = ToViewport(e.Position);
            routed.GlobalPosition = routed.Position;
            _viewport.PushInput(routed, true);
        }
    }
}
