// SPDX-License-Identifier: AGPL-3.0-or-later

using System;

namespace GUO.Dss.Keys
{
    /// <summary>
    /// When the ring of the keyboard is seen (<see cref="WindowKeys"/>): from the first key that goes about in a
    /// window until the player turns to the mouse, as a web page does with <c>:focus-visible</c>. The
    /// keyboard's place in the window is kept all the while.
    /// </summary>
    internal sealed class RingModel
    {
        /// <summary>How far the mouse goes before it was meant to, in client pixels: a knock on the table is less.</summary>
        public const float Meant = 6;

        private float _moved;

        public bool Seen { get; private set; }

        /// <summary>A key that goes about, or presses what the ring is on. False when it only brings the ring: the player has to see what it is on first.</summary>
        public bool Key()
        {
            bool seen = Seen;
            Seen = true;
            _moved = 0;
            return seen;
        }

        /// <summary>The player moved the mouse so far.</summary>
        public void Mouse(float far)
        {
            if (Seen && (_moved += MathF.Abs(far)) >= Meant)
                Hide();
        }

        public void Hide()
        {
            Seen = false;
            _moved = 0;
        }
    }
}
