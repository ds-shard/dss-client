// SPDX-License-Identifier: AGPL-3.0-or-later

using GUO.Dss.Ui;
using GUO.Dss.Ui.Kit;

namespace DssTests.Ui;

/// <summary>The trade window's model: both offers, who is ready, a changed offer, and the bank's gold.</summary>
internal static class TradeTests
{
    private static TradeItem Of(uint serial, int amount = 1, string name = "") => new(new ItemLook(serial, 0x0F0C, 0, false, amount, name));

    private static TradeState State(TradeItem[] mine, TradeItem[] theirs, bool me = false, bool them = false, BankCoins balance = default, BankCoins coins = default) =>
        new(mine, theirs, me, them, balance, coins);

    public static void Run(Action<bool, string> check)
    {
        TradeItem[] none = Array.Empty<TradeItem>(), sword = { Of(1) }, gems = { Of(2, 10) };

        // It begins with nothing, and says nothing of a change.
        var trade = new TradeModel { Partner = "Marta Souza" };
        trade.Read(State(none, none), 0);
        check(trade.Notice == "" && trade.CanAnswer(0) && !trade.ShowsCoins, "a new trade has no news");
        check(TradeModel.CountText(none) == "Nada ainda" && TradeModel.CountText(sword) == "1 item", "an empty side says so");
        check(trade.TheirHeading == "Marta oferece" && new TradeModel().TheirHeading == "A outra pessoa oferece", "their side has their first name");

        // Their offer changes: it is told, and a press that was on its way does not count.
        trade.Read(State(none, gems), 1000);
        check(trade.Notice.Contains("Marta Souza mudou"), "their change is told");
        check(!trade.CanAnswer(1000) && !trade.CanAnswer(1000 + TradeModel.SettlesMs - 1) && trade.CanAnswer(1000 + TradeModel.SettlesMs),
            "one cannot say ready right after their offer changed");

        // Being ready is the shard's to say.
        check(trade.Answer() && !trade.Now.MineReady && trade.AnswerText == "Marcar pronto", "a press alone makes nobody ready");
        trade.Read(State(none, gems, me: true), 3000);
        check(trade.Notice == "" && trade.AnswerText == "Tirar o pronto" && trade.Waits().Contains("Falta Marta"), "the shard said ready, and the news are read");

        // The same serial with another amount is another offer; a name that comes later is not.
        trade.Read(State(none, new[] { Of(2, 10, "gemas") }, me: true), 3100);
        check(trade.Notice == "", "a name that comes later changes no offer");
        trade.Read(State(none, new[] { Of(2, 1, "gemas") }), 4000);
        check(trade.Notice.Contains("mudou") && !trade.CanAnswer(4001), "fewer of the same is a change");

        // What I change takes the ready of both back, and stops me from nothing.
        trade.Read(State(none, gems, them: true), 9000);
        trade.Read(State(none, gems, me: true, them: true), 19_000);
        check(trade.Waits().StartsWith("Os dois"), "both are ready");
        trade.Read(State(sword, gems), 20_000);
        check(trade.Notice.StartsWith("Sua oferta mudou") && trade.CanAnswer(20_000), "my own change is told as mine");

        // Taking it back myself is no news; the shard taking it back is.
        trade = new TradeModel { Partner = "Marta" };
        trade.Read(State(sword, gems), 0);
        trade.Read(State(sword, gems, me: true), 100);
        check(!trade.Answer(), "the second press takes it back");
        trade.Read(State(sword, gems), 200);
        check(trade.Notice == "", "what I took back is no news");
        trade.Read(State(sword, gems, me: true), 300);
        trade.Read(State(sword, gems), 400);
        check(trade.Notice.StartsWith("O servidor retirou"), "what the shard took back is");
        check(trade.Now is { Mine.Count: 1, Theirs.Count: 1 }, "both sides are kept");

        // The order in which the shard lists an offer means nothing.
        trade = new TradeModel();
        trade.Read(State(none, new[] { Of(1), Of(2) }), 0);
        trade.Read(State(none, new[] { Of(2), Of(1) }), 10);
        check(trade.Notice == "", "another order is no other offer");

        // The bank's gold: only where the client has it and the shard sent it, and never more than there is.
        trade.CoinsPossible = true;
        check(!trade.ShowsCoins, "no balance came, so no gold is shown");
        trade.Read(State(none, none, balance: new BankCoins(500, 2)), 20);
        check(trade.ShowsCoins, "a balance came");
        check(trade.Affordable(1_000, 0) == new BankCoins(1_000, 0), "platinum is changed into gold");
        check(trade.Affordable(1_000, 2) == new BankCoins(500, 2), "but not twice");
        check(trade.Affordable(ulong.MaxValue, 99) == new BankCoins(500, 2), "never more than the balance");
        trade.CoinsPossible = false;
        check(!trade.ShowsCoins, "an old client has no place for it");
        trade.Read(State(none, none, balance: new BankCoins(500, 2), coins: new BankCoins(7, 0)), 5000);
        check(!trade.CanAnswer(5001), "their gold is part of their offer");
        check(TradeModel.Typed("1.250") == 1250 && TradeModel.Typed("abc") == 0 && TradeModel.Typed(null) == 0, "a number is read with its points");
        check(new BankCoins(1_250, 0).ToString() == "1.250 de ouro", "gold reads in Portuguese");

        trade.Sample();
        check(trade.ShowsCoins && trade.Now.Theirs.Count > 20 && trade.Notice.Length > 0, "the sample scrolls and has news");
    }
}
