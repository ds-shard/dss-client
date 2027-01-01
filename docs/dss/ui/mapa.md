# Map page

The world map (`M` or the **Mapa** tab). It opens in a window of its own beside the panel, so the page
you were on stays open. The button beside **Fechar** puts it into the panel. It takes the place of the
classic world map window while the panel is on; `--no-panel` keeps the classic window.

A narrow window shows the map alone, with the zoom and `Home` to come back to the character. Pull its
corner until it is wide, and the search and the side tabs are there too.

## What the player sees

- **Map canvas**: the land the client has, which grows while the player walks, with the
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
    coordinates, and zoom grid, plus a button for each other map.

## The land

- `LandPicture` draws the land in pieces of 256x256 tiles and `MapSurface` keeps those of one map. Only what is
  looked at is drawn, in the background, the piece in the middle first.
- `LiveMap/ExploredLand` hears of each block the shard sends (the hooks are in `Game/UltimaLive.cs`) and says
  which pieces to draw again. Nothing is kept on the disk: the land changes as the player walks.
- On another map the view goes with the character, and no other map's land is ever shown.
- On a shard with land of its own (dss RFC-0017) the maps are called **Rafdonia** and **1º andar do Labirinto**.
  A floor shows only where the player has been since they came down to it. Each cycle digs it anew (dss
  RFC-0040), so its map is empty again back in the city, and when it is dug anew under the player.
- The square in the corner of the screen (`Dss/Map/DssMapControl.cs`) shows the same land.
- `python3 tools/dss_ui/run.py cards --page andar` goes down to a made-up floor, walks, and has it dug anew.

## Mouse and keyboard

- **Mouse**: drag on the map to pan, scroll wheel to zoom, click a marker or companion to pick
  it, double-click to center there, right-click on the map to create a marker at that tile.
- **Keyboard**: arrows move the gold ring across controls (the right one goes from a personal marker
  to **Remover**), `Enter` activates, `Ctrl+F` focuses
  search, `+` / `-` zoom, `Shift+Arrows` pan the map, `Home` re-centers on the player, and `Esc`
  cancels the marker form, clears search, or closes the window.
