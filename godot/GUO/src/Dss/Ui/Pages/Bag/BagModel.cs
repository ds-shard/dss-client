// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using GUO.Dss.Ui.Kit;

namespace GUO.Dss.Ui
{
    /// <summary>How items in a bag are ordered. It is only how they are shown: none of it moves an item.</summary>
    internal enum BagOrder
    {
        /// <summary>As they came.</summary>
        Default,
        Name,
        /// <summary>Like with like, each kind under its name. A bag is so until the player says otherwise.</summary>
        Type,
        Amount,
    }

    /// <summary>One item known to be inside the backpack or one of its nested bags.</summary>
    internal readonly record struct BagItem(
        ItemLook Look,
        uint Container,
        bool IsContainer,
        bool Stackable,
        int ChildCount = 0,
        bool Opened = false,
        string Details = "",
        string BagName = "",
        ItemKind Kind = ItemKind.Other);

    /// <summary>One step in the path from the backpack down to the open nested bag.</summary>
    internal readonly record struct BagCrumb(uint Serial, string Name);

    /// <summary>
    /// What the bag page shows and decides, without Godot or the world, so <c>tools/dss_tests</c> can
    /// check it: nested bags, search across them, order, weight and splitting.
    /// </summary>
    internal sealed class BagModel
    {
        private const int MaxDepth = 16;

        /// <summary>Stable arrival order per container, so removing one item never shuffles the rest.</summary>
        private readonly Dictionary<uint, List<uint>> _slots = new();

        public uint Root { get; set; }
        public string RootName { get; set; } = "Mochila";
        public bool RootOpened { get; set; }
        public int Weight { get; set; }
        public int WeightMax { get; set; }
        public long Gold { get; set; }
        public uint Held { get; set; }
        public string HeldName { get; set; } = "";

        public BagOrder Order { get; set; } = BagOrder.Type;
        public string Search { get; set; } = "";
        public uint OpenBag { get; set; }
        public uint Selected { get; set; }

        public List<BagItem> All { get; } = new();

        /// <summary>The bag the player looks at now: falls back to the backpack if a nested bag went away.</summary>
        public uint CurrentBag
        {
            get
            {
                if (Root == 0)
                    return 0;
                if (OpenBag == 0 || OpenBag == Root)
                    return Root;
                return Reachable(OpenBag) ? OpenBag : Root;
            }
        }

        /// <summary>Whether the player is looking inside a nested bag rather than the backpack itself.</summary>
        public bool CanGoUp => Root != 0 && CurrentBag != Root;

        /// <summary>Whether the bag the player looks at has been opened by the shard.</summary>
        public bool CurrentOpened
        {
            get
            {
                uint current = CurrentBag;
                if (current == 0)
                    return false;
                if (current == Root)
                    return RootOpened;
                return Find(current) is { Opened: true };
            }
        }

        /// <summary>Whether the character carries more than their weight limit.</summary>
        public bool Overweight => WeightMax > 0 && Weight > WeightMax;

        /// <summary>Whether a search is active.</summary>
        public bool Searching => !string.IsNullOrWhiteSpace(Search);

        /// <summary>The path from the backpack down to the bag the player looks at.</summary>
        public IReadOnlyList<BagCrumb> Trail()
        {
            if (Root == 0)
                return Array.Empty<BagCrumb>();
            var path = new List<BagCrumb>();
            uint current = CurrentBag;
            var seen = new HashSet<uint>();
            for (int depth = 0; depth < MaxDepth && current != 0 && seen.Add(current); depth++)
            {
                if (current == Root)
                {
                    path.Add(new BagCrumb(Root, string.IsNullOrWhiteSpace(RootName) ? "Mochila" : RootName));
                    break;
                }
                if (Find(current) is not { } bag)
                    break;
                string name = string.IsNullOrWhiteSpace(bag.Look.Name) ? "Bolsa" : bag.Look.Name;
                path.Add(new BagCrumb(bag.Look.Serial, name));
                current = bag.Container;
            }
            path.Reverse();
            return path;
        }

        /// <summary>Opens the backpack or one of the nested bags inside it.</summary>
        public bool Open(uint serial)
        {
            if (serial == 0 || Root == 0)
                return false;
            if (serial == Root)
            {
                OpenBag = Root;
                return true;
            }
            if (Find(serial) is not { IsContainer: true } || !Reachable(serial))
                return false;
            OpenBag = serial;
            return true;
        }

