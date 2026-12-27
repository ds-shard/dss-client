// SPDX-License-Identifier: AGPL-3.0-or-later

using Godot;

namespace GUO.Dss.Hud
{
    /// <summary>Tells a drag from a click, for a control whose thing can be taken to the bar of keys.</summary>
    internal sealed class DragStart
    {
        /// <summary>How far the pointer goes with the button down before it is a drag, in device pixels, as in <c>ItemCell</c>.</summary>
        private const float From = 5f;

        private Vector2? _from;

        /// <summary>Whether the button that is down, or that just came up, dragged: then it does not click.</summary>
        public bool Dragged { get; private set; }

        /// <summary>Reads what the control is told. True once, when a drag begins.</summary>
        public bool Begins(InputEvent e)
        {
            switch (e)
            {
                case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } press:
                    (_from, Dragged) = (press.Position, false);
                    return false;
                case InputEventMouseButton { ButtonIndex: MouseButton.Left }:
                    _from = null;
                    return false;
                case InputEventMouseMotion motion when _from is Vector2 from && motion.Position.DistanceTo(from) >= From:
                    (_from, Dragged) = (null, true);
                    return true;
                default:
                    return false;
            }
        }
    }
}
