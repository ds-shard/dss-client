// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GUO.Game;
using GUO.Game.Data;
using GUO.Game.GameObjects;
using GUO.Game.Managers;
using GUO.Game.UI.Controls;
using GUO.Input.Touch;

namespace GUO.Dss.Ui.Kit
{
    /// <summary>One picture of the paperdoll: the gump, its dye, and the layer of what is worn, or 0 for what is no clothes.</summary>
    internal readonly record struct DollPiece(byte Layer, ushort Gump, ushort Hue, bool Partial);

    /// <summary>
    /// The paperdoll's own figure without its window, so that a change of clothes is seen on the person.
    /// It keeps which piece each pixel is of: a click finds what is seen there, and a piece can be lit.
    /// </summary>
    internal sealed class Doll
    {
        /// <summary>The size every picture of the paperdoll goes into, in its own pixels.</summary>
        private const int Wide = 280, High = 300;

        /// <summary>A piece of which fewer pixels are seen counts as covered: nobody can point at it.</summary>
        private const int Seen = 150;

        private const ushort Man = 0x000C, Woman = 0x000D, ElfMan = 0x000E, ElfWoman = 0x000F, GargoyleMan = 0x029A, GargoyleWoman = 0x0299;
        private const byte Bare = 0xFF;

        private static readonly Color Light = new("ffe6a8");

        private readonly byte[] _of = new byte[Wide * High];
        private readonly Dictionary<byte, Rect2I> _seen = new();
        private readonly Dictionary<byte, Texture2D> _lit = new();
        private Image _image;

        private Doll() { }

        /// <summary>The dressed figure. Its first pixel is the corner of the paperdoll's pictures.</summary>
        public Texture2D Picture { get; private set; }

        /// <summary>The layers of which enough is seen to point at, and where, in the figure's pixels.</summary>
        public IReadOnlyDictionary<byte, Rect2I> Pieces => _seen;

        /// <summary>The layer seen at a pixel, or 0.</summary>
        public byte At(Vector2I pixel) =>
            pixel.X is >= 0 and < Wide && pixel.Y is >= 0 and < High && _of[pixel.Y * Wide + pixel.X] is var layer and not Bare ? layer : (byte) 0;

        /// <summary>A pixel where a layer is seen, as near as can be to the middle of it.</summary>
        public Vector2I Middle(byte layer)
        {
            if (!_seen.TryGetValue(layer, out Rect2I where))
                return Vector2I.Zero;
            Vector2I middle = where.GetCenter(), best = where.Position;
            int least = int.MaxValue;
            for (int y = where.Position.Y; y < where.End.Y; y++)
                for (int x = where.Position.X; x < where.End.X; x++)
                    if (_of[y * Wide + x] == layer && new Vector2I(x, y).DistanceSquaredTo(middle) is var far && far < least)
                        (best, least) = (new Vector2I(x, y), far);
            return best;
        }

        /// <summary>What a person in the world is drawn from, in the client's own order, from the back to the front.</summary>
        public static List<DollPiece> Of(Mobile mobile)
        {
            var pieces = new List<DollPiece> { new(0, Body(mobile), mobile.Hue, true) };
            Span<ushort> worn = stackalloc ushort[PaperdollOrder.N];
            Span<Layer> order = stackalloc Layer[PaperdollOrder.N], shown = stackalloc Layer[PaperdollOrder.N];
            PaperdollOrder.GraphicsFromEntity(mobile, worn);
            PaperdollOrder.Build(worn, mobile.IsFemale || Body(mobile) is GargoyleMan or GargoyleWoman, order);
            int count = PaperdollOrder.Filter(order, includeBackpack: false, shown);
            for (int i = 0; i < count; i++)
            {
                Layer layer = shown[i];
                if (mobile.FindItemByLayer(layer) is not { IsDestroyed: false } item || item.ItemData.AnimID == 0 || Mobile.IsCovered(mobile, layer))
                    continue;
                ushort gump = Classic.Gump(mobile.Graphic, item.Graphic, item.ItemData.AnimID, mobile.IsFemale);
                bool clothes = layer is not (Layer.Hair or Layer.Beard or Layer.Face);
                pieces.Add(new DollPiece(clothes ? (byte) layer : (byte) 0, gump, (ushort) (item.Hue & 0x3FFF), item.ItemData.IsPartialHue));
            }
            return pieces;
        }

        /// <summary>The body under the clothes, as the client's paperdoll picks it.</summary>
        private static ushort Body(Mobile mobile) => mobile.Graphic switch
        {
            0x0191 or 0x0193 => Woman,
            0x025D => ElfMan,
            0x025E => ElfWoman,
            0x029A or 0x02B6 => GargoyleMan,
            0x029B or 0x02B7 => GargoyleWoman,
            _ => mobile.IsFemale ? Woman : Man,
        };

