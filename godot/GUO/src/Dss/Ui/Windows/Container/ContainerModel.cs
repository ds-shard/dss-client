// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using GUO.Dss.Ui.Kit;

namespace GUO.Dss.Ui
{
    /// <summary>Which side of the dual-pane container window an item or action belongs to.</summary>
    internal enum ContainerSide
    {
        Source,
        Backpack,
    }

    /// <summary>What kind of container is open on the left side of the window.</summary>
    internal enum ContainerKind
    {
        Container,
        Corpse,
        Bank,
    }

    /// <summary>
    /// What the dual-pane container window shows and decides, without Godot or the world, so
    /// <c>tools/dss_tests</c> can check it: both sides, shared search and sort order, titles,
    /// weight parsing, nested bags and transfer targeting.
    /// </summary>
    internal sealed partial class ContainerModel
    {
        private string _search = "";
        private BagOrder _order = BagOrder.Type;
        private uint _held;
        private string _heldName = "";

        public BagModel Source { get; } = new();
        public BagModel Backpack { get; } = new();
        public ContainerKind Kind { get; set; } = ContainerKind.Container;
        public string SourceWeightText { get; set; } = "";
        public ContainerSide ActiveSide { get; set; } = ContainerSide.Source;

        public string Search
        {
            get => _search;
            set
            {
                _search = value ?? "";
                Source.Search = _search;
                Backpack.Search = _search;
            }
        }

        public BagOrder Order
        {
            get => _order;
            set
            {
                _order = value;
                Source.Order = value;
                Backpack.Order = value;
            }
        }

        public uint Held
        {
            get => _held;
            set
            {
                _held = value;
                Source.Held = value;
                Backpack.Held = value;
            }
        }

        public string HeldName
        {
            get => _heldName;
            set
            {
                _heldName = value ?? "";
                Source.HeldName = _heldName;
                Backpack.HeldName = _heldName;
            }
        }

        public bool Searching => !string.IsNullOrWhiteSpace(_search);

        public BagModel Side(ContainerSide side) => side == ContainerSide.Source ? Source : Backpack;

        public static ContainerSide Other(ContainerSide side) =>
            side == ContainerSide.Source ? ContainerSide.Backpack : ContainerSide.Source;

        public void Select(ContainerSide side, uint serial)
        {
            ActiveSide = side;
            Side(side).Selected = serial;
        }

        public bool ClearSearch()
        {
            if (!Searching)
                return false;
            Search = "";
            return true;
        }

        /// <summary>The currently selected item across both sides, preferring the active side.</summary>
        public (ContainerSide Side, BagItem Item)? Picked(
            IReadOnlyList<BagItem> sourceVisible,
            IReadOnlyList<BagItem> packVisible)
        {
            IReadOnlyList<BagItem> primary = ActiveSide == ContainerSide.Source ? sourceVisible : packVisible;
            IReadOnlyList<BagItem> secondary = ActiveSide == ContainerSide.Source ? packVisible : sourceVisible;

            if (Side(ActiveSide).Picked(primary) is { } first)
                return (ActiveSide, first);

            ContainerSide other = Other(ActiveSide);
            if (Side(other).Picked(secondary) is { } second)
                return (other, second);

            return null;
        }

        /// <summary>The container serial on the opposite side that receives a transferred item.</summary>
        public uint TargetBag(ContainerSide from) => Side(Other(from)).CurrentBag;

        /// <summary>What it is drawn as.</summary>
        public static VesselKind VesselOf(ContainerKind kind) => kind switch
        {
            ContainerKind.Bank => VesselKind.Strongbox,
            ContainerKind.Corpse => VesselKind.Corpse,
            _ => VesselKind.Chest,
        };

        public static string ShortLabel(ContainerKind kind) => kind switch
        {
            ContainerKind.Bank => "Banco",
            ContainerKind.Corpse => "Corpo",
            _ => "Baú",
        };

        public static string TitleFor(ContainerKind kind, string rawName)
        {
            if (kind == ContainerKind.Bank)
                return "Banco";

            string cleaned = (rawName ?? "").Trim();
            if (kind == ContainerKind.Corpse)
            {
                string plain = Words.Plain(cleaned);
                if (plain.Length == 0 || plain is "corpse" or "corpo" or "a corpse" or "um corpo")
                    return "Corpo";
                return Capitalize(cleaned);
            }

            return cleaned.Length == 0 ? "Baú" : Capitalize(cleaned);
        }

        public static string TransferVerb(ContainerSide from) =>
            from == ContainerSide.Source ? "Pegar →" : "← Guardar";

        public static string DropLabel(ContainerKind kind) => kind switch
        {
            ContainerKind.Bank => "No Banco",
            ContainerKind.Corpse => "No Corpo",
            _ => "No Baú",
        };

