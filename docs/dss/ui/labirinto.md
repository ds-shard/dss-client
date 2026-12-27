# Labyrinth (`Labirinto`)

The Labyrinth page of [the panel](../client.md#the-panel) shows the shard's five Labyrinth windows
as embedded sub-tabs instead of separate floating cards. With `--no-panel`, the classic standalone
shard windows open instead.

## Sub-tabs and keys

| Sub-tab | Wire window | Request word | Key |
| :--- | :--- | :--- | :--- |
| **Hora** | `1` | `[labirinto` | `L` |
| **Progresso** | `2` | `[progresso` | `U` or `V` |
| **Bestiário** | `3` | `[bestiario` | — |
| **Epitáfios** | `4` | `[epitafios` | — |
| **Boatos** | `5` | `[boatos` | `N` |

Pressing the key of a different sub-tab switches to it instead of closing the panel. Pressing the
key of the sub-tab already shown closes the panel.

## What the player sees

- **Live shard content** (`UiTree`): countdowns tick automatically, progress bars and multi-column
  tables render on parchment (scrolling horizontally when a table is wider than the panel), and
  in-tree buttons (such as pagination or links to other Labyrinth windows) talk directly to the
  server.
- **Empty state:** for a fresh explorer, the shard answers `[bestiario`, `[epitafios`, and `[boatos`
  with a system message instead of opening a window. After a brief loading state, the page shows an
  empty-state message and an **Atualizar** button so it never spins indefinitely.
- **History and refresh:** the **←** and **→** buttons in the header step back and forward across
  visited sub-tabs, and **Atualizar** (`F5`) requests the current sub-tab again.

## Keyboard

Every control works by mouse and by keyboard: arrow keys move between the header, sub-tabs, and
embedded buttons; **Enter** clicks the focused control; **F5** refreshes; **Backspace** steps back
to the previous sub-tab; and **Escape** steps back through sub-tab history before closing the panel.
