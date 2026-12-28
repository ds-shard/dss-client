// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using Godot;
using GUO.Compat;
using GUO.Dss.Capabilities;
using GUO.Game;
using GUO.Game.Data;
using GUO.Game.GameObjects;
using GUO.IO;
using GUO.Renderer;
using GUO.Utility.Logging;

namespace GUO.Dss.Sight
{
    internal static partial class FieldOfView
    {
        /// <summary>How dark the ground out of sight is, from 0 (as lit) to 255 (black).</summary>
        private const int Darkness = 150;

        /// <summary>How long the ground takes to darken or to clear, in milliseconds.</summary>
        private const uint EaseTime = 250;

        /// <summary>How often to look again though nobody moved, for doors and what is built.</summary>
        private const uint LookAgain = 400;

        /// <summary>How far beyond the mask the world is darkened, in pixels: past any window.</summary>
        private const int Beyond = 6000;

        private static readonly SightMask _mask = new();
        private static readonly byte[] _pixels = new byte[SightMask.Side * SightMask.Side * 2];
        private static ImageTexture _texture;
        private static (int X, int Y, int Z, int Facing, int Map) _stood;
        private static uint _lookedAt, _easedAt;

        /// <summary>Handles an update, from the hook in <c>PacketHandlers</c>.</summary>
        public static void OnUpdate(ref StackDataReader p)
        {
            if (!CapabilityHandshake.Has(Capability.FieldOfView))
            {
                Log.Warn("Ignored a field of view: the server never accepted field_of_view");

                return;
            }

            if (!TryRead(ref p, out int cone, out int near))
            {
                Log.Warn("Ignored a malformed field of view");

                return;
            }

            Set(cone, near);
        }

        /// <summary>
        /// Darkens what the player does not see, over the drawn world and under names and speech,
        /// from the hook in <c>GameScene.DrawWorld</c>. A ghost sees everything.
        /// </summary>
        public static void Draw(UltimaBatcher2D batcher, World world, int offsetX, int offsetY, float depth)
        {
            PlayerMobile player = world.Player;

            if (!Active || player == null || player.IsDead || world.Map == null)
            {
                _mask.Forget();
                _stood = default;

                return;
            }

            Refresh(world, player);

            // The texel in the middle of the mask lies over the middle of the player's tile.
            int half = SightMask.Side * SightMask.TexelPixels / 2;
            int left = (player.X - player.Y) * 22 - offsetX - half;
            int top = (player.X + player.Y) * 22 - (player.Z << 2) - offsetY - half;
            int side = SightMask.Side * SightMask.TexelPixels;

            batcher.SetSampler(SamplerState.LinearClamp);
            batcher.Draw(_texture, new Rectangle(left, top, side, side), new Vector3(0, 0, 1), depth);
            batcher.SetSampler(SamplerState.PointClamp);

            Texture2D black = SolidColorTextureCache.GetTexture(Compat.Color.Black);
            var dark = new Vector3(0, 0, Darkness / 255f);
            batcher.Draw(black, new Rectangle(left - Beyond, top - Beyond, side + 2 * Beyond, Beyond), dark, depth);
            batcher.Draw(black, new Rectangle(left - Beyond, top + side, side + 2 * Beyond, Beyond), dark, depth);
            batcher.Draw(black, new Rectangle(left - Beyond, top, Beyond, side), dark, depth);
            batcher.Draw(black, new Rectangle(left + side, top, Beyond, side), dark, depth);
        }

        private static void Refresh(World world, PlayerMobile player)
        {
            uint now = Time.Ticks;
            var stands = (player.X, player.Y, player.Z, (int) (player.Direction & Direction.Mask), world.MapIndex);
            bool drawn = GodotObject.IsInstanceValid(_texture);

            if (stands != _stood || now - _lookedAt >= LookAgain)
            {
                if (stands.MapIndex != _stood.Map)
                {
                    _mask.Forget();
                }

                int feet = player.Z;
                _mask.Look(player.X, player.Y, stands.Item4, Cone, Near, (x, y) => TileOf(world, x, y, feet));
                drawn &= stands == _stood;
                _stood = stands;
                _lookedAt = now;
            }

            uint passed = Math.Min(now - _easedAt, EaseTime);
            _easedAt = now;

            if (_mask.Ease((int) (passed * 255 / EaseTime)) || !drawn)
            {
                Upload();
            }
        }

        /// <summary>Black, as opaque as it is dark.</summary>
        private static void Upload()
        {
            ReadOnlySpan<byte> light = _mask.Light;

            for (int i = 0; i < light.Length; i++)
            {
                _pixels[2 * i + 1] = (byte) (Darkness * (255 - light[i]) / 255);
            }

            using Image image = Image.CreateFromData(SightMask.Side, SightMask.Side, false, Image.Format.La8, _pixels);

            if (GodotObject.IsInstanceValid(_texture))
            {
                _texture.Update(image);
            }
            else
            {
                _texture = ImageTexture.CreateFromImage(image);
            }
        }

        /// <summary>
        /// The tile at <paramref name="x"/>, <paramref name="y"/> with its heights from the
        /// <paramref name="feet"/> of the player. What hides the view is what does on the server
        /// (<c>TileFlags::blocks_sight</c>).
        /// </summary>
        private static SightTile TileOf(World world, int x, int y, int feet)
        {
            GameObject first = x < 0 || y < 0 ? null : world.Map.GetTile(x, y, false);

            while (first?.TPrevious != null)
            {
                first = first.TPrevious;
            }

            var tile = new SightTile();

            for (GameObject thing = first; thing != null; thing = thing.TNext)
            {
                if (thing is Land land)
                {
                    tile = SightTile.Land(land.Z - feet);

                    break;
                }
            }

            for (GameObject thing = first; thing != null; thing = thing.TNext)
            {
                if (thing.IsDestroyed || thing is Item { IsCorpse: true })
                {
                    continue;
                }

                GUO.Assets.StaticTiles data;

                switch (thing)
                {
                    case Static piece: data = piece.ItemData; break;
                    case Multi piece: data = piece.ItemData; break;
                    // Of what lies about only a door or a heap hides anyone (RFC-0040 §1).
                    case Item { ItemData: { IsDoor: true } or { IsImpassable: true } } item: data = item.ItemData; break;
                    default: continue;
                }

                int z = thing.Z - feet;

                if (data.IsNoShoot || data.IsWall && data.IsDoor || data.IsImpassable || data.IsSurface || data.IsBridge)
                {
                    tile.Block(z, data.Height);
                }

                if (data.IsSurface || data.IsBridge)
                {
                    tile.Stand(z + (data.IsBridge ? data.Height / 2 : data.Height));
                }
            }

            return tile;
        }
    }
}
