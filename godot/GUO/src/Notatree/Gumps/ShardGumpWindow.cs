// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using Godot;
using GUO.Game.Managers;
using GUO.Input.Touch;
using GUO.Notatree.Text;
using GUO.UI.Authoring;

namespace GUO.Notatree.Gumps
{
    /// <summary>
    /// One shard gump on the screen, in the frame the shard gave it, with the manners of a classic
    /// gump: the player drags it by any part that is not a control, a right-click closes it, and the
    /// world goes on around it. Several can be open; the last one touched is in front.
    /// </summary>
    /// <remarks>
    /// GameController takes every event before Godot's own controls see it, so the window is a
    /// <see cref="SubViewport"/> that is handed its events (<see cref="HandleInput"/>), as GUO's
    /// <c>ModernGump</c> is. It is drawn over the classic gumps and the orbs, below GUO's cards.
    /// </remarks>
    internal sealed partial class ShardGumpWindow : Node
    {
        private const int LayerIndex = 65;

        private static readonly List<ShardGumpWindow> Windows = new();
        private static ShardGumpWindow _pressed;

        private readonly ShardGump _gump;
        private readonly Action<GumpReply> _reply;
        private SubViewport _viewport;
        private CanvasLayer _layer;
        private TextureRect _picture;
        private AuthoredGumpView _view;
        private Compat.Point _at;
        private Vector2? _dragFrom;
        private bool _closed;

        public uint Sender { get; }
        public uint GumpId { get; }

        private ShardGumpWindow(uint sender, uint gumpId, ShardGump gump, Action<GumpReply> reply)
        {
            (Sender, GumpId, _gump, _reply) = (sender, gumpId, gump, reply);
        }

        /// <summary>Opens a gump at a place on the screen. The one it replaces goes without an answer.</summary>
        public static void Open(uint sender, uint gumpId, int x, int y, ShardGump gump, Func<int, Texture2D> art, Action<GumpReply> reply)
        {
            Dismiss(sender, gumpId);
            var window = new ShardGumpWindow(sender, gumpId, gump, reply) { Name = "NotatreeShardGump", _at = new Compat.Point(x, y) };
            Client.Game.AddChild(window);
            window.Build(art);
            Windows.Add(window);
            Restack();
        }

        /// <summary>The front window of a gump id, or null.</summary>
        public static ShardGumpWindow Find(uint gumpId) => Windows.FindLast(w => w.GumpId == gumpId);

        /// <summary>Takes a gump off the screen without an answer.</summary>
        public static void Dismiss(uint sender, uint gumpId) =>
            Windows.Find(w => w.Sender == sender && w.GumpId == gumpId)?.Remove();

        /// <summary>Answers the shard and closes.</summary>
        public void Answer(GumpReply reply)
        {
            if (_closed)
                return;
            Remove();
            _reply(reply);
        }

        public void Remove()
        {
            if (_closed)
                return;
            _closed = true;
            Windows.Remove(this);
            if (_pressed == this)
                _pressed = null;
            QueueFree();
        }

        private static float Dpi => Math.Max(0.01f, Client.Game?.DpiScale ?? 1f);

        /// <summary>Art pixels to device pixels, a whole number so that the pixel art stays square.</summary>
        private int Scale { get; } = Math.Max(1, (int) Math.Round(Dpi));

        private GumpDocument Document => _gump.Document;

        private void Build(Func<int, Texture2D> art)
        {
            var size = new Vector2I(Document.Width * Scale, Document.Height * Scale);
            _viewport = new SubViewport
            {
                Size = size,
                TransparentBg = true,
                Disable3D = true,
                HandleInputLocally = true,
                GuiEmbedSubwindows = true,
                CanvasItemDefaultTextureFilter = Viewport.DefaultCanvasItemTextureFilter.Nearest,
            };
            AddChild(_viewport);
            var root = new Control { Theme = UoTheme.Theme, Scale = new Vector2(Scale, Scale), MouseFilter = Control.MouseFilterEnum.Ignore };
            _viewport.AddChild(root);
            _view = new AuthoredGumpView();
            root.AddChild(_view);
            _view.Build(Document, art);
            Style(art);
            _view.Reply += Answer;

            _layer = new CanvasLayer { Layer = LayerIndex };
            AddChild(_layer);
            _picture = new TextureRect
            {
                Texture = _viewport.GetTexture(),
                Size = size,
                MouseFilter = Control.MouseFilterEnum.Ignore,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            };
            _layer.AddChild(_picture);
            MoveTo(_at);
        }

