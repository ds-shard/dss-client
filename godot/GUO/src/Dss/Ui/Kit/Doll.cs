// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using Godot;
using GUO.Input.Touch;

namespace GUO.Dss.Ui.Kit
{
    /// <summary>
    /// The paperdoll's own figure, without its window: the body with what it wears over it, so that a
    /// change of clothes is seen on the person. All of it is the client data's art.
    /// </summary>
    internal static class Doll
    {
        private const ushort Man = 0x000C, Woman = 0x000D;

        /// <summary>From the back to the front, as the classic paperdoll paints.</summary>
        private static readonly EquipLayer[] Order =
        {
            EquipLayer.Cloak, EquipLayer.Shirt, EquipLayer.Pants, EquipLayer.Shoes, EquipLayer.Legs, EquipLayer.Arms, EquipLayer.Torso,
            EquipLayer.Tunic, EquipLayer.Ring, EquipLayer.Bracelet, EquipLayer.Gloves, EquipLayer.Skirt, EquipLayer.Robe, EquipLayer.Waist,
            EquipLayer.Necklace, EquipLayer.Earrings, EquipLayer.Helmet, EquipLayer.OneHanded, EquipLayer.TwoHanded, EquipLayer.Talisman,
        };

        /// <summary>The dressed figure cut to its edges, or null when the client data has no body.</summary>
        public static Texture2D Of(bool woman, ushort skin, IReadOnlyDictionary<EquipLayer, EquipItem> worn, params EquipLayer[] without)
        {
            using Image body = Read(woman ? Woman : Man, skin, true);
            if (body == null || body.GetWidth() < 100)
                return null;
            using Image canvas = Image.CreateEmpty(300, 300, false, Image.Format.Rgba8);
            Over(canvas, body);
            foreach (EquipLayer layer in Order)
            {
                if (System.Array.IndexOf(without, layer) >= 0 || !worn.TryGetValue(layer, out EquipItem item) || item.Look.Graphic == 0)
                    continue;
                ref GUO.Assets.StaticTiles tile = ref Client.Game.UO.FileManager.TileData.StaticData[item.Look.Graphic];
                if (tile.AnimID == 0)
                    continue;
                using Image piece = (woman ? Read(tile.AnimID + 60000, item.Look.Hue, tile.IsPartialHue) : null)
                    ?? Read(tile.AnimID + 50000, item.Look.Hue, tile.IsPartialHue);
                if (piece != null)
                    Over(canvas, piece);
            }
            Rect2I used = canvas.GetUsedRect();
            return used.Size.X == 0 ? null : ImageTexture.CreateFromImage(canvas.GetRegion(used));
        }

        private static void Over(Image canvas, Image piece) => canvas.BlendRect(piece, new Rect2I(Vector2I.Zero, piece.GetSize()), Vector2I.Zero);

        private static Image Read(int gump, ushort hue, bool partial)
        {
            Image image = gump is > 0 and <= ushort.MaxValue ? UoTheme.GumpTexture((ushort) gump)?.GetImage() : null;
            if (image == null)
                return null;
            image = (Image) image.Duplicate();
            if (image.GetFormat() != Image.Format.Rgba8)
                image.Convert(Image.Format.Rgba8);
            if ((hue & 0x3FFF) != 0)
                ItemArt.Dye(image, (ushort) (hue & 0x3FFF), partial || (hue & 0x8000) != 0);
            return image;
        }
    }
}
