# The client's own windows

One panel with a page for each thing, and a few windows beside it, in `godot/GUO/src/Dss/Ui/`. Why it is
so is [RFC-0001](../../rfcs/0001-one-panel.md); what the player sees is in
[the guide](../client.md#the-panel). This page is for whoever makes a page.

## Where things are

| Path in `godot/GUO/src/Dss/` | What it is |
| :--- | :--- |
| `Ui/Shell/` | The panel (`GamePanel`), what a page is (`PanelPage`), which pages there are (`PanelMap`, `PanelBook`), what opens in the place of the client's windows (`ClassicWindows`), what is kept for the next time (`Remembered`), where windows go and what they stick to (`WindowModel`) |
| `Ui/Kit/` | The pieces: `Guise` (how it all looks), `Parts` (columns, sheets, buttons, search, tabs, empty state, tips), `ListRow`, `ItemCell`, `ItemCard` (what there is to know of a thing), `Doll` (a dressed person), `Vessel` (an open bag or chest, as large as asked), `Book` and `Spread` (an open book and its two pages), `ItemShelf` (items with like by like), `Meter`, `ItemArt`, `Hand` (what the player holds), `AmountPane` (how many?), `Words` |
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
- **`Beside()` is for a thing that is no paper**, as the stone arch beside the character's scroll. What answers
  only where it is seen, as a sword on a body, is `IShaped`.
- **`InBook` writes a page in an open book.** It is for what one looks things up in: the list on the left page,
  what is said of the picked one on the right. Its head and its controls are each a `Spread`, which keeps
  clear of the fold, and its parts are bookmarks (`Marks()`).
- **A page can have a window of its own**, and be smaller there than in the panel. `WindowSize` (`Ui/Shell/WindowModel.cs`)
  says how large it is at first and at least, and `Fit(wide)` tells the page how much room it has: the map leaves
  its list out when it is narrow. A page is only ever in one place, so ask `Shown`, not which page the panel is on.
  `run.py cards` draws both sizes, as `solta-mapa` and `menor-mapa`, and every page in the compact panel, as
  `compacta-mapa`.
- **However the panel stands, something with a name leads to all the pages**: the menu itself, or "» Menu" at the
  foot. What a new form of it hides, that button has to bring back.
- **`Back()` undoes one step**: closes a detail, clears a search. The panel closes when it says false.
- **A page takes the client's window** when `Ready` is true and `Takes(gump)` says which. A `PageToCome` is
  not ready; the page that is done is a `PanelPage` of its own.
- What the player set or left open is kept with `Remembered`, under the page's name (`bolsa.arrumacao`).

A window that is no page is a `ShardPane`, and sticks to the others when it is dragged. `Instead(gump)` opens it in the place of the client's, and
`Sample()` lets `run.py cards` draw it.

## The look

The client's own art, as things of its world, in whole pixels. `Ui/Kit/Guise` has the pieces, made from
[GUO's own](../../ui/uo_godot_style.md) in `UoTheme`; GUO's cards keep their grey stone.

| Piece | Gumps | For |
| :--- | :--- | :--- |
| `Guise.Scroll` | 0x1432 to 0x143A | A window: a scroll unrolled over the world. It is the panel of `Guise.Theme` |
| `Guise.Slip` | The middle of 0x2454 to 0x245C | What is typed on, a tip, a short list beside a thing |
| `Guise.Part` | A thin line | A part of a window. A sheet on a sheet is a frame too many |
| `Guise.Night` | 0x0A3C to 0x0A44 | What stands over the world without paper, as the rail does |
| `Vessel` | 0x003C, 0x0049, 0x004A, 0x0009 | What holds things: the backpack, a chest, the bank, a corpse |
| `Book` | 0x08AC | What one looks things up in: the skills, the Labyrinth and its bestiary |
| `Guise.Opened` | A red line | The tab that is open: a title, and no button any more |
| `Guise.Warn` | The plate in red | A button that does what cannot be undone |

The marble plate of a button has a calm middle, for its stains swallow the letters on them. On paper one
writes in `Ink`, or in `Muted` for what matters less, and headings are red (`Guise.Rubric`), as in a manuscript.
Over black it is `Cream`, and `Gold` for what is lit.
Letters come from `GameFont`: `Name` for the name of a window, `Heading` over a part, running text for the
rest, `Bold` to stress. A key and what it does (`Parts.Hint`) is smaller and fainter than the text, as it
is there for who looks for it. Words are Brazilian Portuguese, in the source beside what they are about.

Look at it at a scale of 2 before anything else: a screen of 1920x1080 has only 960x540 of these pixels.

## What a page may not do

- **Say a word to the shard for the player.** No button speaks. The five windows of the Labyrinth are the
  exception: the shard takes their words (`[labirinto` and its like) before anyone hears them.
- **Play by itself.** One press, one action.
- **Send something new** without a capability bit the shard announced (AGENTS.md, invariant 5).
- **Tell what the shard did not.** Nothing is drawn as moved, worn or made before the shard says so, and a
  number, a time or a comparison is shown only when the shard sends it.
- **Say something by motion or colour alone.**
