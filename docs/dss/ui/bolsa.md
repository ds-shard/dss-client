# The bag

`I` (or `B`) opens the character's backpack inside the panel, in place of the classic container window.
Opening a bag inside the backpack shows it here too; chests, corpses and the bank keep their own
windows. `--no-panel` brings back the classic backpack window.

## What is on the page

- **Search (`Ctrl+F`)** finds items by name or property text without minding accents or capitals, across
  the open bag and every opened bag inside it.
- **Order** switches between **Padrão** (items stay where they were), **Nome**, **Tipo** (bags first)
  and **Quantidade** (largest piles first). The choice is remembered in `bolsa.ordem`.
- **Breadcrumb, gold and weight** run along the top: click an ancestor bag in the trail to go back up,
  or drop an item on it to move it there.
- **Grid and details** stand side by side: click an item to see its properties and actions (**Usar** or
  **Abrir**, **Ações**, **Dividir**, **Segurar**), double-click to use an item or open a nested bag,
  right-click for its actions, and hover to read its tip.

## Moving and splitting items

- **Drag** an item onto a nested bag, onto another pile of the same kind, onto a bag in the trail, onto
  the empty grid, or out into the world.
- **Shift+drag**, **Shift+Enter**, or **Dividir** opens the amount box to pick part of a pile. While
  holding an item, click where it should go, press **Enter** on a slot, or press **Esc** to put it back.
- **Keyboard:** arrows move across the grid and actions, **Enter** uses or opens, **F** lists actions,
  **Backspace** steps up to the parent bag, and **Esc** clears a search, steps up, or closes the panel.
