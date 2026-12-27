// SPDX-License-Identifier: AGPL-3.0-or-later

using GUO.Dss.Ui;
using GUO.Dss.Ui.Kit;

namespace DssTests.Ui;

/// <summary>The shop window's model: search, amounts, totals, the gold there is, and the merchant's answer.</summary>
internal static class ShopTests
{
    private static Ware Of(uint serial, string name, int amount, long price) => new(new ItemLook(serial, 0x0F0C, 0, false, amount, name), price);

    private static ShopModel Shop(ShopKind kind = ShopKind.Buy, long gold = 100)
    {
        var shop = new ShopModel();
        shop.Read(kind, "Bram", gold, Wares());
        return shop;
    }

    private static Ware[] Wares() => new[] { Of(1, "Poção de cura", 20, 15), Of(2, "Maçã verde", 5, 3), Of(3, "Peitoral", 1, 90_000) };

    public static void Run(Action<bool, string> check)
    {
        // An empty shop has nothing to send, and says so.
        var shop = new ShopModel();
        check(shop.Visible().Count == 0 && shop.Total == 0 && !shop.CanSend && shop.Request().Length == 0, "an empty shop has no order");

        // Search leaves accents and capitals out of it, and hides nothing of the order.
        shop = Shop();
        shop.Search = "pocao";
        check(shop.Visible().Select(w => w.Look.Serial).SequenceEqual(new uint[] { 1 }), "a search asks for no accents");
        shop.Search = "MAÇÃ";
        check(shop.Visible().Single().Look.Serial == 2, "nor for capitals");
        shop.Want(1, 2);
        check(shop.Order().Single().Ware.Look.Serial == 1, "what a search hides is still ordered");
        check(shop.ClearSearch() && !shop.ClearSearch() && shop.Visible().Count == 3, "a search is cleared once");

        // Never more than there is, never less than none.
        shop.Want(2, 99);
        check(shop.Wanted(2) == 5, "no more than the merchant has");
        shop.Want(2, -4);
        check(shop.Wanted(2) == 0, "no less than none");
        shop.Want(77, 1);
        check(shop.Wanted(77) == 0, "nothing the shop does not have");

        // The total, and what is missing.
        shop.Want(2, 5);
        check(shop.Total == 45 && shop.Missing == 0 && shop.Notice() == "", "two at 15 and five at 3 are 45");
        shop.Want(1, 20);
        check(shop.Total == 315 && shop.Missing == 215 && shop.Notice().Contains("faltam 215"), "what is missing is told in words");
        check(shop.CanSend, "whether the gold is enough is the merchant's to say");
        check(Shop(ShopKind.Sell, 0) is { Missing: 0 }, "one who sells misses no gold");
        var huge = new ShopModel();
        huge.Read(ShopKind.Buy, "", 0, new[] { Of(1, "x", 65_535, uint.MaxValue) });
        huge.Want(1, 65_535);
        check(huge.Total == 65_535L * uint.MaxValue, "a huge total does not wrap");

        // The request is in the order of the wares, as serials and amounts.
        check(shop.Request().SequenceEqual(new[] { Tuple.Create(1u, (ushort) 20), Tuple.Create(2u, (ushort) 5) }), "the request names serials and amounts");

        // The list comes anew: what is still there stays chosen, and no more than there is now.
        shop.Read(ShopKind.Buy, "Bram", 100, new[] { Of(1, "Poção de cura", 4, 15) });
        check(shop.Wanted(1) == 4 && shop.Wanted(2) == 0, "a new list cuts the order to what there is");
        shop.Read(ShopKind.Sell, "Bram", 100, Wares());
        check(shop.Order().Count == 0, "buying and selling share no order");

        // A purchase that is refused: the merchant speaks and the shop stays.
        shop = Shop();
        shop.Heard("Greetings.", 5);
        shop.Want(3, 1);
        shop.Sent(1000);
        check(shop.State == OrderState.Waiting && !shop.CanSend && shop.Notice().Contains("Esperando"), "an order that was sent is waited for");
        shop.Pass(2000);
        check(shop.State == OrderState.Waiting, "what was said before the order is no answer");
        shop.Heard("Thou canst not afford that.", 2000);
        shop.Pass(2000 + ShopModel.SpokeMs - 1);
        check(shop.State == OrderState.Waiting, "the shop may still close after the words");
        shop.Pass(2000 + ShopModel.SpokeMs);
        check(shop.State == OrderState.Open && shop.CanSend && shop.Wanted(3) == 1 && shop.Notice().Contains("canst not afford"),
            "a refusal shows the merchant's words and keeps the order");

        // Nobody answers.
        shop.Sent(10_000);
        check(shop.Outcome == "", "a new order forgets the last answer");
        shop.Pass(10_000 + ShopModel.SilentMs);
        check(shop.State == OrderState.Open && shop.Notice().Contains("não respondeu"), "silence is told too");

        // A sale is over when the gold came, and a purchase never by gold.
        shop = Shop(ShopKind.Sell);
        shop.Want(2, 5);
        shop.Sent(0);
        shop.Read(ShopKind.Sell, "Bram", 115, Wares());
        shop.Pass(100);
        check(shop.State == OrderState.Settled, "a sale is over when the shard pays");
        shop = Shop();
        shop.Want(2, 5);
        shop.Sent(0);
        shop.Read(ShopKind.Buy, "Bram", 500, Wares());
        shop.Pass(100);
        check(shop.State == OrderState.Waiting, "gold from elsewhere is no answer to a purchase");

        // Words.
        check(Shop().StockText(Of(1, "", 1_200, 1)) == "1.200 à venda", "the stock reads in Portuguese");
        check(Shop(ShopKind.Sell).StockText(Of(9, "", 3, 1)) == "Você tem 3", "one who sells reads what they have");
        shop.Sample();
        check(shop.All.Count >= 30 && shop.Missing > 0 && shop.Order().Count > 3, "the sample scrolls and is short of gold");
    }
}
