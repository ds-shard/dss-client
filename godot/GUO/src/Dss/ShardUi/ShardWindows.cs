// SPDX-License-Identifier: AGPL-3.0-or-later

using Godot;
using GUO.Game;
using GUO.Input.Touch;
using GUO.IO;
using GUO.Network;
using GUO.Dss.Agent;
using GUO.Dss.Capabilities;
using GUO.Dss.Ui;
using GUO.Utility.Logging;

namespace GUO.Dss.ShardUi
{
    /// <summary>
    /// The windows the shard draws (#40): hands what it says to the window it is about. On unless the
    /// player says no: <c>--no-shard-windows</c> after <c>--</c>, or <c>DSS_SHARD_WINDOWS=0</c>.
    /// </summary>
    /// <remarks>
    /// When it is off the client does not announce <c>ui_tree</c>, and the shard says in text what a
    /// window would show. So it is off by default under <c>--agent</c>, which reads that text, and on a
    /// touch screen, whose events do not reach <see cref="ShardPane"/>.
    /// </remarks>
    internal static class ShardWindows
    {
        private static bool? _enabled;

        /// <summary>Model mirror of every open shard window for headless agent inspection (#91).</summary>
        public static readonly ShardUiStore Store = new();

        /// <summary>Whether to announce the bit. Read once, at the first connection.</summary>
        public static bool Enabled => _enabled ??= !TouchInput.Enabled && PlayerOption.Read(
            OS.GetCmdlineUserArgs(),
            "shard-windows",
            System.Environment.GetEnvironmentVariable("DSS_SHARD_WINDOWS"),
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

            UiUpdate update = UiWire.Read(ref p, out uint? about);
            if (world?.Player == null || about is not { } number)
            {
                Log.Warn("Ignored a shard window: malformed, or before the world");
                return;
            }

            ShardWindow window = ShardWindow.Find(number);
            if (update == null)
            {
                Refuse(number, window, "it is malformed");
                return;
            }

            if (GamePanel.On && LabyrinthPage.Handles(number))
            {
                Store.ApplyUpdate(number, update);
                LabyrinthPage.OnServerUpdate(number, update, Send);
                return;
            }

            switch (update.Op)
            {
                case UiOp.Open when UiTree.Open(update.Root) is { } tree:
                    Store.ApplyUpdate(number, update);
                    ShardWindow.Open(number, update.Title, tree, Send);
                    break;
                case UiOp.Open:
                    Refuse(number, window, "it breaks a limit");
                    break;
                case UiOp.Change when window != null && !window.Apply(update.Changes):
                    Refuse(number, window, "a change does not fit it");
                    break;
                case UiOp.Change:
                    Store.ApplyUpdate(number, update);
                    break;
                case UiOp.Close:
                    Store.Close(number);
                    window?.Remove();
                    break;
            }
        }

        /// <summary>Takes a window off the screen and tells the shard, so that both ends forget it.</summary>
        private static void Refuse(uint number, ShardWindow window, string why)
        {
            Log.Warn($"Refused shard window {number}: {why}");
            Store.Close(number);
            window?.Remove();
            Send(UiWire.CloseEvent(number));
        }

        public static void SendEvent(byte[] packet) => Send(packet);

        private static void Send(byte[] packet) => NetClient.Socket.Send(packet);
    }
}
