// SPDX-License-Identifier: AGPL-3.0-or-later

namespace GUO.Dss.Keys
{
    /// <summary>What a button of a pad does in our windows.</summary>
    internal enum PadDeed { None, Up, Down, Left, Right, Press, Back, PageBefore, PageAfter, ScrollUp, ScrollDown, Actions, NextWindow }

    /// <summary>
    /// The buttons of a pad in the client's own windows (<see cref="PadKeys"/>), which is what is printed on them,
    /// whatever the player bound them to in the world. Pure: no Godot, so <c>tools/dss_tests</c> checks it.
    /// </summary>
    internal static class PadModel
    {
        /// <summary>How long an arrow is held before it goes on by itself, and then from one step to the next, in milliseconds.</summary>
        private const ulong First = 350, Every = 110;

        /// <param name="button">The printed button, by its name in Godot.</param>
        /// <param name="inWindow">Whether the pad is in one of our windows.</param>
        /// <param name="inPanel">Whether that is the panel, which has pages to turn.</param>
        /// <param name="anyWindow">Whether one is open.</param>
        /// <returns>None leaves the button to the game.</returns>
        public static PadDeed Of(string button, bool inWindow, bool inPanel, bool anyWindow) => button switch
        {
            "Back" => anyWindow ? PadDeed.NextWindow : PadDeed.None,
            _ when !inWindow => PadDeed.None,
            "DpadUp" => PadDeed.Up,
            "DpadDown" => PadDeed.Down,
            "DpadLeft" => PadDeed.Left,
            "DpadRight" => PadDeed.Right,
            "A" => PadDeed.Press,
            "B" => PadDeed.Back,
            "Y" => PadDeed.Actions,
            "LeftShoulder" => inPanel ? PadDeed.PageBefore : PadDeed.ScrollUp,
            "RightShoulder" => inPanel ? PadDeed.PageAfter : PadDeed.ScrollDown,
            _ => PadDeed.None,
        };

        /// <summary>Whether a button goes on doing what it does while it is held.</summary>
        public static bool Repeats(PadDeed deed) => deed is PadDeed.Up or PadDeed.Down or PadDeed.Left or PadDeed.Right or PadDeed.ScrollUp or PadDeed.ScrollDown;

        /// <summary>When a button that was pressed at <paramref name="at"/> does it again, having done it <paramref name="times"/> times.</summary>
        public static ulong Again(ulong at, int times) => at + First + (ulong) (times - 1) * Every;

        /// <summary>
        /// Which button does what a page says of a key, for the line at its foot; None for a key that no button
        /// stands for, and then nothing is said of it.
        /// </summary>
        public static PadDeed Stands(string key) => key switch
        {
            "Enter" or "Clique/Enter" or "E" => PadDeed.Press,
            "Esc" => PadDeed.Back,
            "F" => PadDeed.Actions,
            "Ctrl+Tab" => PadDeed.PageAfter,
            _ => PadDeed.None,
        };

        /// <summary>The two buttons at the shoulders, as they are printed on a family of pads.</summary>
        public static string Shoulders(string family) => family switch
        {
            "PlayStation" or "SteamDeck" => "L1 R1",
            "Nintendo" => "L R",
            _ => "LB RB",
        };
    }
}
