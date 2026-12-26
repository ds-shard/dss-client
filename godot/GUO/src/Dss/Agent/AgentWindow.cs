// SPDX-License-Identifier: AGPL-3.0-or-later

using Godot;

namespace GUO.Dss.Agent
{
    /// <summary>
    /// The game window as the agent sees it. It replaces the old ClassicUO client's <c>HeadlessWindow</c>
    /// (SDL) and <c>HeadlessDisplay</c> (SDL's offscreen driver). Under Godot,
    /// <c>--headless</c> picks the headless display server, so there is no window at all. A
    /// windowed client "hides" by minimising.
    /// </summary>
    internal static class AgentWindow
    {
        /// <summary>No display at all: the client runs under <c>godot --headless</c>.</summary>
        public static bool NoDisplay => DisplayServer.GetName() == "headless";

        /// <summary>
        /// Nothing is drawn on screen, so the renderer will not keep the map around the player
        /// resident. <c>MapResidency</c> then loads it itself.
        /// </summary>
        public static bool IsHidden =>
            NoDisplay || DisplayServer.WindowGetMode() == DisplayServer.WindowMode.Minimized;

        /// <summary>Restores the window. Call it on the game thread.</summary>
        public static void Show()
        {
            if (NoDisplay)
            {
                return;
            }

            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
            DisplayServer.WindowMoveToForeground();
        }

        /// <summary>Minimises the window. Call it on the game thread.</summary>
        public static void Hide()
        {
            if (NoDisplay)
            {
                return;
            }

            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Minimized);
        }
    }
}