        /// <summary>Extracts container weight from shard OPL lines, formatted in Portuguese, or empty if unknown.</summary>
        public static string ParseWeight(string oplData)
        {
            if (string.IsNullOrWhiteSpace(oplData))
                return "";

            foreach (string rawLine in oplData.Split('\n'))
            {
                string line = rawLine.Trim();
                if (line.Length == 0)
                    continue;
                string plain = Words.Plain(line);
                if (!plain.Contains("stone") && !plain.Contains("pedra") && !plain.Contains("weight") && !plain.Contains("peso"))
                    continue;

                Match ratio = RatioWeightRegex().Match(line);
                if (ratio.Success && long.TryParse(ratio.Groups[1].Value, out long cur) && long.TryParse(ratio.Groups[2].Value, out long max))
                    return $"{Words.Number(cur)} / {Words.Number(max)} pedras";

                Match single = SingleWeightRegex().Match(line);
                if (single.Success && long.TryParse(single.Groups[1].Value, out long weight))
                    return Words.Count(weight, "pedra", "pedras");
            }
            return "";
        }

        public void Reset(
            uint sourceRoot,
            string sourceName,
            ContainerKind kind,
            bool sourceOpened,
            string sourceWeight,
            uint packRoot,
            bool packOpened,
            int playerWeight,
            int playerWeightMax,
            long playerGold,
            uint held,
            string heldName)
        {
            Kind = kind;
            SourceWeightText = sourceWeight ?? "";
            _held = held;
            _heldName = heldName ?? "";

            string title = TitleFor(kind, sourceName);
            Source.Reset(sourceRoot, title, sourceOpened, 0, 0, 0, held, _heldName);
            Source.Search = _search;
            Source.Order = _order;

            Backpack.Reset(packRoot, "Mochila", packOpened, playerWeight, playerWeightMax, playerGold, held, _heldName);
            Backpack.Search = _search;
            Backpack.Order = _order;
        }

