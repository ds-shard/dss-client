# Containers and loot

Opening a chest, a corpse, a bank box, or a bag outside your backpack opens the dual-pane container
window in place of the classic container gump. The player's backpack and bags inside it still open in
[the bag page](bolsa.md), and `--no-panel` restores the classic gumps.

## What is on the window

Both sides are the classic client's own pictures, grown (`Ui/Kit/Vessel`): a wooden chest, the bank's metal
one, or black under the skull of the coffin for a corpse, and beside it the leather backpack.

- **Left side:** the opened container (**Baú**, **Corpo**, **Banco**, or the container's name). Its name and
  its nested-bag trail are on the lid, and under the opening its item count, and weight when the shard reports it.
- **Right side:** your backpack (**Mochila**), with the same, and its weight in red when it is too much.
- **Both sort themselves** by kind, as [the bag](bolsa.md) does, and only on the screen.
- **Search and order:** on the slip of paper under them, for both sides at once. The search ignores accents and
  capitals; the order goes from **Tipo** to **Nome**, **Quantidade** and **Chegada** (remembered in
  `recipiente.arrumacao`).
- **Action strip:** on the same slip. It shows the selected item and offers **Abrir** (for nested bags), **Pegar →** or
  **← Guardar**, **Dividir** (for stackable piles), **Ações**, and **Segurar**.

## Moving and splitting items

- **One click** (or **Enter**) on an item transfers it straight to the open container on the opposite
  side. The item stays visible where it was until the shard confirms the move.
- **Nested bags:** clicking a bag opens it inside that side's pane. To move a whole bag to the other
  side, drag it there or select it with the keyboard and press **Pegar →** / **← Guardar**.
- **Drag and drop:** drag any item onto the other pane, onto a nested bag, onto a matching pile, or
  onto a breadcrumb button. While holding an item, the slip also lets you place it in
  either side or put it back (**Esc**).
- **Splitting stacks:** **Shift+click**, **Shift+drag**, or **Dividir** opens the amount box to pick
  how many items to move or hold.
- **Keyboard:** arrows navigate inside each grid, jump between the left and right panes, and reach the
  action bar; **Tab** moves through controls; **F** opens the item's actions; **Esc** returns a held
  item, clears a search, or closes the window.