        /// <summary>Moves up one level toward the backpack, keeping focus on the bag that was left.</summary>
        public bool GoUp()
        {
            if (!CanGoUp)
                return false;
            uint leaving = CurrentBag;
            BagItem? bag = Find(leaving);
            OpenBag = bag is { } found && found.Container != 0 ? found.Container : Root;
            Selected = leaving;
            return true;
        }

        /// <summary>
        /// The items shown in the grid right now. Without a search, the direct contents of the open bag;
        /// with a search, every matching item inside it and its opened nested bags.
        /// </summary>
        public IReadOnlyList<BagItem> Visible()
        {
            uint current = CurrentBag;
            if (current == 0)
                return Array.Empty<BagItem>();

            List<BagItem> items;
            if (!Searching)
            {
                items = All.Where(item => item.Container == current).ToList();
            }
            else
            {
                HashSet<uint> scope = Subtree(current);
                items = All.Where(item => scope.Contains(item.Container) && Matches(item, Search)).ToList();
            }

            return Sort(current, items);
        }

        /// <summary>What is shown, each kind under its name when that is the order, and all of it as one group when it is another.</summary>
        public IReadOnlyList<ItemGroup> Groups(IReadOnlyList<BagItem> visible) =>
            Order == BagOrder.Type ? ItemKindModel.Groups(visible) : new[] { new ItemGroup("", visible) };

        /// <summary>Total items in the open bag (or in its whole subtree while searching).</summary>
        public int ScopeCount()
        {
            uint current = CurrentBag;
            if (current == 0)
                return 0;
            if (!Searching)
                return All.Count(item => item.Container == current);
            HashSet<uint> scope = Subtree(current);
            return All.Count(item => scope.Contains(item.Container));
        }

        /// <summary>The selected item, or null when nothing visible is selected.</summary>
        public BagItem? Picked(IReadOnlyList<BagItem> visible)
        {
            if (Selected == 0)
                return null;
            for (int i = 0; i < visible.Count; i++)
                if (visible[i].Look.Serial == Selected)
                    return visible[i];
            return null;
        }

        /// <summary>What is worn where the picked item would go, with the shard's lines for it; an empty name when nothing is.</summary>
        public (string Name, string Details) Worn { get; set; } = ("", "");

        /// <summary>Under the name of an item: what kind it is, how many there are, and which bag it is in when a search found it elsewhere.</summary>
        public string KindText(BagItem item)
        {
            var parts = new List<string> { item.IsContainer ? "Bolsa" : ItemKindModel.One(item.Kind) };
            if (item.IsContainer)
                parts.Add(item.Opened ? Words.Count(item.ChildCount, "item", "itens") : "abra para ver");
            else if (item.Look.Amount > 1)
                parts.Add(Words.Number(item.Look.Amount));
            if (Searching && item.Container != CurrentBag && !string.IsNullOrWhiteSpace(item.BagName))
                parts.Add($"em {item.BagName}");
            return string.Join(" · ", parts.Where(part => part.Length > 0));
        }

        /// <summary>Whether an item is a pile that can be split.</summary>
        public static bool CanSplit(BagItem item) => item.Stackable && item.Look.Amount > 1;

        /// <summary>Whether an item matches a search by its name or its property lines.</summary>
        public static bool Matches(BagItem item, string looked)
        {
            if (string.IsNullOrWhiteSpace(looked))
                return true;
            string combined = string.IsNullOrEmpty(item.Details) ? item.Look.Name : $"{item.Look.Name} {item.Details}";
            return Words.Has(combined, looked);
        }

        public static string OrderName(BagOrder order) => order switch
        {
            BagOrder.Name => "Nome",
            BagOrder.Type => "Tipo",
            BagOrder.Amount => "Quantidade",
            _ => "Chegada",
        };

        public static BagOrder NextOrder(BagOrder order) => order switch
        {
            BagOrder.Type => BagOrder.Name,
            BagOrder.Name => BagOrder.Amount,
            BagOrder.Amount => BagOrder.Default,
            _ => BagOrder.Type,
        };

        public static BagOrder ParseOrder(string saved) =>
            Enum.TryParse(saved, ignoreCase: true, out BagOrder parsed) && Enum.IsDefined(parsed) ? parsed : BagOrder.Type;

        public string WeightText() => WeightMax > 0
            ? $"{Words.Number(Weight)} / {Words.Number(WeightMax)} pedras"
            : $"{Words.Number(Weight)} pedras";

