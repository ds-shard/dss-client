# The trade

Drop an item on another player, or let one be dropped on you, and the trade opens in our window in place
of the client's. `--no-panel` restores the classic gump.

## What is on the window

- **Você oferece** and the other player's side (**Pedro oferece**): what each one offers, and whether
  they are ready, as a word (**Pronto**, **Ainda não**) and a ticked box.
- **Mochila:** your backpack, to offer from, with its bags and a search.
- **Below:** the selected item, who the trade is waiting for, and what changed last.
- **Ouro** and **Platina** of the bank, only on a shard that sends a balance. Ours does not: there, gold
  is offered as coins from the backpack.

## Offering and answering

- **A click** (or **Enter**) on an item of the backpack offers it, the whole pile; on an item you offer,
  takes it back. **Shift+click** or **Dividir** asks how many. Dragging works too.
- **A click on a bag** looks inside it. To offer the bag itself, drag it or select it and press
  **Oferecer**.
- What the other player offers can be selected and looked at, and not taken.
- **Marcar pronto** says that you agree; **Tirar o pronto** takes it back. Both are shown when the shard
  has them, and not when you press.
- **When an offer changes**, the shard takes back the ready of both. The window says whose offer it was,
  and the button rests for a second and a half when it was theirs, so that a press meant for the old
  offer does not accept the new one.
- **Closing the window cancels the trade** (**Esc**, **Cancelar troca**), and each one keeps their own.
  It closes by itself when the trade is done, when the other player cancels, and when one walks away.
- **Keyboard:** the window does not take the keyboard when it opens, since another player may have
  opened it while you walk. **Space** goes to it.

## For whoever changes it

The client's `TradingGump` is not thrown away: it stays, out of sight, and holds what the shard said.
Throwing it away tells the shard to cancel, and the agent's `trades`, `accepttrade` and `canceltrade`
look for it.