        /// <summary>
        /// Sample data for <c>tools/dss_ui cards</c>: long accented names, big stacks, nested bags,
        /// dyed items, weight strings and enough items on both sides to scroll at scale 1 and scale 2.
        /// </summary>
        public void Sample()
        {
            Reset(
                sourceRoot: 500,
                sourceName: "Baú de madeira reforçado",
                kind: ContainerKind.Container,
                sourceOpened: true,
                sourceWeight: "185 / 400 pedras",
                packRoot: 1,
                packOpened: true,
                playerWeight: 386,
                playerWeightMax: 400,
                playerGold: 12_450,
                held: 0,
                heldName: "");
            Order = BagOrder.Type;
            Search = "";
            Source.OpenBag = 500;
            Backpack.OpenBag = 1;
            Select(ContainerSide.Source, 504);

            Source.All.Add(new BagItem(new ItemLook(501, 0x0E76, 0x0044, false, 1, "Bolsa de poções e reagentes raros"), 500, true, false, 3, true, "Peso: 18 pedras\n3 itens dentro", "Baú de madeira reforçado"));
            Source.All.Add(new BagItem(new ItemLook(502, 0x0E76, 0x0058, false, 1, "Sacola de ferramentas vazia"), 500, true, false, 0, true, "Peso: 2 pedras\n0 itens dentro", "Baú de madeira reforçado"));
            Source.All.Add(new BagItem(new ItemLook(503, 0x0EEF, 0, false, 12_450, "Moedas de ouro"), 500, false, true, 0, false, "Peso: 25 pedras", "Baú de madeira reforçado"));
            Source.All.Add(new BagItem(new ItemLook(504, 0x0F0C, 0, false, 27, "Poção de cura maior concentrada do Labirinto"), 500, false, true, 0, false, "Peso: 27 pedras\nRestaura vida imediatamente", "Baú de madeira reforçado"));
            Source.All.Add(new BagItem(new ItemLook(505, 0x0F5E, 0, false, 1, "Espada longa excepcional de aço temperado"), 500, false, false, 0, false, "Peso: 7 pedras\nDano: 15–18", "Baú de madeira reforçado"));
            Source.All.Add(new BagItem(new ItemLook(506, 0x0E21, 0, false, 250, "Bandagens limpas"), 500, false, true, 0, false, "Peso: 25 pedras", "Baú de madeira reforçado"));
            Source.All.Add(new BagItem(new ItemLook(507, 0x1F03, 0x0026, false, 1, "Manto carmesim"), 500, false, false, 0, false, "Peso: 3 pedras", "Baú de madeira reforçado"));
            Source.All.Add(new BagItem(new ItemLook(508, 0x1415, 0x0480, false, 1, "Peitoral de placas"), 500, false, false, 0, false, "Peso: 10 pedras\nArmadura: 40", "Baú de madeira reforçado"));
            Source.All.Add(new BagItem(new ItemLook(509, 0x1B76, 0, false, 1, "Escudo pesado"), 500, false, false, 0, false, "Peso: 8 pedras", "Baú de madeira reforçado"));
            Source.All.Add(new BagItem(new ItemLook(510, 0x0F3F, 0, false, 1_500, "Flechas de pena branca"), 500, false, true, 0, false, "Peso: 15 pedras", "Baú de madeira reforçado"));

            ushort[] chestGraphics = { 0x0F07, 0x0F0B, 0x0F0A, 0x09D0, 0x103B, 0x1BF2, 0x1BDD, 0x0F7A, 0x0F84, 0x0F85 };
            string[] chestNames = { "Poção de antídoto", "Poção de vigor", "Poção de veneno", "Maçã vermelha", "Pão fresco", "Lingote de ferro", "Tora de madeira", "Pérola negra", "Alho", "Ginseng" };
            for (int i = 0; i < 54; i++)
            {
                int kind = i % chestGraphics.Length;
                Source.All.Add(new BagItem(
                    new ItemLook((uint) (520 + i), chestGraphics[kind], (ushort) (kind == 3 ? 0x0021 : 0), false, (i % 9) + 2, $"{chestNames[kind]} #{i + 1}"),
                    500, false, true, 0, false, "Peso: 2 pedras", "Baú de madeira reforçado"));
            }

            Source.All.Add(new BagItem(new ItemLook(590, 0x0F86, 0, false, 20, "Raiz de mandrágora"), 501, false, true, 0, false, "Peso: 2 pedras", "Bolsa de poções e reagentes raros"));
            Source.All.Add(new BagItem(new ItemLook(591, 0x0F8C, 0, false, 15, "Cinza sulfurosa"), 501, false, true, 0, false, "Peso: 2 pedras", "Bolsa de poções e reagentes raros"));
            Source.All.Add(new BagItem(new ItemLook(592, 0x0F8D, 0, false, 40, "Seda de aranha"), 501, false, true, 0, false, "Peso: 4 pedras", "Bolsa de poções e reagentes raros"));

            Backpack.All.Add(new BagItem(new ItemLook(100, 0x0E76, 0x0044, false, 1, "Bolsa de cura"), 1, true, false, 2, true, "Peso: 10 pedras\n2 itens dentro", "Mochila"));
            Backpack.All.Add(new BagItem(new ItemLook(101, 0x0E86, 0, false, 1, "Picareta"), 1, false, false, 0, false, "Peso: 11 pedras", "Mochila"));
            Backpack.All.Add(new BagItem(new ItemLook(102, 0x13E3, 0, false, 1, "Martelo de ferreiro"), 1, false, false, 0, false, "Peso: 4 pedras", "Mochila"));
            Backpack.All.Add(new BagItem(new ItemLook(103, 0x0F43, 0, false, 1, "Machadinha"), 1, false, false, 0, false, "Peso: 4 pedras", "Mochila"));
            Backpack.All.Add(new BagItem(new ItemLook(104, 0x0E9B, 0, false, 1, "Pilão e almofariz"), 1, false, false, 0, false, "Peso: 1 pedra", "Mochila"));
            Backpack.All.Add(new BagItem(new ItemLook(105, 0x13FF, 0, false, 1, "Katana"), 1, false, false, 0, false, "Peso: 6 pedras", "Mochila"));
            Backpack.All.Add(new BagItem(new ItemLook(106, 0x1401, 0, false, 1, "Adaga kryss"), 1, false, false, 0, false, "Peso: 2 pedras", "Mochila"));
            Backpack.All.Add(new BagItem(new ItemLook(107, 0x09B7, 0, false, 6, "Ave assada"), 1, false, true, 0, false, "Peso: 6 pedras", "Mochila"));
            Backpack.All.Add(new BagItem(new ItemLook(108, 0x19B9, 0, false, 3, "Minério de ferro"), 1, false, true, 0, false, "Peso: 36 pedras", "Mochila"));
            for (int i = 0; i < 48; i++)
            {
                int kind = i % chestGraphics.Length;
                Backpack.All.Add(new BagItem(
                    new ItemLook((uint) (120 + i), chestGraphics[kind], 0, false, (i % 5) + 1, $"{chestNames[kind]} da bolsa #{i + 1}"),
                    1, false, true, 0, false, "Peso: 1 pedra", "Mochila"));
            }
            Backpack.All.Add(new BagItem(new ItemLook(200, 0x0E21, 0, false, 50, "Bandagens"), 100, false, true, 0, false, "Peso: 5 pedras", "Bolsa de cura"));
            Backpack.All.Add(new BagItem(new ItemLook(201, 0x0F0C, 0, false, 5, "Poção de cura"), 100, false, true, 0, false, "Peso: 5 pedras", "Bolsa de cura"));
            Source.SortSample();
            Backpack.SortSample();
        }

        private static string Capitalize(string text)
        {
            if (string.IsNullOrEmpty(text))
                return text;
            return char.IsLower(text[0]) ? char.ToUpper(text[0]) + text[1..] : text;
        }

        [GeneratedRegex(@"(\d+)\s*/\s*(\d+)\s*(?:stones?|pedras?)", RegexOptions.IgnoreCase)]
        private static partial Regex RatioWeightRegex();

        [GeneratedRegex(@"(\d+)\s*(?:stones?|pedras?)", RegexOptions.IgnoreCase)]
        private static partial Regex SingleWeightRegex();
    }
}
