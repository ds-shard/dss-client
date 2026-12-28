// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Godot;
using GUO.Assets;
using GUO.Game.Data;
using GUO.Game.GameObjects;
using GUO.Renderer;
using GUO.Utility;

namespace GUO.Dss.Ui.Kit
{
    /// <summary>The pictures of items as textures of their own, in their colours and without the empty border.</summary>
    internal static class ItemArt
    {
        /// <summary>How many are kept. A shard has a few hundred items on a bad day; dyed ones add up.</summary>
        private const int Kept = 1024;

        private static readonly Dictionary<(ushort Graphic, ushort Hue, bool Partial), Texture2D> Made = new();

        /// <summary>An item of the world as a page shows it.</summary>
        public static ItemLook LookOf(Item item) => item == null ? default
            : new ItemLook(item.Serial, item.DisplayedGraphic, item.Hue, item.ItemData.IsPartialHue, item.Amount, NameOf(item));

        /// <summary>What an item is for, by its picture and by what the client's data says of it.</summary>
        public static ItemKind KindOf(Item item)
        {
            ref StaticTiles tile = ref item.ItemData;
            ItemUse use = tile.IsWeapon ? ItemUse.Weapon
                : (Layer) tile.Layer is Layer.Ring or Layer.Bracelet or Layer.Earrings ? ItemUse.Jewel
                : (tile.Flags & TileFlag.Armor) != 0 ? ItemUse.Armour
                : (Layer) tile.Layer is Layer.Necklace or Layer.Talisman && tile.IsWearable ? ItemUse.Jewel
                : tile.IsWearable ? ItemUse.Clothes
                : ItemUse.None;
            return ItemKindModel.Of(item.DisplayedGraphic, tile.IsContainer, use);
        }

        /// <summary>What an item is called: the shard's own words for it when they are here, else the client's.</summary>
        public static string NameOf(Item item)
        {
            if (Client.Game.UO.World.OPL.TryGetNameAndData(item.Serial, out string name, out _) && !string.IsNullOrWhiteSpace(name))
                return name.Trim();
            string raw = string.IsNullOrWhiteSpace(item.Name) ? item.ItemData.Name : item.Name;
            return string.IsNullOrWhiteSpace(raw) ? "" : StringHelper.GetPluralAdjustedString(raw.Trim(), item.Amount > 1);
        }

        public static Texture2D Of(ItemLook look) => Of(look.Graphic, look.Hue, look.Partial);

        /// <summary>The picture, or null while the client has not read it yet: ask again in the next frame.</summary>
        public static Texture2D Of(ushort graphic, ushort hue = 0, bool partial = false)
        {
            // As the client's shader reads a hue: the top bit asks for the grey parts only.
            partial |= (hue & 0x8000) != 0;
            hue &= 0x3FFF;
            var key = (graphic, hue, partial && hue != 0);
            if (Made.TryGetValue(key, out Texture2D made))
                return made;
            if (graphic == 0 || Client.Game?.UO?.Arts == null)
                return null;

            ref readonly SpriteInfo info = ref Client.Game.UO.Arts.GetArt(graphic);
            if (info.Texture == null)
                return null;
            using Image read = TextureAtlas.ReadRegionImage(info.Texture, info.UV);
            if (read == null || read.IsInvisible())
                return null;
            if (read.GetFormat() != Image.Format.Rgba8)
                read.Convert(Image.Format.Rgba8);
            Rect2I used = read.GetUsedRect();
            using Image image = read.GetRegion(used.Size.X > 0 && used.Size.Y > 0 ? used : new Rect2I(Vector2I.Zero, read.GetSize()));
            if (hue != 0)
                Dye(image, hue, partial);

            if (Made.Count >= Kept)
                Made.Clear();
            return Made[key] = ImageTexture.CreateFromImage(image);
        }

        internal static void Dye(Image image, ushort hue, bool partial)
        {
            HuesLoader hues = Client.Game.UO.FileManager.Hues;
            byte[] pixels = image.GetData();
            Span<uint> all = MemoryMarshal.Cast<byte, uint>(pixels.AsSpan());
            for (int i = 0; i < all.Length; i++)
            {
                uint alpha = all[i] & 0xFF00_0000;
                if (alpha == 0)
                    continue;
                // Red in the high bits, as the hues are read and Color16To32 writes; Color32To16 has red and blue the other way.
                ushort colour = (ushort) ((all[i] & 0xF8) << 7 | (all[i] & 0xF800) >> 6 | (all[i] & 0xF80000) >> 19);
                all[i] = alpha | (partial ? hues.GetPartialHueColor(colour, hue) : hues.GetColor(colour, hue)) & 0x00FF_FFFF;
            }
            image.SetData(image.GetWidth(), image.GetHeight(), false, Image.Format.Rgba8, pixels);
        }
    }
}
