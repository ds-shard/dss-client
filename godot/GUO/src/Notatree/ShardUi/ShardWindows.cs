// SPDX-License-Identifier: AGPL-3.0-or-later

using Godot;
using GUO.Game;
using GUO.Input.Touch;
using GUO.IO;
using GUO.Network;
using GUO.Notatree.Agent;
using GUO.Notatree.Capabilities;
using GUO.Utility.Logging;

namespace GUO.Notatree.ShardUi
{
    /// <summary>
    /// The windows the shard draws (#40): hands what it says to the window it is about. On unless the
    /// player says no: <c>--no-shard-windows</c> after <c>--</c>, or <c>NOTATREE_SHARD_WINDOWS=0</c>.
    /// </summary>
    /// <remarks>
    /// When it is off the client does not announce <c>ui_tree</c>, and the shard says in text what a
    /// window would show. So it is off by default under <c>--agent</c>, which reads that text, and on a
    /// touch screen, whose events do not reach <see cref="ShardPane"/>.
    /// </remarks>
    internal static class ShardWindows
    {
        private static bool? _enabled;

        /// <summary>Whether to announce the bit. Read once, at the first connection.</summary>
        public static bool Enabled => _enabled ??= !TouchInput.Enabled && PlayerOption.Read(
            OS.GetCmdlineUserArgs(),
            "shard-windows",
            System.Environment.GetEnvironmentVariable("NOTATREE_SHARD_WINDOWS"),
            byDefault: !AgentOptions.Enabled);

        /// <summary>
        /// Handles an update, from the hook in <c>PacketHandlers</c>. Without the negotiated bit it
        /// does nothing, like any unknown subcommand.
        /// </summary>
        public static void OnUpdate(World world, ref StackDataReader p)
        {
            if (!CapabilityHandshake.Has(Capability.UiTree))
            {
                Log.Warn("Ignored a shard window: the server never accepted ui_tree");
                return;
            }

            UiUpdate update = UiWire.Read(ref p);
            if (update == null)
            {
                Log.Warn("Ignored a malformed shard window");
                return;
            }

            if (world?.Player == null)
                return;

            ShardWindow window = ShardWindow.Find(update.Window);
            switch (update.Op)
            {
                case UiOp.Open when UiTree.Open(update.Root) is { } tree:
                    ShardWindow.Open(update.Window, update.Title, tree, Send);
                    break;
                case UiOp.Open:
                    Log.Warn($"Refused shard window {update.Window}: it breaks a limit");
                    window?.Remove();
                    Send(UiWire.CloseEvent(update.Window));
                    break;
                case UiOp.Change when window != null && !window.Apply(update.Changes):
                    Log.Warn($"Closed shard window {update.Window}: a change does not fit it");
                    window.Close();
                    break;
                case UiOp.Close:
                    window?.Remove();
                    break;
            }
        }

        private static void Send(byte[] packet) => NetClient.Socket.Send(packet);
    }
}
