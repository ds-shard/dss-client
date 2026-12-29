// SPDX-License-Identifier: AGPL-3.0-or-later

namespace GUO.Dss.Keys
{
    /// <summary>
    /// Decides when <c>Space</c> should pass through the dss keyboard layer to GUO's UOHD jump handler
    /// instead of cycling windows (<see cref="KeyAction.Windows"/>). Pure: no engine, so
    /// <c>tools/dss_tests</c> checks it.
    /// </summary>
    internal static class JumpKeyModel
    {
        /// <summary>
        /// True only when UOHD jump can safely claim <c>Space</c>: negotiated UOHD framing and world view,
        /// in game, not flying, no active target cursor, no modal or window-key focus, chat closed, not
        /// typing in another window, no modifiers or macro on Space, and Space still mapped to
        /// <see cref="KeyAction.Windows"/>.
        /// </summary>
        public static bool ShouldPassSpaceToJump(
            bool usesUohdProtocol,
            bool uohdWorldAvailable,
            bool inGame,
            bool flightActive,
            bool isTargeting,
            bool isModalOpen,
            bool chatActive,
            bool typingInWindow,
            bool hasModifiers,
            bool hasMacro,
            bool windowKeysActive,
            KeyAction mappedAction) =>
            usesUohdProtocol
            && uohdWorldAvailable
            && inGame
            && !flightActive
            && !isTargeting
            && !isModalOpen
            && !chatActive
            && !typingInWindow
            && !hasModifiers
            && !hasMacro
            && !windowKeysActive
            && mappedAction == KeyAction.Windows;
    }
}