        /// <summary>What the view does not know of a classic gump: its own switches, bare text, see-through panes.</summary>
        private void Style(Func<int, Texture2D> art)
        {
            int size = PlayerFont.GumpSize(ShardGump.FontSize);
            foreach (GumpElement e in Document.Elements)
            {
                if (!_view.Elements.TryGetValue(e.Id, out Control control))
                    continue;

                if (_gump.Faded.Contains(e.Id))
                    control.Modulate = new Color(1, 1, 1, 0.5f);
                switch (control)
                {
                    case Panel pane when _gump.Shades.Contains(e.Id):
                        pane.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = new Color(0, 0, 0, 0.5f) });
                        break;
                    case CheckBox box:
                        foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
                            box.AddThemeStyleboxOverride(state, new StyleBoxEmpty());
                        foreach (string icon in new[] { "unchecked", "radio_unchecked" })
                            box.AddThemeIconOverride(icon, art(e.Graphic));
                        foreach (string icon in new[] { "checked", "radio_checked" })
                            box.AddThemeIconOverride(icon, art(e.GraphicDown));
                        box.Size = new Vector2(e.Width, e.Height);
                        break;
                    case BaseButton button:
                        // Keys belong to the game, not to a button that was once clicked.
                        button.FocusMode = Control.FocusModeEnum.None;
                        break;
                    case Label label:
                        label.VerticalAlignment = VerticalAlignment.Top;
                        label.ClipText = ShardGump.IsCropped(e);
                        label.AddThemeFontSizeOverride("font_size", size);
                        break;
                    case RichTextLabel html:
                        html.AddThemeColorOverride("default_color", Color.FromString(e.Color, Colors.White));
                        html.AddThemeFontSizeOverride("normal_font_size", size);
                        html.ScrollActive = _gump.Scrolled.Contains(e.Id);
                        html.HorizontalAlignment = _gump.Centred.Contains(e.Id) ? HorizontalAlignment.Center : HorizontalAlignment.Left;
                        if (!html.ScrollActive)
                            html.MouseFilter = Control.MouseFilterEnum.Ignore;
                        break;
                    case LineEdit entry:
                        // It lies on the shard's own frame (usually resizepic 0x0BB8): no second box.
                        entry.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
                        entry.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
                        entry.AddThemeFontSizeOverride("font_size", size);
                        break;
                }
            }
        }

        /// <summary>Puts the window at a place in client pixels, with a part of it always on the screen.</summary>
        private void MoveTo(Compat.Point at)
        {
            const int Handle = 40;
            Compat.Rectangle screen = Client.Game.ClientBounds;
            float art = Scale / Dpi;
            at.X = Math.Clamp(at.X, Math.Min(0, Handle - (int) (Document.Width * art)), Math.Max(0, screen.Width - Handle));
            at.Y = Math.Clamp(at.Y, Math.Min(0, Handle - (int) (Document.Height * art)), Math.Max(0, screen.Height - Handle));
            _at = at;
            _picture.Position = new Vector2(at.X, at.Y) * Dpi;
        }

        private static void Restack()
        {
            // Layers of the same index are drawn in tree order.
            foreach (ShardGumpWindow window in Windows)
                window.MoveToFront();
        }

        private void MoveToFront() => GetParent()?.MoveChild(this, -1);

        public override void _Process(double delta)
        {
            if (!(Client.Game?.UO?.World?.InGame ?? false))
                Remove();
        }

        // --- input ---------------------------------------------------------------------------

        /// <summary>Hands an event to the window it is for. False when it is the game's.</summary>
        public static bool HandleInput(InputEvent e)
        {
            if (Windows.Count == 0)
                return false;

            switch (e)
            {
                case InputEventKey key:
                    return HandleKey(key);
                case InputEventMouseMotion motion:
                    ShardGumpWindow over = _pressed ?? At(motion.Position);
                    over?.Move(motion);
                    // The game keeps following the cursor, unless the window holds it.
                    return _pressed != null;
                case InputEventMouseButton { Pressed: true } press:
                    ShardGumpWindow hit = _pressed ?? At(press.Position);
                    foreach (ShardGumpWindow other in Windows)
                        if (other != hit)
                            other._viewport.GuiReleaseFocus();
                    hit?.Press(press);
                    return hit != null;
                case InputEventMouseButton release:
                    ShardGumpWindow held = _pressed;
                    held?.Release(release);
                    return held != null;
                default:
                    return false;
            }
        }

        private static ShardGumpWindow At(Vector2 device) =>
            Windows.FindLast(w => new Rect2(w._picture.Position, w._picture.Size).HasPoint(device));

        private static bool HandleKey(InputEventKey key)
        {
            ShardGumpWindow typing = Windows.FindLast(w => w._viewport.GuiGetFocusOwner() is LineEdit);
            if (key.Keycode == Key.Escape && key.Pressed)
            {
                if (typing != null)
                    typing._viewport.GuiReleaseFocus();
                else
                    Windows[^1].CloseByPlayer();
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
            Windows.Remove(this);
            Windows.Add(this);
            Restack();
            if (press.ButtonIndex is MouseButton.Left or MouseButton.Right)
                _pressed = this;
            if (press.ButtonIndex == MouseButton.Right)
                return;
            if (press.ButtonIndex == MouseButton.Left && !OnControl(press.Position))
            {
                _viewport.GuiReleaseFocus();
                if (_gump.CanMove)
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
            foreach (Control control in _view.Elements.Values)
                if (control.IsVisibleInTree() && control.MouseFilter != Control.MouseFilterEnum.Ignore && control.GetGlobalRect().HasPoint(at))
                    return true;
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
                UIManager.SavePosition(GumpId, _at);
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

        private void CloseByPlayer()
        {
            if (_gump.CanClose)
                Answer(new GumpReply(ShardGump.CloseReply, Array.Empty<uint>(), Array.Empty<Tuple<ushort, string>>()));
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
