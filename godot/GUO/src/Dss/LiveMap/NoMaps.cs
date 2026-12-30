// SPDX-License-Identifier: AGPL-3.0-or-later

using GUO.Game;
using GUO.Game.Scenes;
using GUO.Network;
using GUO.Utility.Logging;

namespace GUO.Dss.LiveMap
{
    /// <summary>
    /// An install with no map files (dss-client #183). A shard that names the land of its maps
    /// (<see cref="OwnBase"/>) has given the client maps before the player enters, so there it
    /// plays as any other. On any other shard there would be nothing to stand on, and the client
    /// leaves and says why.
    /// </summary>
    internal static class NoMaps
    {
        /// <summary>
        /// Leaves the shard whose world the player is about to enter if there is no map of it,
        /// from the hook in <c>PacketHandlers</c>. True when it did.
        /// </summary>
        public static bool Refuse(World world)
        {
            var maps = Client.Game.UO.FileManager.Maps;

            // A map the client has no file of is drawn from the first one.
            if (maps.GetMapFile(0) != null || (world.MapIndex > 0 && maps.GetMapFile(world.MapIndex) != null))
            {
                return false;
            }

            Log.Error("Left the shard: this install has no map files (map0, statics0), and the shard did not name the land of its maps");
            NetClient.Socket.Disconnect();
            var login = Client.Game.GetScene<LoginScene>();

            if (login == null)
            {
                login = new LoginScene(world);
                Client.Game.SetScene(login);
            }

            login.PopupMessage = "A pasta do jogo não tem os mapas (map0 e statics0), e este servidor não manda os dele. "
                + "Para jogar aqui, use uma instalação completa do Ultima Online.";
            login.CurrentLoginStep = LoginSteps.PopUpMessage;

            return true;
        }
    }
}
