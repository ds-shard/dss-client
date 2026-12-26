// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GUO.Network;

namespace GUO.Notatree.ShardUi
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
        private static ShardPane _pressed;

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

        /// <summary>Whether the player can drag it.</summary>
        protected virtual bool CanMove => true;

        /// <summary>Where the keyboard begins in it; null for the first control as one reads them.</summary>
        public virtual Control Start => null;

        /// <summary>Where an arrow takes the keyboard from a control; null for the nearest one that way.</summary>
        public virtual Control Toward(Control from, int dx, int dy) => null;

        /// <summary>The keyboard stands on a control of it now.</summary>
        public virtual void Stood(Control on) { }

        /// <summary>The player asks to close it, with a right-click or Escape.</summary>
        protected abstract void CloseByPlayer();

        /// <summary>The player let go of it at a new place, in client pixels.</summary>
        protected abstract void Moved(Compat.Point at);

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

        /// <summary>The whole of it, in device pixels.</summary>
        public Rect2 Bounds => new(_picture.Position, _picture.Size);

        /// <summary>Closes it as the player would.</summary>
        public void Dismiss() => CloseByPlayer();

        /// <summary>The place that puts it in the middle of the client's window, in client pixels.</summary>
        protected Compat.Point Centred(Vector2I size)
        {
            Compat.Rectangle screen = Client.Game.ClientBounds;
            Vector2 free = new Vector2(screen.Width, screen.Height) - (Vector2) size / ClientToArt;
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
            if (_pressed == this)
                _pressed = null;
            QueueFree();
        }

        private static float Dpi => Math.Max(0.01f, Client.Game?.DpiScale ?? 1f);

        /// <summary>Art pixels to device pixels, a whole number so that the pixel art stays square.</summary>
        protected int Scale { get; } = Math.Max(1, (int) Math.Round(Dpi));

        /// <summary>Client pixels to art pixels.</summary>
        protected float ClientToArt => Dpi / Scale;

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
            _viewport.AddChild(root);

            _layer = new CanvasLayer { Layer = LayerIndex };
            AddChild(_layer);
            _picture = new TextureRect
            {
                Texture = _viewport.GetTexture(),
                MouseFilter = Control.MouseFilterEnum.Ignore,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            };
            _layer.AddChild(_picture);
            _at = at;
            Resize(size);
            Panes.Add(this);
            Restack();
        }

        /// <summary>Gives it a size in art pixels.</summary>
        protected void Resize(Vector2I size)
        {
            Size = size;
            _viewport.Size = size * Scale;
            _picture.Size = size * Scale;
            MoveTo(_at);
        }

        /// <summary>Puts it at a place in client pixels, with a part of it always on the screen.</summary>
        protected void MoveTo(Compat.Point at)
        {
            const int Handle = 40;
            Compat.Rectangle screen = Client.Game.ClientBounds;
            float art = Scale / Dpi;
            at.X = Math.Clamp(at.X, Math.Min(0, Handle - (int) (Size.X * art)), Math.Max(0, screen.Width - Handle));
            at.Y = Math.Clamp(at.Y, Math.Min(0, Handle - (int) (Size.Y * art)), Math.Max(0, screen.Height - Handle));
            _at = at;
            _picture.Position = new Vector2(at.X, at.Y) * Dpi;
        }

        private static void Restack()
        {
            // Layers of the same index are drawn in tree order.
            foreach (ShardPane pane in Panes)
                pane.GetParent()?.MoveChild(pane, -1);
        }

        public override void _Process(double delta)
        {
            // A lost connection leaves the world up until the player answers the box that says so.
            if (!(Client.Game?.UO?.World?.InGame ?? false) || !NetClient.Socket.IsConnected)
                Remove();
        }

        // --- input ---------------------------------------------------------------------------

        /// <summary>Hands an event to the pane it is for. False when it is the game's.</summary>
        public static bool HandleInput(InputEvent e)
        {
            if (Panes.Count == 0)
                return false;

            switch (e)
            {
                case InputEventKey key:
                    return HandleKey(key);
                case InputEventMouseMotion motion:
                    ShardPane over = _pressed ?? At(motion.Position);
                    over?.Move(motion);
                    // The game keeps following the cursor, unless the pane holds it.
                    return _pressed != null;
                case InputEventMouseButton { Pressed: true } press:
                    ShardPane hit = _pressed ?? At(press.Position);
                    foreach (ShardPane other in Panes.ToArray())
                    {
                        if (other == hit)
                            continue;
                        other._viewport.GuiReleaseFocus();
                        other.PressedElsewhere();
                    }
                    hit?.Press(press);
                    return hit != null;
                case InputEventMouseButton release:
                    // The wheel holds no pane. Yet the viewport must hear that its notch is over: until then
                    // it gives every click to the control the wheel was turned on.
                    ShardPane held = _pressed ?? (release.ButtonIndex is MouseButton.Left or MouseButton.Right ? null : At(release.Position));
                    held?.Release(release);
                    return held != null;
                default:
                    return false;
            }
        }

        private static ShardPane At(Vector2 device) =>
            Panes.FindLast(pane => new Rect2(pane._picture.Position, pane._picture.Size).HasPoint(device));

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
                else
                    Panes[^1].CloseByPlayer();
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

        private void Press(InputEventMouseButton press)
        {
            Panes.Remove(this);
            Panes.Add(this);
            Restack();
            if (press.ButtonIndex is MouseButton.Left or MouseButton.Right)
                _pressed = this;
            if (press.ButtonIndex == MouseButton.Right)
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
        /// Whether a control that answers to the mouse is there. The viewport's own hovered control
        /// is no help: it has none until the frame after the cursor first came in.
        /// </summary>
        private bool OnControl(Vector2 device)
        {
            Vector2 at = device - _picture.Position;
            foreach (Control control in Controls)
                if (control.IsVisibleInTree() && control.MouseFilter != Control.MouseFilterEnum.Ignore && control.GetGlobalRect().HasPoint(at)
                    && !ScrolledAway(control, at))
                    return true;
            return false;
        }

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
            if (release.ButtonIndex is not (MouseButton.Left or MouseButton.Right))
            {
                Push(release);
                return;
            }
            _pressed = null;
            if (_dragFrom != null)
            {
                _dragFrom = null;
                Moved(_at);
            }
            else if (release.ButtonIndex == MouseButton.Left)
            {
                Push(release);
            }
            else if (At(release.Position) == this)
            {
                CloseByPlayer();
            }
        }

        private void Push(InputEventMouse e)
        {
            using var routed = (InputEventMouse) e.Duplicate();
            routed.Position = e.Position - _picture.Position;
            routed.GlobalPosition = routed.Position;
            _viewport.PushInput(routed, true);
        }
    }
}