        public string GoldText() => $"Ouro: {Words.Number(Gold)}";

        public string SummaryText(int shown, int total) => Searching
            ? $"{Words.Count(shown, "encontrado", "encontrados")} de {Words.Count(total, "item", "itens")}"
            : Words.Count(total, "item", "itens");

        /// <summary>Replaces the current snapshot from the world or from sample data.</summary>
        public void Reset(uint root, string rootName, bool rootOpened, int weight, int weightMax, long gold, uint held, string heldName)
        {
            Root = root;
            RootName = string.IsNullOrWhiteSpace(rootName) ? "Mochila" : rootName;
            RootOpened = rootOpened;
            Weight = weight;
            WeightMax = weightMax;
            Gold = gold;
            Held = held;
            HeldName = heldName ?? "";
            All.Clear();
        }

        /// <summary>
        /// Sample data for <c>tools/dss_ui cards</c>: long accented names, big stacks, nested bags,
        /// dyed items and enough items to scroll.
        /// </summary>
        public void Sample()
        {
            Reset(root: 1, rootName: "Mochila", rootOpened: true, weight: 342, weightMax: 400, gold: 12_450, held: 0, heldName: "");
            Order = BagOrder.Type;
            Search = "";
            OpenBag = 1;
            Selected = 106;
            Worn = ("Machadinha gasta", "Peso: 4 pedras\nDano: 11–14\nDurabilidade: 12 / 60");

            All.Add(new BagItem(new ItemLook(100, 0x0E76, 0x0044, false, 1, "Bolsa de poções e reagentes raros"), 1, true, false, 4, true, "Peso: 18 pedras\n4 itens dentro", "Mochila"));
            All.Add(new BagItem(new ItemLook(101, 0x0E76, 0x0058, false, 1, "Sacola de ferramentas de ferreiro"), 1, true, false, 2, true, "Peso: 12 pedras\n2 itens dentro", "Mochila"));
            All.Add(new BagItem(new ItemLook(102, 0x0E76, 0x0030, false, 1, "Bolsinha vazia"), 1, true, false, 0, true, "Peso: 2 pedras\n0 itens", "Mochila"));
            All.Add(new BagItem(new ItemLook(103, 0x0EEF, 0, false, 12_450, "Moedas de ouro"), 1, false, true, 0, false, "Peso: 25 pedras", "Mochila"));
            All.Add(new BagItem(new ItemLook(104, 0x0F0C, 0, false, 27, "Poção de cura maior concentrada do Labirinto"), 1, false, true, 0, false, "Peso: 27 pedras\nRestaura vida imediatamente\nIntervalo de uso: 10 segundos", "Mochila"));
            All.Add(new BagItem(new ItemLook(105, 0x0E21, 0, false, 250, "Bandagens limpas"), 1, false, true, 0, false, "Peso: 25 pedras\nUsada para curar ferimentos", "Mochila"));
            All.Add(new BagItem(new ItemLook(106, 0x0F5E, 0, false, 1, "Espada longa excepcional de aço temperado"), 1, false, false, 0, false, "Peso: 7 pedras\nDano: 15–18\nDurabilidade: 84 / 90\nAbençoada", "Mochila"));
            All.Add(new BagItem(new ItemLook(107, 0x1F03, 0x0026, false, 1, "Manto carmesim"), 1, false, false, 0, false, "Peso: 3 pedras", "Mochila"));
            All.Add(new BagItem(new ItemLook(108, 0x1415, 0x0480, false, 1, "Peitoral de placas"), 1, false, false, 0, false, "Peso: 10 pedras\nArmadura: 40", "Mochila"));
            All.Add(new BagItem(new ItemLook(109, 0x1B76, 0, false, 1, "Escudo pesado"), 1, false, false, 0, false, "Peso: 8 pedras", "Mochila"));
            All.Add(new BagItem(new ItemLook(110, 0x0F07, 0, false, 8, "Poção de antídoto"), 1, false, true, 0, false, "Peso: 8 pedras\nCura veneno", "Mochila"));
            All.Add(new BagItem(new ItemLook(111, 0x0F0B, 0, false, 12, "Poção de vigor"), 1, false, true, 0, false, "Peso: 12 pedras", "Mochila"));
            All.Add(new BagItem(new ItemLook(112, 0x0F0A, 0, false, 4, "Poção de veneno"), 1, false, true, 0, false, "Peso: 4 pedras", "Mochila"));
            All.Add(new BagItem(new ItemLook(113, 0x09D0, 0, false, 14, "Maçã vermelha"), 1, false, true, 0, false, "Peso: 14 pedras", "Mochila"));
            All.Add(new BagItem(new ItemLook(114, 0x103B, 0, false, 5, "Pão fresco"), 1, false, true, 0, false, "Peso: 5 pedras", "Mochila"));
            All.Add(new BagItem(new ItemLook(115, 0x09B7, 0, false, 6, "Ave assada"), 1, false, true, 0, false, "Peso: 6 pedras", "Mochila"));
            All.Add(new BagItem(new ItemLook(116, 0x1BF2, 0, false, 50, "Lingote de ferro"), 1, false, true, 0, false, "Peso: 5 pedras", "Mochila"));
            All.Add(new BagItem(new ItemLook(117, 0x1BDD, 0, false, 20, "Tora de madeira"), 1, false, true, 0, false, "Peso: 40 pedras", "Mochila"));
            All.Add(new BagItem(new ItemLook(118, 0x19B9, 0, false, 3, "Minério de ferro"), 1, false, true, 0, false, "Peso: 36 pedras", "Mochila"));
            All.Add(new BagItem(new ItemLook(119, 0x0F3F, 0, false, 1_500, "Flechas de pena branca"), 1, false, true, 0, false, "Peso: 15 pedras", "Mochila"));
            All.Add(new BagItem(new ItemLook(120, 0x0E86, 0, false, 1, "Picareta"), 1, false, false, 0, false, "Peso: 11 pedras", "Mochila"));
            All.Add(new BagItem(new ItemLook(121, 0x13E3, 0, false, 1, "Martelo de ferreiro"), 1, false, false, 0, false, "Peso: 4 pedras", "Mochila"));
            All.Add(new BagItem(new ItemLook(122, 0x1034, 0, false, 1, "Serra"), 1, false, false, 0, false, "Peso: 2 pedras", "Mochila"));
            All.Add(new BagItem(new ItemLook(123, 0x0F43, 0, false, 1, "Machadinha"), 1, false, false, 0, false, "Peso: 4 pedras", "Mochila"));
            All.Add(new BagItem(new ItemLook(124, 0x0E9B, 0, false, 1, "Pilão e almofariz"), 1, false, false, 0, false, "Peso: 1 pedra", "Mochila"));
            All.Add(new BagItem(new ItemLook(125, 0x13FF, 0, false, 1, "Katana"), 1, false, false, 0, false, "Peso: 6 pedras", "Mochila"));
            All.Add(new BagItem(new ItemLook(126, 0x1401, 0, false, 1, "Adaga kryss"), 1, false, false, 0, false, "Peso: 2 pedras", "Mochila"));
            All.Add(new BagItem(new ItemLook(127, 0x0F5C, 0, false, 1, "Maça de aço"), 1, false, false, 0, false, "Peso: 14 pedras", "Mochila"));
            All.Add(new BagItem(new ItemLook(128, 0x0E89, 0, false, 1, "Cajado de carvalho"), 1, false, false, 0, false, "Peso: 4 pedras", "Mochila"));
            All.Add(new BagItem(new ItemLook(129, 0x0F4D, 0, false, 1, "Alabarda"), 1, false, false, 0, false, "Peso: 7 pedras", "Mochila"));
            All.Add(new BagItem(new ItemLook(130, 0x1412, 0x0480, false, 1, "Elmo de placas"), 1, false, false, 0, false, "Peso: 5 pedras", "Mochila"));
            All.Add(new BagItem(new ItemLook(131, 0x1413, 0x0480, false, 1, "Gorgel de placas"), 1, false, false, 0, false, "Peso: 2 pedras", "Mochila"));
            All.Add(new BagItem(new ItemLook(132, 0x1410, 0x0480, false, 1, "Braçadeiras de placas"), 1, false, false, 0, false, "Peso: 5 pedras", "Mochila"));
            All.Add(new BagItem(new ItemLook(133, 0x1414, 0x0480, false, 1, "Manoplas de placas"), 1, false, false, 0, false, "Peso: 2 pedras", "Mochila"));
            All.Add(new BagItem(new ItemLook(134, 0x1411, 0x0480, false, 1, "Grevas de placas"), 1, false, false, 0, false, "Peso: 7 pedras", "Mochila"));
            All.Add(new BagItem(new ItemLook(135, 0x0F7A, 0, false, 80, "Pérola negra"), 1, false, true, 0, false, "Peso: 8 pedras", "Mochila"));
            All.Add(new BagItem(new ItemLook(136, 0x0F7B, 0, false, 65, "Musgo de sangue"), 1, false, true, 0, false, "Peso: 6 pedras", "Mochila"));
            All.Add(new BagItem(new ItemLook(137, 0x0F84, 0, false, 90, "Alho"), 1, false, true, 0, false, "Peso: 9 pedras", "Mochila"));
            All.Add(new BagItem(new ItemLook(138, 0x0F85, 0, false, 70, "Ginseng"), 1, false, true, 0, false, "Peso: 7 pedras", "Mochila"));
            All.Add(new BagItem(new ItemLook(139, 0x0F86, 0, false, 45, "Raiz de mandrágora"), 1, false, true, 0, false, "Peso: 5 pedras", "Mochila"));
            All.Add(new BagItem(new ItemLook(140, 0x0F88, 0, false, 30, "Erva-moura"), 1, false, true, 0, false, "Peso: 3 pedras", "Mochila"));
            All.Add(new BagItem(new ItemLook(141, 0x0F8C, 0, false, 55, "Cinza sulfurosa"), 1, false, true, 0, false, "Peso: 5 pedras", "Mochila"));
            All.Add(new BagItem(new ItemLook(142, 0x0F8D, 0, false, 40, "Seda de aranha"), 1, false, true, 0, false, "Peso: 4 pedras", "Mochila"));
            All.Add(new BagItem(new ItemLook(143, 0x0E79, 0x0021, false, 1, "Algibeira vermelha"), 1, true, false, 0, true, "Peso: 1 pedra", "Mochila"));

            // Enough extra items to exercise vertical scrolling at both scale 1 and scale 2.
            ushort[] extraGraphics = { 0x0F0C, 0x0F07, 0x0F0B, 0x09D0, 0x103B, 0x1BF2, 0x1BDD, 0x0F7A, 0x0F84, 0x0F85 };
            string[] extraNames = { "Frasco de cura", "Frasco de antídoto", "Frasco de vigor", "Maçã verde", "Pão de viagem", "Barra de ferro", "Lenha seca", "Reagente raro", "Ramo de alho", "Raiz fresca" };
            for (int i = 0; i < 40; i++)
            {
                int kind = i % extraGraphics.Length;
                All.Add(new BagItem(
                    new ItemLook((uint) (150 + i), extraGraphics[kind], (ushort) (kind == 3 ? 0x0044 : 0), false, (i % 7) + 1, $"{extraNames[kind]} #{i + 1}"),
                    1, false, true, 0, false, "Peso: 1 pedra", "Mochila"));
            }

            // Nested items inside the reagent bag (100) and tool bag (101) so search and drill-down work on sample data too.
            All.Add(new BagItem(new ItemLook(200, 0x0F0C, 0, false, 10, "Poção de cura menor"), 100, false, true, 0, false, "Peso: 10 pedras", "Bolsa de poções e reagentes raros"));
            All.Add(new BagItem(new ItemLook(201, 0x0F7A, 0, false, 35, "Pérola negra"), 100, false, true, 0, false, "Peso: 3 pedras", "Bolsa de poções e reagentes raros"));
            All.Add(new BagItem(new ItemLook(202, 0x0F86, 0, false, 20, "Raiz de mandrágora"), 100, false, true, 0, false, "Peso: 2 pedras", "Bolsa de poções e reagentes raros"));
            All.Add(new BagItem(new ItemLook(203, 0x0F8C, 0, false, 15, "Cinza sulfurosa"), 100, false, true, 0, false, "Peso: 2 pedras", "Bolsa de poções e reagentes raros"));
            All.Add(new BagItem(new ItemLook(204, 0x0E86, 0, false, 1, "Picareta reserva"), 101, false, false, 0, false, "Peso: 11 pedras", "Sacola de ferramentas de ferreiro"));
            All.Add(new BagItem(new ItemLook(205, 0x13E3, 0, false, 1, "Martelo reserva"), 101, false, false, 0, false, "Peso: 4 pedras", "Sacola de ferramentas de ferreiro"));
            SortSample();
        }

