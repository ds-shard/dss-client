// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;

namespace GUO.Dss.Ui.Kit
{
    /// <summary>What an item is for, in the order the groups of a bag come in.</summary>
    internal enum ItemKind : byte
    {
        Bag,
        Money,
        Cure,
        Weapon,
        Armour,
        Clothes,
        Jewel,
        Reagent,
        Writing,
        Food,
        Tool,
        Material,
        Other,
    }

    /// <summary>What the client's data says of a tile that is worn or wielded.</summary>
    internal enum ItemUse : byte
    {
        None,
        Weapon,
        Armour,
        Clothes,
        Jewel,
    }

    /// <summary>What things are kept in.</summary>
    internal enum VesselKind
    {
        Pack,
        Chest,
        Strongbox,
        Corpse,
    }

    /// <summary>
    /// Tells what an item is for, so that a bag can keep like with like. It is only how a bag is shown: no
    /// item is moved by it.
    /// </summary>
    internal static class ItemKindModel
    {
        /// <summary>The graphics that say it by themselves, from one to another. They come before what is worn: a pickaxe is wielded, but it is a tool.</summary>
        private static readonly (ushort From, ushort To, ItemKind Kind)[] Known =
        {
            (0x0976, 0x0979, ItemKind.Food), (0x097A, 0x097E, ItemKind.Food), // bacon, fish, cheese
            (0x097F, 0x097F, ItemKind.Tool), // skillet
            (0x098C, 0x098C, ItemKind.Food), (0x0994, 0x0994, ItemKind.Food), // bread, pear
            (0x0995, 0x09A7, ItemKind.Food), // mugs and pitchers
            (0x09B3, 0x09D3, ItemKind.Food), // roasts, sausages, bottles, ham, fruit
            (0x09E9, 0x09F2, ItemKind.Food), // cakes, honey, ribs
            (0x0C5C, 0x0C82, ItemKind.Food), (0x0D39, 0x0D3A, ItemKind.Food), // what grows in a field
            (0x0DBF, 0x0DC0, ItemKind.Tool), // fishing pole
            (0x0DF8, 0x0DF9, ItemKind.Material), (0x0E1D, 0x0E1F, ItemKind.Material), // wool, cotton, yarn
            (0x0E20, 0x0E22, ItemKind.Cure), // bandages
            (0x0E34, 0x0E3A, ItemKind.Writing), (0x0E3B, 0x0E3B, ItemKind.Writing),
            (0x0E85, 0x0E86, ItemKind.Tool), (0x0E9B, 0x0E9B, ItemKind.Tool), (0x0E9E, 0x0E9F, ItemKind.Tool), // pickaxe, mortar, scissors
            (0x0EEA, 0x0EF2, ItemKind.Money),
            (0x0EF3, 0x0EF9, ItemKind.Writing), (0x0EFA, 0x0EFA, ItemKind.Writing), // blank scrolls, spellbook
            (0x0F06, 0x0F0E, ItemKind.Cure), // potions
            (0x0F0F, 0x0F31, ItemKind.Jewel), // gems
            (0x0F39, 0x0F3A, ItemKind.Tool), // shovel
            (0x0F3F, 0x0F42, ItemKind.Weapon), // arrows
            (0x0F64, 0x0F6D, ItemKind.Tool), // torch
            (0x0F78, 0x0F91, ItemKind.Reagent),
            (0x0F95, 0x0F9C, ItemKind.Material), // bolts of cloth
            (0x0F9D, 0x0F9F, ItemKind.Tool), // sewing kit, scissors
            (0x0FA0, 0x0FA1, ItemKind.Material), // thread
            (0x0FBB, 0x0FC0, ItemKind.Tool), // tongs, pens
            (0x0FEF, 0x0FF4, ItemKind.Writing), (0x0FF8, 0x0FF9, ItemKind.Food),
            (0x100E, 0x1013, ItemKind.Tool), (0x1022, 0x1035, ItemKind.Tool), // keys, fletching and carpentry
            (0x1039, 0x1042, ItemKind.Food), (0x1043, 0x1043, ItemKind.Tool), // flour, bread, pies, rolling pin
            (0x1067, 0x1068, ItemKind.Material), (0x1078, 0x107B, ItemKind.Material), (0x1081, 0x1082, ItemKind.Material), // leather and hides
            (0x1085, 0x108B, ItemKind.Jewel),
            (0x10E4, 0x10E7, ItemKind.Tool),
            (0x13E3, 0x13E4, ItemKind.Tool), // smith's hammer
            (0x14EB, 0x14F0, ItemKind.Writing), // maps and deeds
            (0x14FB, 0x14FC, ItemKind.Tool), // lockpicks
            (0x15F8, 0x160F, ItemKind.Food), (0x171D, 0x172D, ItemKind.Food),
            (0x175D, 0x1768, ItemKind.Material), (0x1779, 0x177C, ItemKind.Material), // cloth, granite
            (0x182A, 0x1848, ItemKind.Cure), // flasks
            (0x19B7, 0x19BA, ItemKind.Material), // ore
            (0x1BD1, 0x1BFA, ItemKind.Material), // feathers, shafts, boards, logs, ingots
            (0x1BFB, 0x1BFE, ItemKind.Weapon), // crossbow bolts
            (0x1EB8, 0x1EBC, ItemKind.Tool), // tinker's tools
            (0x1F05, 0x1F0A, ItemKind.Jewel),
            (0x1F14, 0x1F17, ItemKind.Writing), (0x1F2D, 0x1F72, ItemKind.Writing), // runes, spells
            (0x1F7D, 0x1F9E, ItemKind.Food), // glasses and jugs
            (0x2253, 0x2253, ItemKind.Writing), (0x2260, 0x227C, ItemKind.Writing), (0x22C5, 0x22C5, ItemKind.Writing),
            (0x26B2, 0x26B7, ItemKind.Material), // scales
        };

