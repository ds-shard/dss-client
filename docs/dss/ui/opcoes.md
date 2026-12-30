# Options and keys

`O` opens the options and keys page inside the panel, in place of the classic options window.
`--no-panel` brings back the classic window, and **Mais opções...** opens it from the header at any
time for less common settings.

## What is on the page

- **Search (`Ctrl+F`)** filters both curated options and keybindings at once without minding accents
  or capitals. Clearing the search (or pressing **Esc**) returns to the active sub-tab.
- **Geral** groups the settings players change most and that take effect immediately in GUO:
  - **Tela e fonte:** interface scale (**Escala da interface**, saved to `screen_scale` — reopen the
    panel or restart to refresh every window's integer scale), active font mode (read-only; chosen at
    startup with `--font=classic`, `--font=path.ttf` or `DSS_FONT`), the size of speech over the world
    and that of the chat (small, medium or large, kept in `letras.falas` and `letras.chat`), FPS limit, and background FPS
    reduction.
  - **Áudio:** sound and music toggles and volume sliders, footsteps, combat music, background audio,
    and login screen music.
  - **Jogo:** always run, auto-open doors, auto-open corpses, tooltips, skill and stat change
    messages, Shift to split stacks, Shift for context menus, greyscale on death, and saving the
    journal to file.
- **Teclas** lists every action in `KeyMap.Defaults` grouped in Portuguese, plus the fixed window
  navigation keys. Click a key button or press **Enter** on it, then press the new key to rebind.
  Refused keys (the sole key of a required action such as **Esc** or **H**/**F1**) show a warning.
  **Voltar ao começo** resets all bindings to their defaults.

## Keyboard and mouse

- Arrows move between controls, **Enter** toggles checkboxes or starts rebinding, and **Esc** cancels
  a pending key rebind (reporting `Nada mudou.`), clears an active search, or closes the panel.