        /// <summary>Gives made-up items their kind, as the client's data does for real ones.</summary>
        internal void SortSample()
        {
            for (int i = 0; i < All.Count; i++)
            {
                ushort graphic = All[i].Look.Graphic;
                ItemUse use = graphic switch
                {
                    0x1F03 => ItemUse.Clothes,
                    0x1B76 or (>= 0x1410 and <= 0x1415) => ItemUse.Armour,
                    0x0F5E or 0x0F43 or 0x13FF or 0x1401 or 0x0F5C or 0x0E89 or 0x0F4D => ItemUse.Weapon,
                    _ => ItemUse.None,
                };
                All[i] = All[i] with { Kind = ItemKindModel.Of(graphic, All[i].IsContainer, use) };
            }
        }

        private BagItem? Find(uint serial)
        {
            for (int i = 0; i < All.Count; i++)
                if (All[i].Look.Serial == serial)
                    return All[i];
            return null;
        }

        private bool Reachable(uint serial)
        {
            var seen = new HashSet<uint>();
            uint at = serial;
            for (int depth = 0; depth < MaxDepth && at != 0 && seen.Add(at); depth++)
            {
                if (at == Root)
                    return true;
                if (Find(at) is not { } item)
                    return false;
                at = item.Container;
            }
            return false;
        }

