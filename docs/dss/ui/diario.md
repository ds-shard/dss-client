# Diário

The journal and talking page of the panel (`J`, or the **Diário** tab on the rail). It takes the place of
the classic journal window (`JournalGump` and `ResizableJournal`); with `--no-panel` the classic window
still opens.

## What the player sees

- **Header:** a search box (`Ctrl+F`) that matches speaker, time, text and translation without minding
  accents or capitals, and a line count beside it.
- **Filter bar:** tabs for **Tudo**, **Fala**, **Grupo**, **Guilda**, **Sistema** and **Mundo**, plus a
  **Copiar** button for the selected line. The chosen filter is remembered between sessions.
- **Message list:** parchment sheet with timestamp, subtle kind accent, speaker and full wrapped message
  text (plus any translation below in muted ink). Scrolling up pauses auto-follow until the player returns
  to the bottom or sends a message.
- **Talking bar:** a channel button (**Falar**, **Grupo**, **Guilda**, **Aliança**, **Sussurrar**,
  **Gritar**, **Ação**), a text box for player-typed messages, and an **Enviar** button. Standard prefixes
  (`/`, `\`, `|`, `; `, `! `, `: `) also switch the channel for that line.

## Mouse and keyboard

- Click a line to select it; click **Copiar** (or click the selected line again) to copy it to the
  clipboard. With the keyboard, arrows move along lines and `Enter` copies the focused line.
- Press `Y` while on the page to jump straight to the talking box; if the selected line came from party,
  guild, alliance, whisper or yell, the channel switches to match it.
- `Esc` leaves a text box first, then clears the search or resets the filter, and finally closes the panel.