        public static ItemKind Of(ushort graphic, bool container, ItemUse use)
        {
            if (container)
                return ItemKind.Bag;
            foreach ((ushort from, ushort to, ItemKind kind) in Known)
                if (graphic >= from && graphic <= to)
                    return kind;
            return use switch
            {
                ItemUse.Weapon => ItemKind.Weapon,
                ItemUse.Armour => ItemKind.Armour,
                ItemUse.Clothes => ItemKind.Clothes,
                ItemUse.Jewel => ItemKind.Jewel,
                _ => ItemKind.Other,
            };
        }

        public static string Name(ItemKind kind) => kind switch
        {
            ItemKind.Bag => "Bolsas",
            ItemKind.Money => "Dinheiro",
            ItemKind.Cure => "Poções",
            ItemKind.Weapon => "Armas",
            ItemKind.Armour => "Armadura",
            ItemKind.Clothes => "Roupas",
            ItemKind.Jewel => "Joias",
            ItemKind.Reagent => "Reagentes",
            ItemKind.Writing => "Escritos",
            ItemKind.Food => "Comida",
            ItemKind.Tool => "Ferramentas",
            ItemKind.Material => "Materiais",
            _ => "Outros",
        };

        /// <summary>One item of a kind, or an empty text for what is of no kind.</summary>
        public static string One(ItemKind kind) => kind switch
        {
            ItemKind.Bag => "Bolsa",
            ItemKind.Cure => "Cura e poções",
            ItemKind.Weapon => "Arma",
            ItemKind.Clothes => "Roupa",
            ItemKind.Jewel => "Joia",
            ItemKind.Reagent => "Reagente",
            ItemKind.Writing => "Escrito",
            ItemKind.Tool => "Ferramenta",
            ItemKind.Material => "Material",
            ItemKind.Other => "",
            _ => Name(kind),
        };

        /// <summary>Items that lie by kind already, cut where the kind changes.</summary>
        public static IReadOnlyList<ItemGroup> Groups(IReadOnlyList<BagItem> items) =>
            items.GroupBy(item => item.Kind).Select(group => new ItemGroup(Name(group.Key), group.ToList())).ToList();
    }

    /// <summary>Some items under one name. Without a name they are only items.</summary>
    internal sealed record ItemGroup(string Name, IReadOnlyList<BagItem> Items);
}
