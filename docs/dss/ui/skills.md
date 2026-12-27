# Skills

`K` opens the Skills page inside [the panel](../client.md#the-panel), replacing the standalone shard
skills window and the classic skills gump. Macros for opening, closing, or minimizing Skills work with
the panel page too. `--no-panel` brings back the standalone shard skills window (or the classic gump
when `skills_ext` is off).

## What is on the page

- **Minhas skills / Catálogo** at the top switch between skills the character has trained, discovered,
  or locked, and the full shard catalog.
- **Search (`Ctrl+F`)** finds skills by name, role, domain, or parent trunk without minding accents or
  capitals.
- **Filters** narrow the list by layer (**Troncos** / **Especialidades**), attribute, and difficulty.
- **Domains** at the left show counts for the current search and filters; click one to focus on it, or
  pick **Todos os domínios**.
- **Skill list** in the middle shows each skill's value, progress bar, and lock indicator (**▲** up,
  **▼** down, padlock locked). In **Catálogo** mode, specialties sit indented under their trunk. When
  the effective or lent value differs from the base value, both appear.
- **Details and actions** at the right show the skill's role, kin, base and effective values, peak,
  decay floor, source skills, and heirs. Active/usable skills show **Usar skill**; every skill shows
  **Parar de aprender** or **Voltar a aprender** to toggle its lock.

## Classic fallback

When a server does not negotiate `skills_ext`, the page explains that classic skills are in use and
shows **Abrir janela de sempre** to open the classic skills gump.

## Keyboard

Use the arrow keys to move up and down a list, **←** / **→** to switch between Domains, Skills, and
the action buttons, **Enter** to pick or activate, **Ctrl+F** to search, and **Esc** to clear the
search, then filters, and finally close the panel.
