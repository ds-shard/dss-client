# Map page

The world map (`M` or the **Mapa** tab). It opens in a window of its own beside the panel, so the page
you were on stays open. The button beside **Fechar** puts it into the panel. It takes the place of the
classic world map window while the panel is on; `--no-panel` keeps the classic window.

A narrow window shows the map alone, with the zoom and `Home` to come back to the character. Pull its
corner until it is wide, and the search and the side tabs are there too.

## What the player sees

- **Map canvas**: the current facet rendered and cached through `LiveMap/MapPicture`, with the
  player crosshair, compass rose, nearby creatures, party and guild companions (with health bars
  and edge indicators when off-screen), markers, tile grid at high zoom, and a coordinate bar at
  the foot showing facet, tile position, sextant reading, and cursor coordinates on hover.
- **Top bar**: search field (`Ctrl+F`), zoom out (`-`), zoom percentage, zoom in (`+`), and
  **Centralizar** to snap back to the character.
- **Side tabs**:
  - **Marcadores**: searchable list of personal markers (`userMarkers.usr`) and classic marker
    packs (`*.map`, `*.csv`, `*.xml`) for the viewed facet. Clicking a marker centers the map on
    it. **Marcar aqui** (or right-clicking a spot on the map) opens an inline form to save a
    personal marker; **Remover** deletes the selected personal marker.
  - **Aliados**: party and guild companions with health bars, distance, and facet. Clicking one
    centers the map on them.
  - **Camadas**: toggles for 45° rotation, markers, marker labels, companions, nearby creatures,
    coordinates, and zoom grid, plus facet buttons and **Recarregar imagem**.

## Mouse and keyboard

- **Mouse**: drag on the map to pan, scroll wheel to zoom, click a marker or companion to pick
  it, double-click to center there, right-click on the map to create a marker at that tile.
- **Keyboard**: arrows move the gold ring across controls (the right one goes from a personal marker
  to **Remover**), `Enter` activates, `Ctrl+F` focuses
  search, `+` / `-` zoom, `Shift+Arrows` pan the map, `Home` re-centers on the player, and `Esc`
  cancels the marker form, clears search, or closes the window.
