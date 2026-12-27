# The character (`Personagem`)

`C` (or `T`) opens the character page inside the panel, replacing both the player's own classic
paperdoll and the classic status window. With `--no-panel`, the classic paperdoll and status windows
open instead.

## What is on the page

- **Header:** the character's name and title, current stance (**Modo: Paz** / **Modo: Guerra**) and a
  button to toggle between peace and war mode.
- **Equipamento (left sheet):** twenty wearable layer slots in a 4×5 grid, with each layer labelled
  under its square, plus **Abrir mochila** (which jumps to the **Bolsa** page and returns with
  **Esc**). Selecting a slot shows its item details and actions (**Usar**, **Tirar**, **Segurar**,
  **Ações**).
- **Atributos e combate (top right sheet):** **Vida**, **Fôlego** and **Mana** bars, **Força**,
  **Destreza** and **Inteligência** with their lock buttons (**+ Subir**, **- Descer**, **= Travado**),
  resistances, damage, weight (highlighted in red when overweight), gold, followers, luck and tithing
  points. Optional combat and casting bonuses appear underneath only when non-zero.
- **Efeitos ativos (bottom right sheet):** scrollable list of active buffs and debuffs from the
  shard, showing remaining duration only when the shard provides a timer.

## Moving items and changing locks

- **Equipping:** drag a wearable item from a bag onto the equipment sheet, or hold it and click
  **Vestir** (or press **Enter**). If that layer is already occupied, the page keeps the existing item
  and explains why instead of pretending to swap.
- **Unequipping:** click **Tirar** to move the selected item into the backpack, click **Segurar** to
  pick it up into the hand, or drag it directly off a slot into the backpack shortcut, a bag window
  or the world. The slot only updates once the shard confirms the change.
- **Stat locks:** click a lock button (or focus it with the arrows and press **Enter**) to cycle
  **+ Subir** → **- Descer** → **= Travado** using the classic stat-lock packet (`0xBF 0x1A`).
- **Keyboard:** arrows move across slots, the lock buttons and the action row (**Left**/**Right**
  bridges cleanly between the rightmost slot column and the stat locks). **Enter** uses the selected
  item or places a held item, **F** opens the item's actions menu, and **Esc** returns a held item or
  closes the panel.
