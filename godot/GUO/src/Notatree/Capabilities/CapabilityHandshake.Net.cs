// SPDX-License-Identifier: AGPL-3.0-or-later

using GUO.Network;

namespace GUO.Notatree.Capabilities
{
    internal static partial class CapabilityHandshake
    {
        /// <summary>
        /// Sends the announcement right after <c>0x91</c>, from the hook in <c>LoginScene</c>.
        /// </summary>
        public static void Announce(NetClient socket) =>
            socket.Send(StartAnnouncement((ShardUi.ShardWindows.Enabled ? Capability.None : Capability.UiTree)
                | (Skills.SkillSheet.Enabled ? Capability.None : Capability.SkillsExt)));
    }
}
