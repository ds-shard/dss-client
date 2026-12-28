# The bag

`I` (or `B`) opens the character's backpack inside the panel, in place of the classic container window.
It is the classic backpack opened wide, with a scroll beside it that tells of the item that was picked.
Opening a bag inside the backpack shows it here too; chests, corpses and the bank keep their own
windows. `--no-panel` brings back the classic backpack window.

## What is on the page

- **Search (`Ctrl+F`)** finds items by name or property text without minding accents or capitals, across
  the open bag and every opened bag inside it.
- **The bag sorts itself.** Like lies with like under its name: bags, money, potions, weapons, armour,
  clothes, jewels, reagents, writings, food, tools, materials and the rest. Small groups stand side by side.
  `ItemKindModel` tells what an item is for, by its picture and by what the client's data says of it.
  **It is only how the bag is shown: no item is moved, and nothing is sent to the shard.**
- **Order** goes from **Tipo**, which is that, to **Nome**, **Quantidade** (largest piles first) and
  **Chegada** (items stay where they came). The choice is remembered in `bolsa.arrumacao`.
- **On the leather** are the name of the open bag, the gold, and the weight, red when it is too much.
- **On the scroll** is what the shard tells of the picked item, and under **No corpo agora** what is worn where
  it would go, to be compared. Its buttons are **Usar** or **Abrir**, **Ações**, **Dividir** and **Segurar**.
- **Inside a nested bag** the way back is on the scroll too: press a bag of it to go back there, or let an item
  go over it to move it there.
- Double-click uses an item or opens a nested bag, right-click lists its actions, and resting on it reads its tip.

## Moving and splitting items

- **Drag** an item onto a nested bag, onto another pile of the same kind, onto a bag in the trail, onto
  the empty leather, or out into the world.
- **Shift+drag**, **Shift+Enter**, or **Dividir** opens the amount box to pick part of a pile. While
  holding an item, click where it should go, press **Enter** on a slot, or press **Esc** to put it back.
- **Keyboard:** arrows move across the grid and actions, **Enter** uses or opens, **F** lists actions,
  **Backspace** steps up to the parent bag, and **Esc** clears a search, steps up, or closes the panel.
