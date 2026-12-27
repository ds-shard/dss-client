# The shop

A merchant's list opens our window in place of the client's: **Comprar** for what they sell, **Vender**
for what they would take from your backpack. `--no-panel` restores the classic gumps.

## What is on the window

- **Left side:** the wares, each with its price and how many there are. The search leaves accents and
  capitals out of it.
- **Right side:** your order (**Você leva**, **Você vende**), with what each line comes to. A ware the
  search hides stays in the order.
- **Below:** the total and the gold the shard says you carry. When the total is more than that, the
  window says how much is missing. The button still works then: some merchants take gold from the bank,
  and whether you can pay is the merchant's to say.

## Choosing and paying

- **+** and **-** beside a ware take one more or one less; with **Shift**, all or none.
- **A click** (or **Enter**) on a ware or on its number asks how many. A ware there is only one of is
  taken, or put back, at once.
- **Limpar** empties the order. **Comprar** or **Vender** sends it, once.
- After that the window waits. It closes when the shard closes the shop or pays you. When the merchant
  answers something else, their words are shown and your order is kept.
- **Keyboard:** the arrows go through the wares and along a line to its **-**, number and **+**; to the
  right of those is the order, below them the button. **Esc** clears the search, then closes.

The window closes by itself when you walk away or the merchant is gone.

## For whoever changes it

The client's `ShopGump` is not thrown away: it stays, out of sight, and holds the wares. The packet
handlers fill it after it opens and find it to close it. `ShopWindow.Instead` says so to the client by
answering false.
