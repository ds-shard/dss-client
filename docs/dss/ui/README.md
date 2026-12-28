# The client's own windows

One panel with a page for each thing, and a few windows beside it, in `godot/GUO/src/Dss/Ui/`. Why it is
so is [RFC-0001](../../rfcs/0001-one-panel.md); what the player sees is in
[the guide](../client.md#the-panel). This page is for whoever makes a page.

## Where things are

| Path in `godot/GUO/src/Dss/` | What it is |
| :--- | :--- |
| `Ui/Shell/` | The panel (`GamePanel`), what a page is (`PanelPage`), which pages there are (`PanelMap`, `PanelBook`), what opens in the place of the client's windows (`ClassicWindows`), what is kept for the next time (`Remembered`) |
| `Ui/Kit/` | The pieces: `Parts` (columns, sheets, buttons, search, tabs, empty state, tips), `ListRow`, `ItemCell`, `Meter`, `ItemArt`, `Hand` (what the player holds), `AmountPane` (how many?), `Words` |
| `Ui/Pages/<Name>/` | One page each: `<Name>Page.cs`, and `<Name>Model.cs` |
| `Ui/Windows/<Name>/` | What is no page: a chest, a shop, a trade |
| `Ui/Palette/`, `Hud/Hotbar/` | The quick search and the bar of keys |
| `ShardUi/ShardPane.cs` | What every window of ours is: input, dragging, stacking, Escape |

`python3 tools/dss_ui/run.py cards --page pecas` draws every piece and every font role on one card.

## A page

It is a `PanelPage`. The comments there say when each member is called; the short of it:

- **`<Name>Model.cs` thinks, `<Name>Page.cs` shows.** The model has no Godot and no `World` in it, so
  `tools/dss_tests` can check it. `Read(world)` fills it four times a second, `Sample()` fills it with
  things made up, `Fill()` puts it on the page.
- **`Sample()` holds the cases that look bad**: long names, no items, a hundred of them, big numbers.
  [`run.py cards`](../../../tools/dss_ui/README.md) checks the page with them, and sees no other case.
- **`Controls` names everything that answers to the mouse.** A press on anything else drags the panel, and
  the keyboard only goes to what is named.
- **Controls are made once and then filled** (`Parts.Fill`): the one under the pointer must not go away
  while the player looks at it. A `Fill` with the same text costs nothing.
- **A control that draws its own words** writes them with `this.Write(...)` (`Lettering`), not `DrawString`,
  or nobody can tell that they are cut.
- **All of it by mouse and all of it by keyboard.** Arrows go to the nearest control; say so in `Toward`
  where that is wrong. Enter clicks, and uses an `ItemCell`. Keys of the page's own go in `Key` and are
  told in `Hints`.
- **`Back()` undoes one step**: closes a detail, clears a search. The panel closes when it says false.
- **A page takes the client's window** when `Ready` is true and `Takes(gump)` says which. A `PageToCome` is
  not ready; the page that is done is a `PanelPage` of its own.
- What the player set or left open is kept with `Remembered`, under the page's name (`bolsa.ordem`).

A window that is no page is a `ShardPane`. `Instead(gump)` opens it in the place of the client's, and
`Sample()` lets `run.py cards` draw it.

## The look

The client's own art through `UoTheme`, in whole pixels, as
[GUO's style](../../ui/uo_godot_style.md) has it: stone for a card, parchment for what is read or typed.
Text on stone is `Ink`; brown and grey (`Heading`, `Muted`) are for parchment, where they can be read.
Letters come from `GameFont`: `Name` for the name of a window, `Heading` over a part, running text for the
rest, `Bold` to stress. Words are Brazilian Portuguese, in the source beside what they are about.

Look at it at a scale of 2 before anything else: a screen of 1920x1080 has only 960x540 of these pixels.

## What a page may not do

- **Say a word to the shard for the player.** No button speaks. The five windows of the Labyrinth are the
  exception: the shard takes their words (`[labirinto` and its like) before anyone hears them.
- **Play by itself.** One press, one action.
- **Send something new** without a capability bit the shard announced (AGENTS.md, invariant 5).
- **Tell what the shard did not.** Nothing is drawn as moved, worn or made before the shard says so, and a
  number, a time or a comparison is shown only when the shard sends it.
- **Say something by motion or colour alone.**
