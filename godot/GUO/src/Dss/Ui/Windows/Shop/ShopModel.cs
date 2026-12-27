// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using GUO.Dss.Ui.Kit;

namespace GUO.Dss.Ui
{
    /// <summary>Whether the player buys from a merchant or sells to one.</summary>
    internal enum ShopKind
    {
        Buy,
        Sell,
    }

    /// <summary>
    /// One thing a merchant sells, or would buy from the player. <see cref="ItemLook.Amount"/> is how many
    /// there are, and <paramref name="Price"/> what one of them costs.
    /// </summary>
    internal readonly record struct Ware(ItemLook Look, long Price, bool Animal = false);

    /// <summary>One line of the order.</summary>
    internal readonly record struct OrderLine(Ware Ware, int Amount)
    {
        public long Cost => Ware.Price * Amount;
    }

    /// <summary>What became of the order that was sent.</summary>
    internal enum OrderState
    {
        /// <summary>None was sent, or the last one is over and the player may change it and send another.</summary>
        Open,

        /// <summary>It was sent and the merchant has not answered.</summary>
        Waiting,

        /// <summary>The shard paid for what was sold. A purchase has no such state: the shard closes the shop itself.</summary>
        Settled,
    }

    /// <summary>
    /// What the shop window shows and decides, without Godot or the world, so <c>tools/dss_tests</c> can
    /// check it: the wares and a search over them, how many of each the player wants, what that comes to,
    /// and what the merchant said to it.
    /// </summary>
    internal sealed class ShopModel
    {
        /// <summary>
        /// How long after the merchant spoke the order counts as refused. An order that went through
        /// closes the shop, or pays, together with what the merchant says.
        /// </summary>
        public const ulong SpokeMs = 700;

        /// <summary>How long to wait for a merchant who says nothing.</summary>
        public const ulong SilentMs = 5000;

        private readonly Dictionary<uint, int> _wanted = new();
        private ulong _sentAt, _spokeAt;
        private long _goldThen;
        private string _answer;

        public ShopKind Kind { get; private set; }
        public string Merchant { get; private set; } = "";

        /// <summary>The gold the shard says the player carries.</summary>
        public long Gold { get; private set; }

        public string Search { get; set; } = "";
        public List<Ware> All { get; } = new();
        public OrderState State { get; private set; }

        /// <summary>What the last order came to, in words, or an empty text.</summary>
        public string Outcome { get; private set; } = "";

        public bool Searching => !string.IsNullOrWhiteSpace(Search);

        /// <summary>
        /// The shop as the shard has it now. What the player chose stays, but never more than there is.
        /// </summary>
        public void Read(ShopKind kind, string merchant, long gold, IEnumerable<Ware> wares)
        {
            if (kind != Kind)
                _wanted.Clear();
            Kind = kind;
            Merchant = merchant ?? "";
            Gold = gold;
            All.Clear();
            All.AddRange(wares);
            foreach (uint serial in _wanted.Keys.ToArray())
                Want(serial, _wanted[serial]);
        }

        public IReadOnlyList<Ware> Visible() =>
            Searching ? All.Where(ware => Words.Has(ware.Look.Name, Search)).ToList() : All;

        public bool ClearSearch()
        {
            if (!Searching)
                return false;
            Search = "";
            return true;
        }

        // --- the order -----------------------------------------------------------------------------

        public int Wanted(uint serial) => _wanted.GetValueOrDefault(serial);

        /// <summary>Wants so many of a ware, at most what there is; none takes it off the order.</summary>
        public void Want(uint serial, int amount)
        {
            int most = Math.Min(MostOf(serial), ushort.MaxValue);
            amount = Math.Clamp(amount, 0, most);
            if (amount == 0)
                _wanted.Remove(serial);
            else
                _wanted[serial] = amount;
        }

        public void ClearOrder() => _wanted.Clear();

        /// <summary>The order in the order of the wares, those a search hides too.</summary>
        public IReadOnlyList<OrderLine> Order() =>
            All.Where(ware => Wanted(ware.Look.Serial) > 0).Select(ware => new OrderLine(ware, Wanted(ware.Look.Serial))).ToList();

        public long Total => Order().Sum(line => line.Cost);

        /// <summary>How much of the price is more than the player carries.</summary>
        public long Missing => Kind == ShopKind.Buy ? Math.Max(0, Total - Gold) : 0;

        public bool CanSend => State == OrderState.Open && _wanted.Count > 0;

        /// <summary>The order as the shard takes it.</summary>
        public Tuple<uint, ushort>[] Request() =>
            Order().Select(line => Tuple.Create(line.Ware.Look.Serial, (ushort) line.Amount)).ToArray();

        private int MostOf(uint serial)
        {
            foreach (Ware ware in All)
                if (ware.Look.Serial == serial)
                    return ware.Look.Amount;
            return 0;
        }

