# Game testers

Headless `dss-client` instances that play the game on an isolated test shard and check what
happened ([RFC-0002](../docs/rfcs/README.md)).
They moved here from the project's earlier ClassicUO client unchanged, except for how a client starts (below). Run
everything from the repository root.

You need what the client needs: .NET, Godot 4.7.2 .NET (`launchers/dev/fetch_godot.sh`, or
`DSS_GODOT`), and your own EA client data (`UO_CLIENT_DATA` in
`launchers/_shared/config.local.sh`, or `--uo-directory`). You also need a dss `uo-server` that has test shards (`[test]` in its config) and
`--replay-from` (dss PRs #57 and #54). The runner finds it at `--server`,
`$DSS_SERVER`, or `target/debug/uo-server` of `$DSS_HOME` or of a `dss`
checkout beside this one; build it there with `cargo build -p uo-server`.

Without an install of the game, pass `--stand-in`: the runner makes client data for its run
(`stand_in.py`), with nothing of EA's in it. It says of each tile the shard uses what the real
files say (in the way or not, how high, worn where), the art is plain boxes, and the stock maps are
open sea with a boulder in every block. Every tester below passes on it. It shows that shard and
client agree, not how the game looks: with `--window` the client's windows are plain plates and
its letters are blank. With `--no-maps` as well, that install has no map files, as a player's may on a
shard that names the land of its maps (#183).

## Running testers

```bash
python3 -m testers --list           # every tester, its tags and RFCs
python3 -m testers                  # all of them but the examples
python3 -m testers --tag core       # the core set
python3 -m testers speak walk       # by name
python3 -m testers --tag example    # the sample, which passes, and its broken copy, which fails
```

For each tester, in its own directory, the runner boots a test shard on a free loopback port and
a fresh database with the tester's accounts and characters, starts one headless client per
account, one login at a time, waits until each is in the world, runs the script, stops the clients and then the shard
(SIGINT, so it saves), checks the saved world, and always ends with
`uo-server --replay-from 0`: the run's commands, replayed from the boot checkpoint, must cause the
logged facts again and rebuild the saved world. It prints one verdict per tester, `PASS` or `FAIL`
with the reasons, and exits 1 if any failed. The run directory (printed first) keeps everything:
`shard/shard.toml`, `shard/shard.log`, `shard/world.db`, `clients/<account>/` and `verdict.json`.

By default the shard grows its own land, the island and the Labyrinth (it reads the tile data of
the clients' files, never their maps); `--flat` runs it on a flat world.

## The core set

`--tag core` runs the three testers that always run (RFC-0002 §5), in `core/`:

- **login**: the client enters the world as the character the shard made, alive on Felucca; the
  shard saves it offline where the client last saw it.
- **walk**: from where the character enters, it finds flat ground, and a slope and stairs if there
  are any on the tiles around it (`tiles x y`), walks each, checks that the height changes where
  the ground does, and that the shard saved the character exactly where the client stands. The
  plaza where characters start has no slope or stairs near, and the notes of the run say so. A leg
  can be pinned to a tile in `ROUTE`.
- **speak**: two clients see each other, one speaks, and the other's log has the line.

## Items

`python3 -m testers items` runs the items tester, in `items/`: one client drops a deed five tiles
away, which the shard refuses (the deed comes back where it lay, for both clients), then drops it
on its own tile, which lands, and puts on a cap from the ground. The saved world must have the
deed on that tile and the cap worn on the helm layer. Its items lie on the plaza of the island
that seed 24301 grows, so it needs a dss from 2026-12-25 or later (#420), and not `--flat`.

## Rafdonia

`python3 -m testers portal_loop` plays the way into the Labyrinth (dss RFC-0033), in
`rafdonia/portal_loop/`: the explorer enters on the plaza, sees the priest, the innkeeper and both
portals, walks, and steps onto the Blue portal. It arrives somewhere on the first floor, the
Crystal Cavern (dss RFC-0045), with no creature in sight, and runs a few legs from there.
Neither side may log a protocol error, and the saved world must have it where its client
stands, with its entry by the Blue portal.

The client's maps start as the one tile the shard names for each (dss RFC-0017 §3,
`Dss/LiveMap/OwnBase.cs`): sea, and rock. The shard sends it the land around it as it walks
(RFC-0009 §8), into files in the run's folder, some 240 MB. So this also checks `UltimaLive.cs`:
nothing of the install's maps may stand anywhere.

It needs a dss whose shard names the land of its maps (`map_defs`, 2026-12-30). With an older one
it fails, and says that a map did not start from the shard's land.

`python3 -m testers floor_changes` checks that the first floor takes other tunnels each cycle
(dss RFC-0040 §3), on a shard whose clock leaps (`labyrinth_hurry`) and that takes
everyone to one chamber (`labyrinth_landing`). The explorer runs to a corner of that chamber, is
cast out, goes down again in the next cycle and runs to the same corner. Its client must hold and
draw the new walls there, and none of the old. It needs a dss that knows
`labyrinth_landing`.

The next four play the rest of the loop. They share `rafdonia/explorer.py`, what an explorer does
over and over (walk up to somebody and talk, trade, slay, loot, go down a portal), and need a
dss with ds-shard/dss#446: before it, a corpse could open empty.

- `plaza_trades`: the ten who keep a post on the plaza stand at it and answer "help". The explorer
  loots two rabbits of its own, changes the stones for gold, banks part of it, and buys and wears
  armor and a sword, to the coin.
- `expedition`: down the Blue portal, two goblins slain and looted, back when the floor closes,
  the stones into gold and the gold into armor, and down again with it on.
- `second_floor`: waits by a way down until it opens, arrives in the desert of the second floor,
  runs there, slays and loots a kobold, and is cast back to the plaza with the loot. The nests of
  that floor are minutes away on foot, so the kobold is the tester's own.
- `creature_casts`: a goblin, a gnome and a ghoul cast. The client is told of the glow while each
  winds up and of the bolt that follows, and shows the poison, the lost hits and the ghoul's gain.

## Verbs

`python3 -m testers grapple` runs `verbs/grapple/` (dss RFC-0041 §3): one player says
`grapple` and picks another, whose client must know that it cannot walk and must stay where it is
until the first says `let go`. It needs a shard with that verb (dss #210).

## Social

`python3 -m testers party_loot` runs `social/party_loot/`: two players form a party through the chat
box, and every `/loot` must have the shard answer with the choice made on screen, in the next party
and after a logout too (#41).

`python3 -m testers secure_trade` runs `social/secure_trade/`: two players open a secure trade with
a deed; cancelling leaves it in Ann's backpack, and accepting on both sides transfers it to Bob (#37).

## Combat

`python3 -m testers knockout` runs `combat/knockout/`: enters the first floor, meets a lethal ogre,
and checks that the knockout/return is handled cleanly without protocol errors (#37).

`python3 -m testers poison_cure` runs `combat/poison_cure/`: picks up a cure potion on the plaza,
gets poisoned by a goblin on the first floor, drinks the potion, and checks that poison clears (#37).

## Taming and mounts

`python3 -m testers pets_mounts` runs `taming/pets_mounts/`: orders the tamed starter horse to
stay and follow, mounts it, and dismounts cleanly (#37).

## Crafting

`python3 -m testers mining_smithing` runs `crafting/mining_smithing/`: collects a pickaxe, hammer,
ore, and ingots, visits Brom's post, and exercises the gathering/smithing tools cleanly (#37).

## Shard extensions

End-to-end coverage for the capability-gated extensions on `ds-shard/dss` (`--tag shard`, #93):

- `skills_ext`: `shard/skills_ext/` verifies `0xBF 0x4E57` extended skills catalog/state delivery
  (RFC-0017, RFC-0046).
- `context_menus`: `shard/context_menus/` verifies `0xBF 0x13–0x15` Portuguese context menus on
  the character (RFC-0017).
- `tooltips`: `shard/tooltips/` verifies `0xD6` property list tooltips arrive for `self`
  (RFC-0017).
- `shard_ui`: `shard/shard_ui/` enables `DSS_SHARD_WINDOWS=1`, opens `[labirinto`, inspects it via
  `shardui`, and closes it via `shardui-close` (`0xBF 0x4E58`/`0x4E59`, RFC-0017).

## Writing a tester

A tester is a folder anywhere under `testers/` with a `tester.toml` (what it covers, its clients,
extra shard config, facets whose map files it needs) and a `test.py` with `run(t)` and, optionally, `check_saved(t, world)`. The
format is in the docstring of `tester.py`; `examples/sample` is the smallest one. The shard makes
the characters at boot; with `create = true` in its `[[clients]]` table, a client makes its own on
the creation screen, and gets what the shard gives new players (`pets_mounts`). Checks are about
outcomes, with bounded waits (`t.wait_until(..., timeout, "what did not happen")`), never exact
ticks (RFC-0002 §3). A tester that fails only sometimes is a
bug to find, not a run to retry.

## Clients side by side (`launcher.py`)

Each client is `godot --headless` on `godot/GUO` with `--agent`, and gets a working directory of
its own for its four agent files (`cuocmd`, `cuolog`, `cuostate.json`, `cuoworld.json`). The
player's files in `/tmp` are never touched. The shard, the client data and the account go on the
client's command line, and `--scratch-profile` gives each client a GUO home of its own. The
password goes in the client's environment (`UO_SHARD_OWNER_PASSWORD`, GUO's own lookup), never on
its command line.

```bash
# in dss, a test shard with two accounts, one character each:
cargo run -p uo-server -- --config test-shard.toml --port 2601
# here:
# accounts.txt holds one name:password line per client, as in the shard's [test] table
python3 -m testers.launcher --port 2601 --accounts accounts.txt
```

The passwords are read from the file, so they stay out of `ps` and the shell history. A client
directory is replaced only if the launcher made it.

It builds the client once, starts one headless client per account (`--window` for windowed ones),
waits until each is in the world, prints where its files are, and stops them all on Ctrl-C. From
Python, `TestClient(...).uo` is a `cli/uo` `Client` bound to that client's files.

## Tests

```bash
python3 -m unittest discover -s testers -t . -p 'test_*.py'
```

## In CI

[`.github/workflows/testers.yml`](../.github/workflows/testers.yml) builds `uo-server` from
`ds-shard/dss` `main`, fetches the pinned headless Godot binary, and runs testers with
`--stand-in`: `login`, `walk`, `speak` and `portal_loop` on pull requests, every one of them each
night, and those named (or `all`) via `workflow_dispatch`. On failure, it uploads the
`tester-runs` directory (`verdict.json`, client logs, and shard logs) as a build artifact.
