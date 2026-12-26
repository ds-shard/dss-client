// SPDX-License-Identifier: AGPL-3.0-or-later

using GUO.Game;
using GUO.Game.GameObjects;
using GUO.IO;
using GUO.Dss.Capabilities;
using GUO.Utility.Logging;

namespace GUO.Dss.Body
{
    internal static partial class BodyScale
    {
        /// <summary>
        /// Handles an update, from the hook in <c>PacketHandlers</c>. Without the negotiated bit
        /// it does nothing, like any unknown subcommand.
        ///
        /// The scale lives on the mobile, so it goes away with it: the server sends a scale
        /// again after the <c>0x78</c> that brings a mobile back into view, and sends nothing
        /// for a mobile of the default size.
        /// </summary>
        public static void OnUpdate(World world, ref StackDataReader p)
        {
            if (!CapabilityHandshake.Has(Capability.BodyScale))
            {
                Log.Warn("Ignored a body scale: the server never accepted body_scale");

                return;
            }

            if (!TryRead(ref p, out uint serial, out ushort percent))
            {
                Log.Warn("Ignored a malformed body scale");

                return;
            }

            Mobile mobile = world.Mobiles.Get(serial);

            if (mobile == null)
            {
                Log.Warn($"Ignored a body scale for unknown mobile 0x{serial:X8}");

                return;
            }

            mobile.BodyScalePercent = percent;

            if (Client.Game?.Scene?.Camera != null)
            {
                mobile.UpdateTextCoordsV();
            }
        }
    }
}
