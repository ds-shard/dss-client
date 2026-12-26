# Party (`Grupo`)

The Party page of [the panel](../client.md#the-panel) (`P`, or the **Grupo** tab on the left rail)
takes the place of the classic party window. With `--no-panel`, the classic window opens instead.

## What the player sees

- **When not in a party:** an empty sheet explaining how to start one, and **Chamar alguém** at the
  top right. If another player invited you, a banner appears at the top with **Aceitar** and
  **Recusar**.
- **When in a party:** each companion in a scrollable parchment list, leader first, showing:
  - Their name, role (**Você**, **Líder**) and status (**Envenenado**, **Paralisado**, **Sem
    cura**, **Caído**, or **Fora de vista** when out of range).
  - Three live bars for **Vida** (life), **Fôlego** (stamina) and **Mana**, or `—` when those
    values have not reached the client.
  - **Falar** to address a private party message to that companion, and **Expulsar** (for the
    leader only) to remove them from the party.
- **Party controls below the list:**
  - **O grupo pode me saquear** toggles immediately whether companions may loot your corpse.
  - **Sair do grupo** (or **Desfazer grupo** when you are the leader) leaves the party.
- **Message bar at the foot:** type a message and press **Enter** or click **Enviar** to send it to
  the party. When **Falar** is picked for a companion, a chip (**Só para … ×**) appears beside the
  field; click it or press **Escape** to return to messaging the whole party.

## Inviting by targeting

Clicking **Chamar alguém** closes the panel and asks the shard for a target cursor (`0xBF 0x06`) so
you can click another player in the world. Press **Escape** to cancel the target cursor.

## Keyboard

Every control works with the arrow keys, **Tab** / **Shift+Tab**, and **Enter**. **Escape** first
leaves the message field, then clears a private recipient or draft, and finally closes the panel.
