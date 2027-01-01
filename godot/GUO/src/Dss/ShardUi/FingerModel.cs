// SPDX-License-Identifier: AGPL-3.0-or-later

using System;

namespace GUO.Dss.ShardUi
{
    /// <summary>What a finger on one of our windows is doing.</summary>
    internal enum Touching
    {
        /// <summary>No finger is there, or what it did is done.</summary>
        None,
        /// <summary>It rests, and may yet become any of the others.</summary>
        Resting,
        /// <summary>It is the left button of a mouse, held down.</summary>
        Pressing,
        /// <summary>It moves a list.</summary>
        Scrolling,
    }

    /// <summary>
    /// Tells a tap, a long press, a list that is pushed along and a thing that is dragged from each other. A mouse
    /// has a button and a wheel for that, and a finger has none. Pure: no Godot, so <c>tools/dss_tests</c> checks it.
    /// </summary>
    internal sealed class FingerModel
    {
        /// <summary>How far a finger rolls while it means to stay, in client pixels.</summary>
        public const float Rolls = 10;

        /// <summary>How long it rests before that is a long press, in seconds.</summary>
        public const float Long = 0.5f;

        /// <summary>How far beside a button a finger still means it, in client pixels.</summary>
        public const float Beside = 9;

        private (float X, float Y) _from;
        private bool _scrolls;

        public Touching Now { get; private set; }

        /// <param name="waits">Whether it is on something that a long press, a tap or a push would each do another thing to. Anything else is dragged from the start.</param>
        /// <param name="scrolls">Whether it is on a list that is longer than its window.</param>
        public void Down(float x, float y, bool waits, bool scrolls)
        {
            _from = (x, y);
            _scrolls = scrolls;
            Now = waits || scrolls ? Touching.Resting : Touching.Pressing;
        }

        /// <summary>It is at another place. What it does from now on.</summary>
        public Touching Move(float x, float y)
        {
            float dx = MathF.Abs(x - _from.X), dy = MathF.Abs(y - _from.Y);
            if (Now == Touching.Resting && MathF.Max(dx, dy) > Rolls)
                Now = _scrolls && dy >= dx ? Touching.Scrolling : Touching.Pressing; // sideways it takes the thing out of the list
            return Now;
        }

        /// <summary>It has rested for <see cref="Long"/>. True when that is a long press, and then it does nothing more.</summary>
        public bool Held()
        {
            if (Now != Touching.Resting)
                return false;
            Now = Touching.None;
            return true;
        }

        /// <summary>It is gone. True when it was a tap.</summary>
        public bool Up()
        {
            bool tap = Now == Touching.Resting;
            Now = Touching.None;
            return tap;
        }

        /// <summary>
        /// Whether our windows suit a screen that is touched: as large as a tablet's, and with room for a page. On a
        /// telephone their buttons would be a third of a finger.
        /// </summary>
        /// <param name="wide">How wide the screen is, in its own pixels.</param>
        /// <param name="dpi">How many of those there are in an inch.</param>
        /// <param name="scale">How many of them a pixel of the client takes.</param>
        public static bool Suits(float wide, float high, float dpi, float scale) =>
            MathF.Min(wide, high) / MathF.Max(1, dpi) >= 3.75f && wide / scale >= 840 && high / scale >= 480;
    }
}
