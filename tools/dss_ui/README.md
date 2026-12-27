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
**Look at the pictures**; the tool cannot see text that is cut or a colour nobody can read.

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