        private HashSet<uint> Subtree(uint container)
        {
            var set = new HashSet<uint> { container };
            var queue = new Queue<uint>();
            queue.Enqueue(container);
            while (queue.Count > 0)
            {
                uint current = queue.Dequeue();
                for (int i = 0; i < All.Count; i++)
                {
                    BagItem item = All[i];
                    if (item.IsContainer && item.Container == current && set.Add(item.Look.Serial))
                        queue.Enqueue(item.Look.Serial);
                }
            }
            return set;
        }

        private IReadOnlyList<BagItem> Sort(uint current, List<BagItem> items)
        {
            switch (Order)
            {
                case BagOrder.Name:
                    items.Sort((a, b) =>
                    {
                        int byName = string.Compare(Words.Plain(a.Look.Name), Words.Plain(b.Look.Name), StringComparison.Ordinal);
                        return byName != 0 ? byName : a.Look.Serial.CompareTo(b.Look.Serial);
                    });
                    return items;

                case BagOrder.Type:
                    items.Sort((a, b) =>
                    {
                        int byKind = a.Kind.CompareTo(b.Kind);
                        if (byKind != 0) return byKind;
                        int byGraphic = a.Look.Graphic.CompareTo(b.Look.Graphic);
                        if (byGraphic != 0) return byGraphic;
                        int byHue = a.Look.Hue.CompareTo(b.Look.Hue);
                        if (byHue != 0) return byHue;
                        int byName = string.Compare(Words.Plain(a.Look.Name), Words.Plain(b.Look.Name), StringComparison.Ordinal);
                        return byName != 0 ? byName : a.Look.Serial.CompareTo(b.Look.Serial);
                    });
                    return items;

                case BagOrder.Amount:
                    items.Sort((a, b) =>
                    {
                        int byAmount = b.Look.Amount.CompareTo(a.Look.Amount);
                        if (byAmount != 0) return byAmount;
                        int byName = string.Compare(Words.Plain(a.Look.Name), Words.Plain(b.Look.Name), StringComparison.Ordinal);
                        return byName != 0 ? byName : a.Look.Serial.CompareTo(b.Look.Serial);
                    });
                    return items;

                default:
                    if (Searching)
                    {
                        items.Sort((a, b) =>
                        {
                            int byHere = (b.Container == current).CompareTo(a.Container == current);
                            if (byHere != 0) return byHere;
                            int byName = string.Compare(Words.Plain(a.Look.Name), Words.Plain(b.Look.Name), StringComparison.Ordinal);
                            return byName != 0 ? byName : a.Look.Serial.CompareTo(b.Look.Serial);
                        });
                        return items;
                    }
                    return StableOrder(current, items);
            }
        }

        private List<BagItem> StableOrder(uint container, List<BagItem> items)
        {
            if (!_slots.TryGetValue(container, out List<uint> order))
                _slots[container] = order = new List<uint>();

            var bySerial = new Dictionary<uint, BagItem>(items.Count);
            foreach (BagItem item in items)
                bySerial[item.Look.Serial] = item;

            order.RemoveAll(serial => !bySerial.ContainsKey(serial));
            var known = new HashSet<uint>(order);
            foreach (BagItem item in items)
                if (known.Add(item.Look.Serial))
                    order.Add(item.Look.Serial);

            var laid = new List<BagItem>(order.Count);
            foreach (uint serial in order)
                laid.Add(bySerial[serial]);
            return laid;
        }
    }
}
