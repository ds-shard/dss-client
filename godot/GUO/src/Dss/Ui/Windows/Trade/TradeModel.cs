// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using GUO.Dss.Ui.Kit;

namespace GUO.Dss.Ui
{
    /// <summary>One thing on a side of the trade.</summary>
    internal readonly record struct TradeItem(ItemLook Look, bool IsContainer = false, bool Stackable = false, string Details = "");

    /// <summary>Gold and platinum of the bank, as the shard counts them.</summary>
    internal readonly record struct BankCoins(uint Gold, uint Platinum)
    {
        /// <summary>What one platinum is worth. The shard changes one into the other by itself.</summary>
        public const ulong PlatinumValue = 1_000_000_000;

        public bool None => Gold == 0 && Platinum == 0;

        public override string ToString() => Platinum == 0
            ? $"{Words.Number(Gold)} de ouro"
            : $"{Words.Number(Gold)} de ouro e {Words.Number(Platinum)} de platina";
    }

    /// <summary>A trade as the shard says it is at one moment.</summary>
    internal sealed record TradeState(
        IReadOnlyList<TradeItem> Mine,
        IReadOnlyList<TradeItem> Theirs,
        bool MineReady,
        bool TheirsReady,
        BankCoins Balance = default,
        BankCoins TheirCoins = default);

    /// <summary>
    /// What the trade window shows and decides, without Godot or the world, so <c>tools/dss_tests</c> can
    /// check it. Everything in it is what the shard said: being ready is never taken from the press of a
    /// button, and a changed offer is told in words.
    /// </summary>
    internal sealed class TradeModel
    {
        /// <summary>
        /// How long after the other's offer changed the player cannot say "ready": a press that was on
        /// its way when the offer changed must not be taken for the new one.
        /// </summary>
        public const ulong SettlesMs = 1500;

        private static readonly TradeState Nothing = new(Array.Empty<TradeItem>(), Array.Empty<TradeItem>(), false, false);

        private bool _read, _withdrawing;
        private ulong? _changedAt;

        public string Partner { get; set; } = "";
        public TradeState Now { get; private set; } = Nothing;
        public BagModel Pack { get; } = new();

        /// <summary>What the player last asked the shard to put in from the bank. The shard does not say it back.</summary>
        public BankCoins Asked { get; set; }

        /// <summary>What changed since the player last looked, in words, or an empty text.</summary>
        public string Notice { get; private set; } = "";

        /// <summary>Whether the client's own window has places for the bank's gold (its version says).</summary>
        public bool CoinsPossible { get; set; }

        /// <summary>
        /// Whether to show the bank's gold. A shard that knows no such thing never sends a balance, and
        /// then there is nothing to offer and nothing to say.
        /// </summary>
        public bool ShowsCoins => CoinsPossible && !(Now.Balance.None && Now.TheirCoins.None);

        public void Read(TradeState now, ulong time)
        {
            TradeState before = Now;
            Now = now;
            if (!_read)
            {
                _read = true;
                return;
            }
            bool theirs = !Same(before.Theirs, now.Theirs) || before.TheirCoins != now.TheirCoins;
            bool mine = !Same(before.Mine, now.Mine);
            if (theirs)
                _changedAt = time;

            if (!before.MineReady && now.MineReady)
                Notice = "";
            if (theirs)
                Notice = $"A oferta de {Partner} mudou. Confira antes de marcar pronto.";
            else if (mine && (before.MineReady || before.TheirsReady))
                Notice = "Sua oferta mudou: os dois precisam marcar pronto de novo.";
            else if (before.MineReady && !now.MineReady && !_withdrawing && Notice.Length == 0)
                Notice = "O servidor retirou o seu pronto. Veja o diário.";
            if (!now.MineReady)
                _withdrawing = false;
        }

        /// <summary>Whether the player may say "ready", or take it back, now.</summary>
        public bool CanAnswer(ulong time) => Now.MineReady || _changedAt is not { } at || time - at >= SettlesMs;

        /// <summary>The player pressed the button. What to ask of the shard: ready, or no longer.</summary>
        public bool Answer()
        {
            _withdrawing = Now.MineReady;
            return !Now.MineReady;
        }

