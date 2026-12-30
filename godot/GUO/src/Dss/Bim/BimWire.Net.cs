// SPDX-License-Identifier: AGPL-3.0-or-later

using GUO.Dss.Capabilities;
using GUO.IO;
using GUO.Utility.Logging;

namespace GUO.Dss.Bim
{
    internal static partial class BimWire
    {
        /// <summary>
        /// Handles an incoming <c>0xBF 0x4E5B</c> packet from <c>PacketHandlers</c>.
        /// Ignored unless <see cref="Capability.BimStructures"/> was negotiated.
        /// </summary>
        public static void OnPacket(ref StackDataReader p)
        {
            if (!CapabilityHandshake.Has(Capability.BimStructures))
            {
                Log.Warn("Ignored a BIM structure packet: the server never accepted bim_structures");
                return;
            }

            if (!TryRead(ref p, out BimWireMessage message))
            {
                Log.Warn("Ignored a malformed BIM structure packet");
                return;
            }

            BimStructureStore.Shared.Apply(message, Time.Ticks);
        }
    }
}
