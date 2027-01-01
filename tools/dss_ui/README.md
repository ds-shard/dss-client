# dss_ui

Draws the client's own windows (`godot/GUO/src/Dss/Ui/`) and plays them, for whoever changes them.
[How to make a page](../../docs/dss/ui/README.md) is its own document.

```bash
python3 tools/dss_ui/run.py cards --page bolsa --scale 1,2   # sample data, no shard: about 25 s with the build
python3 tools/dss_ui/run.py cards --page pecas --watch       # the kit and the fonts, again after every change
python3 tools/dss_ui/run.py play --page bolsa                # in the world, by key and by tab, then its scene
python3 tools/dss_ui/run.py play --page bolsa --classic      # the same scene with --no-panel
python3 tools/dss_ui/run.py check                            # scripts/check.sh
```

It ends with the pictures it made and `OK`, or with what went wrong: an error in the client's log counts.

`cards` also says what is wrong with each page, by the name of the control, and fails:

- words cut without "...", two controls over each other, a control that leaves its window or its list, and
  something to press that is smaller than `Parts.Smallest`;
- paper that goes past its window, so that its edge is cut off;
- a control the mouse can press and `Controls` does not name; one the keyboard cannot reach, with Tab and with
  the arrows; and one it cannot get away from;
- Escape that does not empty the search first, or does not close the window in the end.

It sees what `Sample()` shows, so a case that can look bad belongs there. `Ui/Shell/LayoutCheck.cs` measures and
walks, `LayoutModel.cs` and `Keys/WalkModel.cs` judge. The page `quebrada` has one of every fault: when one is
not found there, the check itself is broken and the run fails.

Besides the panel, a page is drawn in a window of its own at its first size (`--page solta-mapa`) and at its
least (`menor-mapa`), and in the compact panel (`compacta-mapa`). `--page janelas` takes the map out of the panel with a made-up mouse, sticks it to
another window, drags both, makes one larger and puts it back, goes to every page from the compact panel's menu, and draws the
screen (`Ui/Shell/WindowDrill.cs`).

`--page anel` goes about in windows by made-up keys and mouse, checks when the ring of the keyboard is seen
(`Ui/Shell/RingDrill.cs`), and draws it on parchment, on leather and in a book.
`--page controle` goes about in the panel and in a chest with a made-up gamepad and nothing else, in both of
its presets (`Ui/Shell/PadDrill.cs`), and draws the foot of a page for three makes.
`--page toque --size 2560x1600 --scale 3` goes about in the panel of a tablet with made-up fingers
(`Ui/Shell/TouchDrill.cs`).
`--page andar` walks a made-up floor of the Labyrinth on the map (`Ui/Pages/Map/FloorDrill.cs`).

**Look at the pictures** all the same; the tool cannot see a colour nobody can read, or that a page is ugly.

| Setting | What it is |
| :--- | :--- |
| `UO_CLIENT_DATA` | The Ultima Online folder, only read |
| `DSS_SERVER` | How to run `uo-server`; else `../dss/target/debug/uo-server` |
| `DSS_GODOT` | Godot 4.7.2 .NET, when it is not where GUO's launchers have it |
| `DSS_XVFB_RUN` | `xvfb-run`, when it is not on `PATH` |
| `DSS_UI_RUNS` | Where the pictures go; else `~/.cache/dss-ui/<checkout>` |

Several checkouts may run it at once. Heavy work waits for its turn: 3 builds and 2 plays on the machine.
A `play` starts one client per scale, each on a throwaway shard of its own.

## A scene

`scenes/<page>.py` has a `play(ui)`, called with the page open. `ui.py` says what `ui` can do: `key`,
`click`, `drag`, `type`, `find`, `sees`, `gone`, `shot`. Things are found by what the player reads on
them. `SHARD = """..."""` in it goes into the shard's configuration. `PARTNER = "Pedro"`
brings a second player into the same world: a headless client, driven by the agent's commands through
`ui.partner` (a `Client` of `cli/uo`).

```python
def play(ui):
    ui.click("Procurar...")
    ui.type("poção")
    ui.shot("busca")
```