        // --- the merchant's answer --------------------------------------------------------------------

        public void Sent(ulong now)
        {
            State = OrderState.Waiting;
            Outcome = "";
            _answer = null;
            (_sentAt, _goldThen) = (now, Gold);
        }

        /// <summary>The merchant said something.</summary>
        public void Heard(string words, ulong now)
        {
            if (State != OrderState.Waiting || string.IsNullOrWhiteSpace(words))
                return;
            _answer = words.Trim();
            _spokeAt = now;
        }

        /// <summary>Looks whether the order that was sent is over.</summary>
        public void Pass(ulong now)
        {
            if (State != OrderState.Waiting)
                return;
            // The shard has no packet for a sale that went through: the gold it pays is what tells.
            if (Kind == ShopKind.Sell && Gold > _goldThen)
            {
                State = OrderState.Settled;
            }
            else if (_answer != null && now - _spokeAt >= SpokeMs)
            {
                State = OrderState.Open;
                Outcome = $"O comerciante disse: \"{_answer}\"";
            }
            else if (_answer == null && now - _sentAt >= SilentMs)
            {
                State = OrderState.Open;
                Outcome = "O comerciante não respondeu. Veja o diário antes de tentar de novo.";
            }
        }

        // --- words ------------------------------------------------------------------------------------

        public string Title => Kind == ShopKind.Buy ? "Comprar" : "Vender";

        public string OrderHeading => Kind == ShopKind.Buy ? "Você leva" : "Você vende";

        public string TotalText => $"{(Kind == ShopKind.Buy ? "Total" : "Você recebe")}: {Coins(Total)}";

        public string GoldText => $"Você carrega: {Coins(Gold)}";

        /// <summary>
        /// The line under the total: what is awaited, what the merchant answered, or that the gold is
        /// short. Whether the order is taken is the merchant's to say, so being short does not stop it.
        /// </summary>
        public string Notice()
        {
            if (State == OrderState.Waiting)
                return "Pedido enviado. Esperando o comerciante...";
            if (Outcome.Length > 0)
                return Outcome;
            if (Missing > 0)
                return $"Ouro insuficiente: faltam {Words.Number(Missing)} no que você carrega.";
            if (_wanted.Count == 0)
                return Kind == ShopKind.Buy ? "Escolha quantos quer de cada coisa." : "Escolha quantos quer vender de cada coisa.";
            return "";
        }

        /// <summary>The second line of a ware: how many there are, and how many of them are wanted.</summary>
        public string StockText(Ware ware)
        {
            string many = Words.Number(ware.Look.Amount);
            string there = Kind == ShopKind.Sell ? $"Você tem {many}" : ware.Animal ? $"Animal · {many} à venda" : $"{many} à venda";
            int wanted = Wanted(ware.Look.Serial);
            return wanted == 0 ? there : $"{there} · {(Kind == ShopKind.Buy ? "leva" : "vende")} {Words.Number(wanted)}";
        }

        public string CountText(int shown) => Searching
            ? $"{Words.Count(shown, "encontrado", "encontrados")} de {Words.Number(All.Count)}"
            : Words.Count(All.Count, "mercadoria", "mercadorias");

        public static string Coins(long gold) => $"{Words.Number(gold)} de ouro";

        /// <summary>Things made up, with the cases that look bad: long names, large prices, a long list, too little gold.</summary>
        public void Sample()
        {
            string[] names =
            {
                "Poção de cura maior concentrada do Labirinto", "Bandagem limpa", "Maçã vermelha", "Pão fresco", "Lingote de ferro",
                "Pérola negra", "Alho", "Ginseng", "Raiz de mandrágora", "Picareta de aço",
            };
            ushort[] looks = { 0x0F0C, 0x0E21, 0x09D0, 0x103B, 0x1BF2, 0x0F7A, 0x0F84, 0x0F85, 0x0F86, 0x0E86 };
            var wares = new List<Ware>
            {
                new(new ItemLook(1, 0x1415, 0x0480, false, 5, "Peitoral de placas excepcional, forjado por um mestre ferreiro"), 128_750),
                new(new ItemLook(2, 0, 0, false, 3, "Cavalo de carga"), 1_250, Animal: true),
            };
            for (int i = 0; i < 38; i++)
                wares.Add(new Ware(new ItemLook((uint) (10 + i), looks[i % 10], 0, false, i % 3 == 0 ? 20 : 999, names[i % 10]), 3 + i * 7));
            _wanted.Clear();
            Read(ShopKind.Buy, "Petronilha, a armeira da Praça Dimensional", 12_450, wares);
            Want(1, 2);
            Want(2, 1);
            Want(10, 12);
            Want(11, 250);
            Want(14, 999);
        }
    }
}
