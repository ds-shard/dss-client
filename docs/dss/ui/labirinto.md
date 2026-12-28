# Labyrinth (`Labirinto`)

The Labyrinth page of [the panel](../client.md#the-panel) shows the shard's five Labyrinth windows
as the bookmarks of one open book instead of separate floating cards. With `--no-panel`, the classic standalone
shard windows open instead.

## Bookmarks and keys

| Bookmark | Wire window | Request word | Key |
| :--- | :--- | :--- | :--- |
| **Hora** | `1` | `[labirinto` | `L` |
| **Progresso** | `2` | `[progresso` | `U` or `V` |
| **Bestiário** | `3` | `[bestiario` | — |
| **Epitáfios** | `4` | `[epitafios` | — |
| **Boatos** | `5` | `[boatos` | `N` |

Pressing the key of a different bookmark switches to it instead of closing the panel. Pressing the
key of the one already open closes the panel.

## What the player sees

- **A table is a list and an entry.** The shard sends tables, as the bestiary's with its seven columns, and
  they are too wide for a page. The first column is the list on the left page, with the grade beside each
  name; the others are on the right page, a line for each, for the one that is picked. **Voltar** and
  **Avançar** under the list turn the table when the shard has more of it.
- **What is no table** stands over the list (level, soul power, falls), or on the right page when there is no
  list, as the hours of the portals. The left page then says what the part is about. Countdowns tick and
  bars have their numbers on them.
- **Buttons** talk directly to the server. A row of them that only goes where the bookmarks go is left out.
- **Empty state:** for a fresh explorer, the shard answers `[bestiario`, `[epitafios`, and `[boatos`
  with a system message instead of opening a window. After a brief loading state, the page shows an
  empty-state message and an **Atualizar** button so it never spins indefinitely.
- **History and refresh:** the **←** and **→** buttons in the header step back and forward across
  the parts already seen, and **Atualizar** (`F5`) requests the open one again.

## Keyboard

Every control works by mouse and by keyboard: arrow keys move between the bookmarks, the header, and the
list, and standing on a line shows its entry; **Enter** clicks the focused control; **F5** refreshes;
**Backspace** steps back to the part seen before; and **Escape** does that too before closing the panel.
