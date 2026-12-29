// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using GUO.Game;
using GUO.Game.Managers;
using GUO.Game.Scenes;
using GUO.Game.UI.Gumps;

namespace GUO.Dss.Ui
{
    /// <summary>
    /// Puts our own windows in the place of the client's. Every window of the client's comes to the screen
    /// through <c>UIManager.Add</c>, whoever asked for it (a key, the bar at the top, a macro, the shard), so
    /// that is where it is asked what is to open instead.
    /// </summary>
    internal static class ClassicWindows
    {
        /// <summary>How long after entering the world (or asking for a classic window) auto-opened gumps stay suppressed, in milliseconds.</summary>
        private const ulong ComesWithin = 8000;

        /// <summary>
        /// The windows of ours that are no page of the panel. Each is asked whether it opens in the place of
        /// the client's, and does so when it says yes.
        /// </summary>
        private static readonly Func<Gump, bool>[] Others = { ContainerWindow.Instead, ShopWindow.Instead, TradeWindow.Instead };

        private static Scene _scene;
        private static ulong _entered, _until;
        private static PanelPage _asked;

        /// <summary>Whether the client's window is not to be: ours opened. The caller throws it away unseen.</summary>
        public static bool Replace(Gump gump)
        {
            ulong now = Godot.Time.GetTicksMsec();
            if (Client.Game.Scene != _scene)
                (_scene, _entered) = (Client.Game.Scene, now);
            if (!GamePanel.On || _scene is not GameScene || gump is null or { IsDisposed: true })
                return false;

            if (PanelBook.Pages.FirstOrDefault(page => page.Ready && page.Takes(gump)) is { } taker)
            {
                if (_asked == taker && now < _until)
                {
                    _asked = null;
                    return false;
                }
                // A character comes into the world with the windows it had, and with its paperdoll: the client
                // asks for them, not the player. The panel waits for its key.
                if (now - _entered > ComesWithin && !ContainerWindow.Suppress(gump))
                    GamePanel.Open(taker.Id);
                return true;
            }
            return Others.Any(instead => instead(gump));
        }

        /// <summary>The player asks for the client's own window in spite of a page of ours.</summary>
        public static void Open(PanelPage page)
        {
            if (Client.Game?.UO?.World is not { InGame: true } world)
                return;
            GamePanel.Shut(page.Id); // it would lie over the window
            (_asked, _until) = (page, Godot.Time.GetTicksMsec() + ComesWithin);
            page.OpenClassic(world);
        }

        /// <summary>The first open window of the client's of a kind, or null.</summary>
        public static T Find<T>() where T : Gump
        {
            for (LinkedListNode<Gump> node = UIManager.Gumps.First; node != null; node = node.Next)
                if (node.Value is T { IsDisposed: false } found)
                    return found;
            return null;
        }
    }
}
