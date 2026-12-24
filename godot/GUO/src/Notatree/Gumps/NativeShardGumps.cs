// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using Godot;
using GUO.Game;
using GUO.Game.Managers;
using GUO.Input.Touch;
using GUO.Notatree.Agent;
using GUO.UI.Authoring;
using GUO.Utility.Logging;

namespace GUO.Notatree.Gumps
{
    /// <summary>
    /// Draws the shard's gumps (<c>0xB0</c>/<c>0xDD</c>) as Godot Control nodes, with the client's
    /// gump art and font, instead of ClassicUO's own controls. On unless the player says no:
    /// <c>--no-native-gumps</c> after <c>--</c>, or <c>NOTATREE_NATIVE_GUMPS=0</c>.
    /// </summary>
    /// <remarks>
    /// The wire does not change, so no capability bit gates this (RFC-0017 §3 covers only what the
    /// client sends or expects). A gump with any command that has no native control goes to the
    /// classic renderer whole (<see cref="ShardGump.Read"/>). The agent and the testers read
    /// ClassicUO's gumps, so under <c>--agent</c> the classic ones stay unless asked for otherwise.
    /// </remarks>
    internal static class NativeShardGumps
    {
        private static bool? _enabled;

        /// <summary>Whether shard gumps are drawn natively. Read once, at the first gump.</summary>
        private static bool Enabled => _enabled ??= !TouchInput.Enabled && PlayerOption.Read(
            OS.GetCmdlineUserArgs(),
            "native-gumps",
            System.Environment.GetEnvironmentVariable("NOTATREE_NATIVE_GUMPS"),
            byDefault: !AgentOptions.Enabled);

        /// <summary>
        /// Shows a shard gump natively. False leaves it to the classic renderer: the option is off,
        /// a command has no native control, or the client has no such picture or text.
        /// </summary>
        public static bool TryOpen(World world, uint sender, uint gumpId, int x, int y, string layout, string[] lines)
        {
            if (!Enabled || world?.Player == null)
                return false;

            ShardGump gump = ShardGump.Read(layout, lines, Art, out string classic);
            if (gump == null)
            {
                Log.Trace($"native gumps: 0x{gumpId:X8} stays classic: {classic}");
                ShardGumpWindow.Dismiss(sender, gumpId);
                return false;
            }

            // A gump opens where the player left the last one of its kind, native or classic.
            if (UIManager.GetGumpCachePosition(gumpId, out Compat.Point kept))
                (x, y) = (kept.X, kept.Y);
            else
                UIManager.SavePosition(gumpId, new Compat.Point(x, y));
            for (var node = UIManager.Gumps.First; node != null; node = node.Next)
                if (node.Value.LocalSerial == sender && node.Value.ServerSerial == gumpId)
                    node.Value.Dispose();

            ShardGumpWindow.Open(sender, gumpId, x, y, gump, Texture,
                reply => GameActions.ReplyGump(sender, gumpId, reply.ButtonId, reply.Switches, reply.Entries));
            Log.Trace($"native gumps: 0x{gumpId:X8} from 0x{sender:X8} drawn natively");
            return true;
        }

        /// <summary>
        /// The shard closes a gump (<c>0xBF</c> subcommand 4). True when it was a native one.
        /// A button other than 0 answers with that button first, as ClassicUO does.
        /// </summary>
        public static bool TryClose(uint gumpId, int button)
        {
            ShardGumpWindow window = ShardGumpWindow.Find(gumpId);
            if (window == null)
                return false;

            if (button != 0)
                window.Answer(new GumpReply(button, Array.Empty<uint>(), Array.Empty<Tuple<ushort, string>>()));
            else
                window.Remove();
            return true;
        }

        private static readonly GumpArt Art = new()
        {
            // 0x00BBGGRR, the colour unicode text is drawn in (ModernHuePicker, Mannequin).
            TextColor = hue => ShardGump.Hex(Client.Game.UO.FileManager.Hues.GetPolygoneColor(16, ShardGump.LabelHue(hue))),
            Cliloc = number => Client.Game.UO.FileManager.Clilocs.GetString(number),
            Size = id => Texture(id) is { } art ? (art.GetWidth(), art.GetHeight()) : (0, 0),
        };

        private static readonly Dictionary<int, Texture2D> Textures = new();

        private static Texture2D Texture(int id)
        {
            if (Textures.TryGetValue(id, out Texture2D texture))
                return texture;
            if (id is < 0 or > ushort.MaxValue)
                return null;

            var art = Client.Game.UO.FileManager.Gumps.GetGump((uint) id);
            if (art.Width <= 0 || art.Height <= 0 || art.Pixels.Length < art.Width * art.Height)
                return Textures[id] = null;
            byte[] rgba = new byte[art.Width * art.Height * 4];
            for (int i = 0; i < art.Width * art.Height; i++)
            {
                uint pixel = art.Pixels[i];
                rgba[i * 4] = (byte) pixel;
                rgba[i * 4 + 1] = (byte) (pixel >> 8);
                rgba[i * 4 + 2] = (byte) (pixel >> 16);
                rgba[i * 4 + 3] = pixel == 0 ? (byte) 0 : (byte) 255;
            }
            using var image = Image.CreateFromData(art.Width, art.Height, false, Image.Format.Rgba8, rgba);
            return Textures[id] = ImageTexture.CreateFromImage(image);
        }
    }
}