        /// <summary>
        /// What of the bank's gold can be asked for: no more than the balance the shard sent, as the
        /// client's own window has it.
        /// </summary>
        public BankCoins Affordable(ulong gold, ulong platinum)
        {
            ulong wealth = Now.Balance.Gold + Now.Balance.Platinum * BankCoins.PlatinumValue;
            platinum = Math.Min(platinum, Math.Min(uint.MaxValue, wealth / BankCoins.PlatinumValue));
            gold = Math.Min(gold, Math.Min(uint.MaxValue, wealth - platinum * BankCoins.PlatinumValue));
            return new BankCoins((uint) gold, (uint) platinum);
        }

        /// <summary>A number the player typed, with or without points; what is no number is none.</summary>
        public static ulong Typed(string text)
        {
            string digits = new((text ?? "").Where(char.IsAsciiDigit).ToArray());
            return ulong.TryParse(digits, out ulong number) ? number : 0;
        }

        // --- words ------------------------------------------------------------------------------------

        /// <summary>The whole name is at the top of the window; here the first of it does.</summary>
        public string TheirHeading => Partner.Length == 0 ? "A outra pessoa oferece" : $"{Partner.Split(' ')[0]} oferece";

        public static string ReadyText(bool ready) => ready ? "Pronto" : "Ainda não";

        public string AnswerText => Now.MineReady ? "Tirar o pronto" : "Marcar pronto";

        /// <summary>What the trade waits for.</summary>
        public string Waits()
        {
            if (Now.MineReady && Now.TheirsReady)
                return "Os dois marcaram pronto. Esperando o servidor...";
            if (Now.MineReady)
                return $"Você marcou pronto. Falta {Other}.";
            if (Now.TheirsReady)
                return $"{Capital(Other)} já marcou pronto. Falta você.";
            return "A troca só acontece quando os dois marcarem pronto.";
        }

        private string Other => Partner.Length == 0 ? "a outra pessoa" : Partner;

        private static string Capital(string text) => char.ToUpperInvariant(text[0]) + text[1..];

        public static string CountText(IReadOnlyList<TradeItem> items) =>
            items.Count == 0 ? "Nada ainda" : Words.Count(items.Count, "item", "itens");

        private static bool Same(IReadOnlyList<TradeItem> one, IReadOnlyList<TradeItem> other) =>
            one.Select(Offered).OrderBy(o => o.Serial).SequenceEqual(other.Select(Offered).OrderBy(o => o.Serial));

        /// <summary>What makes an offer another one. Names and properties come later than the item, and change nothing.</summary>
        private static (uint Serial, ushort Graphic, ushort Hue, int Amount) Offered(TradeItem item) =>
            (item.Look.Serial, item.Look.Graphic, item.Look.Hue, item.Look.Amount);

        /// <summary>Things made up, with the cases that look bad: long names, large sums, many things on both sides.</summary>
        public void Sample()
        {
            Partner = "Maximiliana Vasconcelos de Albuquerque";
            CoinsPossible = true;
            Asked = new BankCoins(125_000, 0);
            Pack.Sample();
            var mine = new List<TradeItem>
            {
                new(new ItemLook(900, 0x0EEF, 0, false, 12_450, "Moedas de ouro"), Stackable: true),
                new(new ItemLook(901, 0x0F5E, 0, false, 1, "Espada longa excepcional de aço temperado")),
                new(new ItemLook(902, 0x0E76, 0x0044, false, 1, "Bolsa de poções"), IsContainer: true),
            };
            ushort[] looks = { 0x0F0C, 0x0F07, 0x0F0B, 0x09D0, 0x103B, 0x1BF2, 0x1BDD, 0x0F7A, 0x0F84, 0x0F85 };
            List<TradeItem> theirs = Enumerable.Range(0, 26)
                .Select(i => new TradeItem(new ItemLook((uint) (950 + i), looks[i % 10], 0, false, i * 13 + 1, "Reagente raro"), Stackable: true)).ToList();
            var state = new TradeState(mine, theirs, false, true, new BankCoins(999_999_999, 12), new BankCoins(2_500_000, 3));
            _read = false;
            Read(state with { Theirs = theirs.Skip(1).ToList() }, 0);
            Read(state, 0);
        }
    }
}
