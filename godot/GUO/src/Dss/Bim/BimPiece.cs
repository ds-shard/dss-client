// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using GUO.Compat;
using GUO.Game;
using GUO.Game.GameObjects;
using GUO.Renderer;

namespace GUO.Dss.Bim
{
    /// <summary>
    /// One tile of a server-streamed building as the world draws it: a course of a wall, a portal, a
    /// stair, or the smoke or the heat in a room. It joins the render lists at its own depth, so who
    /// stands in front of a wall covers it and who stands behind it is covered. It is in no chunk and
    /// nobody can click it: <c>GameScene.BimStructures.cs</c> queues the pieces anew every frame.
    /// </summary>
    internal sealed class BimPiece : GameObject
    {
        /// <summary>How high over the floor the smoke hangs: about the chest of who stands in it.</summary>
        private const int SmokeZ = 12;

        /// <summary>
        /// Over the body of who stands on the smoke's own tile, which is drawn half a tile nearer than
        /// everything else on it (<c>RenderLists.Add</c>), and still under the next tile.
        /// </summary>
        private const int SmokeOverBody = 60;

        private const float SmokeMost = 0.55f, HeatMost = 0.45f;

        private static Godot.Texture2D _smokeTile, _heatTile;

        private Godot.Texture2D _texture;
        private Rectangle _uv;
        private Vector3 _hue;

        public BimPiece(World world) : base(world) { }

        /// <summary>Makes it a wall, a portal or a stair. False when there is no art for that.</summary>
        public bool Become(in BimDrawCommand cmd)
        {
            _texture = null;
            if (!cmd.IsPortal && !cmd.IsStair
                && BimProjectionTable.TryGetSpriteOverride(cmd.AssemblyId, cmd.Junction, out string assetPath)
                && Godot.ResourceLoader.Exists(assetPath))
            {
                _texture = Godot.ResourceLoader.Load<Godot.Texture2D>(assetPath);
                if (_texture != null)
                {
                    _uv = new Rectangle(0, 0, _texture.GetWidth(), _texture.GetHeight());
                }
            }

            if (_texture == null)
            {
                ref readonly var art = ref Client.Game.UO.Arts.GetArt(cmd.Graphic);
                if (art.Texture == null)
                {
                    return false;
                }
                _texture = art.Texture;
                _uv = art.UV;
            }

            _hue = ShaderHueTranslator.GetHueVector(cmd.Hue);
            Graphic = cmd.Graphic;
            // One over the floor it stands on, as the map's own walls are (Chunk.AddGameObject).
            Stand(cmd.TileX, cmd.TileY, cmd.TileZ, cmd.TileZ + 1);
            return true;
        }

        /// <summary>Makes it the glow of a hot floor.</summary>
        public void BecomeHeat(in BimAtmosphereOverlay air)
        {
            _heatTile ??= FloorTile(255, 110, 30);
            Fill(_heatTile, air.HeatGlowAlpha / 255f * HeatMost);
            Stand(air.TileX, air.TileY, air.TileZ, air.TileZ);
        }

        /// <summary>Makes it the smoke that hangs over a tile.</summary>
        public void BecomeSmoke(in BimAtmosphereOverlay air)
        {
            _smokeTile ??= FloorTile(62, 60, 58);
            Fill(_smokeTile, air.SmokeAlpha / 255f * SmokeMost);
            Stand(air.TileX, air.TileY, air.TileZ + SmokeZ, air.TileZ + SmokeOverBody);
        }

        public override bool Draw(UltimaBatcher2D batcher, int posX, int posY, float depth)
        {
            // As DrawStatic: the foot of the picture on the tile, half a step nearer than its shadow.
            var at = new Vector2(posX - ((_uv.Width >> 1) - 22), posY - (_uv.Height - 44));
            batcher.Draw(_texture, at, _uv, _hue, depth + 0.5f);
            return true;
        }

        public override bool CheckMouseSelection() => false;

        private void Fill(Godot.Texture2D texture, float alpha)
        {
            _texture = texture;
            _uv = new Rectangle(0, 0, 44, 44);
            _hue = ShaderHueTranslator.GetHueVector(0, false, alpha);
            Graphic = 0;
        }

        private void Stand(int x, int y, int z, int priorityZ)
        {
            X = (ushort) x;
            Y = (ushort) y;
            Z = (sbyte) Math.Clamp(z, sbyte.MinValue, sbyte.MaxValue);
            PriorityZ = (short) priorityZ;
        }

        /// <summary>A tile of the ground in one color, cut so that neighbors meet with no seam and never overlap.</summary>
        private static Godot.Texture2D FloorTile(byte r, byte g, byte b)
        {
            var rgba = new byte[44 * 44 * 4];
            for (int y = 0; y < 44; y++)
            {
                int half = y < 22 ? y + 1 : 43 - y;
                for (int x = 22 - half; x < 22 + half; x++)
                {
                    int i = (y * 44 + x) * 4;
                    (rgba[i], rgba[i + 1], rgba[i + 2], rgba[i + 3]) = (r, g, b, 255);
                }
            }
            return Godot.ImageTexture.CreateFromImage(
                Godot.Image.CreateFromData(44, 44, false, Godot.Image.Format.Rgba8, rgba));
        }
    }
}
