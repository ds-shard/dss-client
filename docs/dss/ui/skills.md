# Skills

`K` opens the Skills page inside [the panel](../client.md#the-panel), replacing the standalone shard
skills window and the classic skills gump. Macros for opening, closing, or minimizing Skills work with
the panel page too. `--no-panel` brings back the standalone shard skills window (or the classic gump
when `skills_ext` is off).

## What is on the page

It is an open book. The left page has the list, and the right one tells of the skill that is picked.

- **Minhas skills / Catálogo**, its bookmarks, switch between skills the character has trained,
  discovered, or locked, and the full shard catalog.
- **Search (`Ctrl+F`)** finds skills by name, role, domain, or parent trunk without minding accents or
  capitals.
- **Tipo**, **Atributo** and **Dificuldade** narrow the list. A press goes to the next choice, and the
  button then says what it lets through.
- **Domains** are chapters: a red line with the name and how many skills are left in it. A press opens or
  shuts one. The character's own begin open; the catalog's begin shut, but for the one with the picked
  skill. While there is a search or a filter all of them are open.
- **Each skill** has its value, progress bar, and lock indicator (**▲** up, **▼** down, padlock
  locked). In the character's own list the best of a chapter is first; in **Catálogo**, specialties sit
  indented under their trunk. When the effective or lent value differs from the base value, both appear.
- **The right page** shows the skill's role, kin, base and effective values, peak, decay floor, source
  skills, and heirs. Active/usable skills show **Usar skill**; every skill shows **Parar de aprender** or
  **Voltar a aprender** to toggle its lock.

## Classic fallback

When a server does not negotiate `skills_ext`, the page explains that classic skills are in use and
shows **Abrir janela de sempre** to open the classic skills gump.

## Keyboard

The arrow keys move up and down the list, and **→** goes to the action buttons on the right page. **Enter**
picks a skill or opens a chapter, **Ctrl+F** searches, **Shift** and a number put a usable skill on the bar
of keys, and **Esc** clears the search, then filters, and finally closes the panel.