        /// <summary>A made-up person, for a picture without a world. Its order is close enough for that.</summary>
        public static List<DollPiece> Of(bool woman, IReadOnlyDictionary<EquipLayer, EquipItem> worn)
        {
            EquipLayer[] order =
            {
                EquipLayer.Cloak, EquipLayer.Shirt, EquipLayer.Pants, EquipLayer.Shoes, EquipLayer.Legs, EquipLayer.Arms, EquipLayer.Torso, EquipLayer.Tunic,
                EquipLayer.Ring, EquipLayer.Bracelet, EquipLayer.Gloves, EquipLayer.Skirt, EquipLayer.Robe, EquipLayer.Waist, EquipLayer.Necklace,
                EquipLayer.Earrings, EquipLayer.Helmet, EquipLayer.OneHanded, EquipLayer.TwoHanded, EquipLayer.Talisman,
            };
            var pieces = new List<DollPiece> { new(0, woman ? Woman : Man, 0, true) };
            foreach (EquipLayer layer in order)
            {
                if (!worn.TryGetValue(layer, out EquipItem item) || item.Look.Graphic == 0)
                    continue;
                ref GUO.Assets.StaticTiles tile = ref Client.Game.UO.FileManager.TileData.StaticData[item.Look.Graphic];
                if (tile.AnimID != 0)
                    pieces.Add(new DollPiece((byte) layer, (ushort) (tile.AnimID + Constants.MALE_GUMP_OFFSET), item.Look.Hue, tile.IsPartialHue));
            }
            return pieces;
        }

        /// <summary>Puts the pieces on each other, or null while the client data has no body to put them on.</summary>
        public static Doll Dress(IReadOnlyList<DollPiece> pieces)
        {
            if (pieces.Count == 0 || UoTheme.GumpImage(pieces[0].Gump) is not { } body || body.GetWidth() < 100)
                return null;
            var doll = new Doll { _image = Image.CreateEmpty(Wide, High, false, Image.Format.Rgba8) };
            foreach (DollPiece piece in pieces)
                doll.Put(piece);
            doll.Find();
            doll.Picture = ImageTexture.CreateFromImage(doll._image);
            return doll;
        }

        /// <summary>A piece alone, lighter and with a line of light around what is seen of it; null for one that is covered.</summary>
        public Texture2D Lit(byte layer)
        {
            if (_lit.TryGetValue(layer, out Texture2D made))
                return made;
            if (!_seen.TryGetValue(layer, out Rect2I where))
                return null;
            Image lit = Image.CreateEmpty(Wide, High, false, Image.Format.Rgba8);
            for (int y = Math.Max(1, where.Position.Y - 1); y < Math.Min(High - 1, where.End.Y + 1); y++)
            {
                for (int x = Math.Max(1, where.Position.X - 1); x < Math.Min(Wide - 1, where.End.X + 1); x++)
                {
                    int at = y * Wide + x;
                    if (_of[at] == layer)
                        lit.SetPixel(x, y, _image.GetPixel(x, y).Lerp(Light, 0.25f));
                    else if (_of[at - 1] == layer || _of[at + 1] == layer || _of[at - Wide] == layer || _of[at + Wide] == layer)
                        lit.SetPixel(x, y, Light);
                }
            }
            return _lit[layer] = ImageTexture.CreateFromImage(lit);
        }

        private void Put(DollPiece piece)
        {
            if (UoTheme.GumpImage(piece.Gump) is not { } whole)
                return;
            var image = (Image) whole.Duplicate();
            if (piece.Hue != 0)
                ItemArt.Dye(image, piece.Hue, piece.Partial);
            int wide = Math.Min(Wide, image.GetWidth()), high = Math.Min(High, image.GetHeight());
            for (int y = 0; y < high; y++)
            {
                for (int x = 0; x < wide; x++)
                {
                    if (image.GetPixel(x, y).A < 0.5f)
                        continue;
                    _image.SetPixel(x, y, image.GetPixel(x, y));
                    _of[y * Wide + x] = piece.Layer == 0 ? Bare : piece.Layer;
                }
            }
        }

        private void Find()
        {
            var many = new Dictionary<byte, int>();
            for (int y = 0; y < High; y++)
            {
                for (int x = 0; x < Wide; x++)
                {
                    byte layer = _of[y * Wide + x];
                    if (layer is 0 or Bare)
                        continue;
                    many[layer] = many.GetValueOrDefault(layer) + 1;
                    var pixel = new Rect2I(x, y, 1, 1);
                    _seen[layer] = _seen.TryGetValue(layer, out Rect2I had) ? had.Merge(pixel) : pixel;
                }
            }
            foreach (byte covered in many.Where(pair => pair.Value < Seen).Select(pair => pair.Key))
                _seen.Remove(covered);
        }

        /// <summary>The client's own way from an item to its picture on the body, which its paperdoll keeps to itself.</summary>
        private sealed class Classic : PaperDollInteractable
        {
            private Classic() : base(0, 0, 0, null) { }

            public static ushort Gump(ushort body, ushort item, ushort anim, bool woman) => GetAnimID(body, item, anim, woman);
        }
    }
}
