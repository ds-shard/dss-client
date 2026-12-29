# The character (`Personagem`)

`C` (or `T`) opens the character page inside the panel, replacing both the player's own classic
paperdoll and the classic status window. With `--no-panel`, the classic paperdoll and status windows
open instead.

The person stands in a clean native portrait frame (without the low-res classic grey stone gump `0x07D0`),
and a scroll beside it tells of the thing that was picked there and then of the person.

## The portrait frame

`Arch.cs` draws it in the panel's own dark bronze theme, capped at 1× art pixels so it stays crisp and compact
instead of stretching across the whole window.

- **On the body:** what is seen on the figure is picked on the figure. `Doll` puts the paperdoll's
  pictures on each other in the client's own order and remembers which piece each pixel is of, so a click
  finds what the player sees there, and the piece that is picked is lit with a line around it.
- **On the stone:** what is worn but covered, or too small to point at, lies in dark squares: rings,
  a breastplate under a tunic. There are two columns of them, and more only when two are not enough.
- **The backpack** under them opens the **Bolsa** page (**Esc** comes back), and takes what is let go over it.
- **The slab** has the name, and the title under it.

What hides behind a robe on the paperdoll hides here too, and so lies on the stone.

## The scroll

- **The thing that was picked:** its name, where it is worn, the shard's numbers in two columns and its
  other words in red. `ItemFactsModel` takes the shard's lines apart; it adds nothing and leaves nothing out.
- **Atributos:** **Vida**, **Fôlego** and **Mana**, then **Força**, **Destreza** and **Inteligência**, each
  with a button that says what it does now: **+ Sobe**, **- Desce** or **= Parada**.
- **Efeitos:** what is on the person, with the time that is left only when the shard gives one.
- **Resistências**, and **Combate e carga:** damage, weight (red when it is too much), gold, followers, luck
  and tithing points. Combat and casting bonuses are under them only when there are any.
- **Sem nada:** the places on the body with nothing on.
- **Em paz** or **Em guerra** at the top says the stance and changes it.

It all scrolls as one, and picking another thing goes back to the top. The buttons at the foot stay:
**Usar**, **Tirar**, **Segurar** and **Ações** for what is picked, or **Vestir**, **Guardar** and **Devolver**
while something is in the hand.

## Moving items and changing locks

- **Equipping:** drag a wearable item from a bag onto the arch or the scroll, or hold it and press
  **Vestir** (or **Enter**). If that layer is already occupied, the page keeps the existing item
  and explains why instead of pretending to swap.
- **Unequipping:** **Tirar** moves the picked item into the backpack, **Segurar** takes it into the hand, and
  it can be dragged off the body or the stone to the backpack, a bag window or the world. The figure only
  changes once the shard confirms it.
- **Stat locks:** press the button under an attribute to go from **+ Sobe** to **- Desce** to **= Parada**,
  with the classic stat-lock packet (`0xBF 0x1A`).
- **Keyboard:** arrows go from piece to piece on the body and the stone, and over to the scroll. **Enter** uses
  the picked item or places a held one, **F** lists what can be done with it, and **Esc** returns a held item
  or closes the panel.
