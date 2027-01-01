# Playing with dss-client

dss-client, the client of the [dss](https://github.com/ds-shard/dss) shard, is
built on [Godot Ultima Online](https://github.com/DatMoshu/Godot-Ultima-Online) (GUO), ClassicUO
on Godot, and can be
driven from outside the game window. A shell prompt, a script, or an AI agent such as
Claude Code can walk your character, fight, loot, bank, shop and talk, using the same connection
the game window uses. You can watch it happen in the window, or run with no window at all.

That is the change to the client itself. The repo adds three more things on top of it:

- **Agent skills.** Step-by-step guides in `.claude/skills/` that teach an agent how to log in,
  navigate, fight, loot, bank, shop, use moongates and runebooks, recover from death, talk to
  other players, and more. Claude Code reads them on its own; any agent that can read a folder
  of Markdown can use them.
- **A point-of-interest lookup tool.** `closest bank`, `findpoi moongate` and `goto <place>`
  work from landmark data for your shard, and converters under `.claude/skills/uo-poi-data/`
  build that data from the marker packs most shards publish. See "Map data" below.
- **Premade scripts.** Background scripts that carry a task on their own and hand control back
  with a reason: a melee combat loop with pursuit, healing, looting and retreat, and a guarded
  walker that stops when a hostile comes into range. Melee is the only fighting style covered so
  far; archery, magery, taming and other builds are open for contribution. See "Premade
  scripts" below.

## What you can do with it

Here it is in action:

[![Watch a fully autonomous demo on YouTube](https://img.youtube.com/vi/AS-_oidzefY/maxresdefault.jpg)](https://youtu.be/AS-_oidzefY)

Ask in plain language and the agent does the rest:

- "Walk to the bank and deposit everything I looted."
- "Hunt zombies and skeletons near Old Haven, heal yourself, and hand back when the ground is empty."
- "Buy 50 bandages from the healer, then go back to where we were."
- "Take the moongate to Britain."
- "Who is standing next to me and what are they wearing?"
- "Mark a rune here and add it to the runebook."

Each of those is backed by a guide in `.claude/skills/` (logging in, navigation, combat, looting,
containers, banking, buying and selling, moongates, mounts, runebooks, death recovery, talking to
other players, inspecting players, and building map data for your shard). The agent reads the
guide it needs and drives the client. You do not have to learn the commands yourself, though you
can if you want to.

## Setting up

You need:

- **What GUO needs**: the .NET 10 SDK with the .NET 8 runtime, Godot 4.7.2 .NET, and Python 3.12
  or newer. `launchers/pipeline/00_bootstrap.sh` fetches Godot and the ClassicUO reference. GUO's
  [Getting started](../wiki/Getting-Started.md) and [Linux](../wiki/Linux.md) guides have the
  details.
- **Ultima Online client files** matching your shard's client version, from your own legally
  obtained install. This repo ships no game assets.
- **`jq`**. The agent's scripts use it.
- **An account on the shard** you want to play on.
- **Claude Code** (or another agent that can read the `.claude/skills/` guides), if you want the
  agent to drive. Everything also works from the prompt by hand.

### 1. `launchers/_shared/config.local.sh`: the shard and the client

This is GUO's machine configuration (gitignored; copy `config.local.sh.example`). The fields
that matter here:

| field                              | what to put                                                                         |
| ---------------------------------- | ----------------------------------------------------------------------------------- |
| `UO_CLIENT_DATA`                   | Absolute path to your UO client files.                                              |
| `UO_CLIENT_VERSION`                | The client version the shard expects. The wrong one breaks login.                   |
| `UO_SHARD_HOST`, `UO_SHARD_PORT`   | Your shard's login server. The default is `127.0.0.1:2593`.                         |
| `GODOT_FLAVOR`                     | Only off x86_64, for example `mono_linux_arm64`.                                    |

Set `DSS_POI_DIR` in your environment to point at this shard's map landmark data (see "Map
data" below).

### 2. `.env`: your account

```bash
cp .env.example .env
```

Fill in `UO_USER` and `UO_PASS`. That is all this file holds. It is gitignored. If it is
missing, the client starts at the login screen and you log in by hand.

### 3. Build and run

```bash
dotnet build godot/GUO/GUO.csproj
dotnet build cli/Dss.Cli.csproj
cli/dss
```

`cli/dss` starts the client, logs in, and gives you a `dss>` prompt. Variants:

```bash
cli/dss --headless        # no game window
cli/dss --attach          # reconnect the prompt to a client that is already running
cli/dss --no-autologin    # stop at the login screen
```

The client keeps running when you leave the prompt. Running `cli/dss` again attaches to it
rather than starting a second client. `hide` and `show` at the prompt minimise and restore the
game window without disconnecting.

To confirm you are in the world:

```bash
jq -c '{inGame, charName, charPosX, charPosY}' /tmp/cuostate.json
```

If `inGame` never turns true, look in `/tmp/cuostdout.log` and `/tmp/cuolog`. A wrong client
version, a wrong data folder, or a bad `.env` each leave a plain message there.

### 4. Switching shards

Change the shard fields in `config.local.sh`, put that shard's account in `.env`, and restart.

## Playing with the agent

Open Claude Code in the repo. [`playing.md`](playing.md) tells it how the client works.
Then just start prompting. A few things worth knowing:

**Combat scripts are written for a build.** The shipped one covers a character that fights with a
melee weapon and heals with bandages. It keeps the character adjacent to its target, watches its
health, runs when it needs to, loots its own kills, and hands control back when there is nothing
left to fight or something it should not fight shows up. An archer, a mage, a tamer, or a
character that heals with potions or spells needs its own script. The agent can write them; ask it to start from the
`uo-combat-loop` guide.

**Handing control back to model from scripts** A combat script stops on its own when the ground is empty, when
it cannot reach the spawn, when it cannot shake something dangerous, or when it is not healing.
Its last line says why and where the character is. The agent then decides what to do next. That is
the normal rhythm of a hunt: fight, the script exits with reason when blocked from combat, model decides what to do.

## Premade scripts

Two scripts ship with the repo. Both run in the background, print what they are doing, and stop
on their own with a last line that says why. The agent launches them when a task calls for them;
you can also run them yourself. Paths are relative to the repo root.

Combat is melee only for now. A script for another build (an archer, a mage, a tamer, or anyone
who heals with potions or spells) would be a welcome contribution; start from the `uo-combat-loop`
guide and the melee script, which already carry the pursuit, looting and hand-back logic.

| Script                                                         | How to use                                                                                                                                                                                                                                                                                                                                    | When to use                                                                                                                                                                                                                                                                                                                                             |
| -------------------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `combat_movement_melee.py` in `.claude/skills/uo-combat-loop/` | `python3 .claude/skills/uo-combat-loop/combat_movement_melee.py --include species:Zombie --include species:Skeleton` then attack something, or let it pick a target itself. `--include` restricts it to the named species, `--avoid` does the reverse. Run `autoheal.py` from the same folder alongside it, since this script never bandages. | Any melee fight. It pursues the target and stays adjacent, loots the kill, runs from low health, an avoided creature or a swarm, and hands control back the moment nothing is left to fight, saying whether the ground is bare, the spawn is unreachable, or something it refuses to fight is there.                                                    |
| `safe_goto.py` in `.claude/skills/uo-navigation/`              | `python3 .claude/skills/uo-navigation/safe_goto.py 3496 2533` or `... bank`. Add `--watch` to stay on guard after arriving. Every exit ends on a `RESUME:` line with the outcome, position, health, and distance short of the destination.                                                                                                    | Walks across ground that has hurt this character before, or when told to walk carefully. It stops the instant a hostile comes within 15 tiles and retreats if that creature is fighting you. With `--watch` it is the standing guard while nothing else is running. A plain `goto` is right for towns, roads, and any walk made while already fighting. |

## Playing by hand

`cli/dss` opens the same `dss>` prompt. Game events stream in while you type: speech, combat,
containers, shops. Up and down arrows recall history. `help` prints this list with the short
aliases. Serials are the `0x...` ids that `mobiles`, `items` and `inv` print next to each thing.

**Moving**

| command                                   | what it does                                                                                                                         |
| ----------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------ |
| `goto <x> <y> [z]` or `goto <place>`      | Walk somewhere. Opens doors on the way and settles for the nearest reachable tile. Add `avoid:<x>,<y>[,<r>]` to route around a spot. |
| `gotoexact <x> <y> [z]`                   | The same, but only that exact tile counts as arriving.                                                                               |
| `travel <x> <y>` or `travel <place>`      | A long trip, done in hops.                                                                                                           |
| `walk <n\|s\|e\|w\|ne\|nw\|se\|sw> [run]` | One step.                                                                                                                            |
| `stop`                                    | Cancel the current walk or long-running command.                                                                                     |
| `opendoor`                                | Open the door in front of you.                                                                                                       |
| `path <x> <y>`                            | Plan a route and print it without walking.                                                                                           |
| `canwalk [x y]`                           | Whether a tile can be walked on, and if not, why.                                                                                    |
| `pos`                                     | Where you are, which way you face, which map.                                                                                        |

**Looking around**

| command                       | what it does                                                  |
| ----------------------------- | ------------------------------------------------------------- |
| `mobiles [range]`             | Everyone and everything alive nearby, nearest first.          |
| `nearest`                     | The closest mobile.                                           |
| `items [range]`               | Items on the ground nearby.                                   |
| `allitems`                    | Every tracked item, including what is inside open containers. |
| `tiles <x> <y>`               | Everything on a tile, with its flags.                         |
| `los [range]`                 | Whether you have line of sight to each nearby mobile.         |
| `debuglos <x> <y>`            | The sight line to a point, tile by tile.                      |
| `click <serial>`              | Single-click something to ask its name.                       |
| `props <serial\|self\|layer>` | An item's tooltip: weight, durability, damage, resists.       |
| `gear <serial\|self>`         | What a character is wearing, with hues, and their title.      |
| `hp <serial>`                 | Ask the server for a mobile's status bar.                     |
| `read <serial>`               | Read a book into the log, page by page.                       |
| `world`                       | Login state, map, and how much the client is tracking.        |

**Yourself**

| command           | what it does                                                                                       |
| ----------------- | -------------------------------------------------------------------------------------------------- |
| `status`          | HP, mana, stamina, stats and gold.                                                                 |
| `skills`          | Your skill list.                                                                                   |
| `useskill <name>` | Use a skill, such as `useskill arms lore`. If it asks for a target, answer with `target <serial>`. |
| `dead`            | Whether you are a ghost.                                                                           |
| `inv`             | What you are wearing and what is in your backpack.                                                 |
| `backpack`        | Open the backpack. Its contents do not show until it has been opened once.                         |
| `state`           | Where the state file is and what it holds right now.                                               |

**Items and containers**

| command                            | what it does                                               |
| ---------------------------------- | ---------------------------------------------------------- |
| `use <serial>`                     | Double-click: open, use, or equip.                         |
| `container <serial>`               | List what is inside a container.                           |
| `get <serial> [amount]`            | Pick something up into your backpack.                      |
| `drop <item> <container> [amount]` | Move an item into a container.                             |
| `dropground <item> [amount]`       | Drop an item at your feet.                                 |
| `equip <serial>`                   | Wear something from your backpack.                         |
| `unequip <serial>`                 | Take something off into your backpack.                     |
| `target <serial\|self>`            | Answer a target cursor, for example after using a bandage. |
| `target <x> <y> [z] [graphic]`     | Answer a target cursor with a spot on the ground, such as water to fish or a tree to chop. |
| `canceltarget`                     | Dismiss a target cursor.                                   |

**Fighting**

| command           | what it does                                                                                                        |
| ----------------- | ------------------------------------------------------------------------------------------------------------------- |
| `attack <serial>` | Attack a mobile.                                                                                                    |
| `attacknearest`   | Attack the nearest hostile you can see. Never a blue innocent.                                                      |
| `war`             | Toggle war mode.                                                                                                    |
| `cast <spell>`    | Cast a spell by name, such as `cast heal`. If it asks for a target, answer with `target <serial>` or `target self`. |

**Riding**

| command          | what it does                                                  |
| ---------------- | ------------------------------------------------------------- |
| `mount [serial]` | Ride a mount. Leaves war mode first, so you do not attack it. |
| `dismount`       | Get off.                                                      |

**Talking**

| command                                             | what it does                                          |
| --------------------------------------------------- | ----------------------------------------------------- |
| `say <text>`                                        | Speak. `say bank` opens your bank box next to a bank. |
| `whisper <text>` / `yell <text>` / `emote <text>`   | The other speech kinds.                               |
| `party <text>` / `guild <text>` / `alliance <text>` | Party, guild and alliance chat.                       |
| `partybox <text>`                                   | `/<text>` in the chat box: `add`, `accept`, `loot`…   |

**Shops and trades**

| command                                         | what it does                                                                   |
| ----------------------------------------------- | ------------------------------------------------------------------------------ |
| `shop`                                          | What the open vendor sells. Open it with `say <vendor name> buy`.              |
| `buy <serial> <amount> [...]`                   | Buy from the open vendor.                                                      |
| `selllist`                                      | What the open vendor will buy from you. Open it with `say <vendor name> sell`. |
| `sell <serial> <amount> [...]`                  | Sell to the open vendor.                                                       |
| `trades`                                        | Open player-to-player trade windows.                                           |
| `accepttrade [serial]` / `canceltrade [serial]` | Accept or cancel a trade.                                                      |

**Menus and dialogs**

| command                                                      | what it does                                                                   |
| ------------------------------------------------------------ | ------------------------------------------------------------------------------ |
| `gumps`                                                      | List the dialogs the server has open.                                          |
| `gumpresponse <button> [switch ...] [text:<id>=<value> ...]` | Press a button on the open dialog, with any options ticked and text filled in. |
| `contextmenu <serial>`                                       | Right-click something and list its menu entries.                               |
| `contextpick <serial> <index>`                               | Choose one of those entries.                                                   |
| `prompt <text>` / `promptcancel`                             | Answer or decline a text prompt, such as naming a rune or a pet.               |
| `closepaperdolls [serial]`                                   | Close open paperdolls.                                                         |

**Places**

| command              | what it does                                                  |
| -------------------- | ------------------------------------------------------------- |
| `closest <category>` | The nearest bank, healer, moongate and so on. Needs map data. |
| `findpoi <text>`     | Search places by name, on every facet.                        |
| `poi`                | What map data is loaded, and its categories.                  |

**The client**

| command             | what it does                      |
| ------------------- | --------------------------------- |
| `show` / `hide`     | Bring up or hide the game window. |
| `quiet` / `verbose` | Less or more output in the log.   |
| `help`              | This list, with aliases.          |

Two files are handy while playing. `/tmp/cuolog` is everything the client sees, so `tail -f` it in
another terminal. `/tmp/cuostate.json` is your character right now: position, health, stats,
equipment, backpack, what you are fighting, and whether a walk is still in progress. It is safe to
read as often as you like:

```bash
jq -r '"\(.charName) \(.hits)/\(.maxHits) hp at (\(.charPosX), \(.charPosY))"' /tmp/cuostate.json
jq -c .nav /tmp/cuostate.json          # {"active":false,"status":"arrived",...}
```

## Shard gumps as Godot controls

The client draws the shard's gumps (`0xB0`, `0xDD`) with Godot Control nodes, in your client's own
gump art and font. They keep a classic gump's manners: drag one by any part that is not a control,
right-click or press Esc to close it (which answers the shard with button 0), and go on playing
around it. `--no-native-gumps` after `--` (or `DSS_NATIVE_GUMPS=0`) goes back to ClassicUO's.

- A gump with a command that has no native control yet (a hued `gumppic`, item art, tooltips) is
  drawn the classic way, whole, so every gump works.
- The agent and the testers read ClassicUO's gumps and do not see native ones. Under `--agent` the
  classic ones stay, unless you add `--native-gumps`. A touch screen always has the classic ones.

## Windows of the shard

`[labyrinth` opens a window with the hours of the Labyrinth's portals and floors, which stays true
while it is open, and a button that shows how you stand. `[progress`, `[bestiary` and `[epitaphs` open
theirs on a shard that has them. Later windows of the shard's own come the same way: the shard sends what a window holds and what changes in it, and the client draws it (the
layout is in [RFC-0010 §2](https://github.com/ds-shard/dss/blob/main/docs/rfcs/0010-server-driven-ui-and-client-fork.md)
of `ds-shard/dss`). Drag one by any part that is not a button; right-click it or press Esc to close
it. It opens again where you left it. One too tall for the client's window scrolls.

`--no-shard-windows` after `--` (or `DSS_SHARD_WINDOWS=0`) goes without them, and the shard
answers in text. It is so under `--agent`, which reads that text, unless you add `--shard-windows`,
and always on a telephone.

## The panel

What is your character's own is in one window with a page for each thing: Personagem, Bolsa, Skills,
Diário, Grupo, Mapa, Labirinto and Opções. "Painel" in the bar at the top opens it where you left it,
and so does Ctrl+Tab. The names at its left go from page to page, Ctrl+Tab goes to the next and
Ctrl+Shift+Tab to the one before, and each page has the key that stands beside its name. Esc goes back
a step and in the end shuts it; the foot of a page says which keys do something where you are. All
of it works with the mouse alone and with the keyboard alone. Ctrl+F goes to the search of a page that
has one.

With a gamepad, a window you open takes the D-pad: it goes to the nearest thing, and goes on while it is
held. A presses it and uses an item, B goes back a step and in the end closes, and Y lists what can be
done with the item. LB and RB turn the panel's pages, and scroll in any other window. View goes to the
next window and after the last one back to the world, and back again. The left stick walks all the
while. The foot of a page shows the buttons as they are printed on your gamepad, and the keys again once
you touch the keyboard. In our windows the buttons are always these, whatever they are bound to in the
world.

On a tablet the panel is there as well, and all of it goes by finger. A tap presses, and a push moves a list.
A push sideways takes an item out of the list, to be dropped where it should go. A long press on an item lists
what can be done with it, and on a button it shows the words that the mouse brings up. Windows move by their
paper, stick to each other, and grow by their lower right corner. The menu of pages is put away at first, for
the page to have the room. A screen that is less than 9.5 centimetres (3.75 inches) across, or stands upright,
has the client's old windows.

The names of the pages can be put away with "« Menu", and "» Menu" at the foot of the page brings them back.
Ctrl+M, or the button "»«", makes the panel compact, so that more of the world is in sight. There the menu is
away until you ask for it: it comes out beside the page, and goes again when you pick one. A page in a window
of its own has "» Menu" too, and it opens the panel.

Any page can have a window of its own, to stand beside the others: press the button with the arrow beside
"Fechar", or drag the page's name out of the menu. The map has one from the start, so M does not close the
page you are on. The same button, or dropping the window on the menu, puts the page back into the panel.
Windows stick to each other and to the edges of the screen when they come near. Drag one with Shift held
and all that stick to it go along. The lower right corner makes a window larger or smaller. Where each was
and how large is kept for the next time, and goes into the layouts you save in the options. A page's key
opens and closes its window, and Esc closes the one in front.

A page that is still to be made says so, and has a button for the window you know; until then its key
opens that window too. A page that is done opens in place of the client's window, whoever asks for it.
What each does is in [`ui/`](ui/README.md).

`--no-panel` after `--` (or `DSS_PANEL=0`) goes without it, and every window is the client's own. It is
so under `--agent`, which reads those, unless you add `--panel`, and always on a telephone.

## The fonts

The client writes in fonts of its own instead of the letters of the client data: what it draws with
Godot (the orbs, the shard's windows and gumps, the login and settings cards) and also ClassicUO's own
text (speech, the journal, classic gumps, tooltips). Each of them writes Portuguese whole. Headings are
gothic, with the capitals of a manuscript. Running text is a plain hand, with a bold, and its figures are
all of one width, so that numbers under each other line up. What is said and named over the world is in
broad letters near those of the first Ultima Online, with a dark rim that holds on any ground. They come with the client under the Open Font License, and whose they are is in
[`OFL.txt`](../../godot/GUO/src/Dss/Text/fonts/OFL.txt).

ClassicUO's letters are as tall as the ones they replace, with smooth edges, and drawn at the
resolution of your screen: with the interface at a scale of 2 they have twice the detail. Runes stay
as they are.

**Tamanho das falas** and **Tamanho do chat**, in the panel's options, make what is said over heads and
the lines of the chat small, medium or large, each by itself and apart from the scale of the interface.
Speech that is already on the screen keeps its size. Who has one font for all messages in the classic
options keeps that font.

`--font=PATH` after `--` (or `DSS_FONT=PATH`) writes running text in any `.otf` or `.ttf` file
instead. The client keeps its own when that file cannot write Portuguese, and says in its log what is
missing. `--font=classic` goes back to the letters of the client data everywhere.

## Language

The interface is in Brazilian Portuguese, the shard's language. `--no-portuguese` after `--` (or
`DSS_PORTUGUESE=0`) goes back to English, except for names the client saved in the
player's profile while in Portuguese: skill groups, macros and the info bar's labels. The texts are in
`godot/GUO/src/Dss/Text/pt-BR.json`: GUO's own by name, each beside the English it was written
from, and those of the client's data files by number. `scripts/check.sh` fails when GUO adds a text or
changes its English, so none falls back unseen. What GUO writes inside its code, and the words painted
on the client's buttons, are still English.

With `--font=classic`, half of the fonts have no accented letters, and three have some out of place; the
client draws them from the plain ones.

## Life and spirit orbs

The client shows hits and mana as two glass orbs in the bottom corners of the window, with stamina as
a gold arc around the life orb. The liquid turns green when you are poisoned, pale and still when you
are paralysed, and drains when you die. The orbs read the stats the shard already sends and take no
clicks. They grow with the window, to about a fifth of its height. `--no-orbs` after `--` (or
`DSS_ORBS=0`) leaves them out. On a touch screen, whose controls are in the same corners, they
are off until you ask with `--orbs`.

## Skills

`K` (or the paperdoll's button) opens the shard's own skills, 262 of them in twelve domains
(dss RFC-0046), in place of the classic scroll. "Minhas Skills" has what the character
practised, the best first; "Catálogo" has all there are, each trunk with its specialties
under it. A search that does not mind accents and three filters (trunk or specialty, attribute,
difficulty) narrow both down, and each domain is a chapter that says how many of its skills are left.

The right page tells of the skill that is picked: what it is for, what it is worth and why (the
character's own practice, or a part of what they know of another), what it was at its best and what it
falls to without use, and which skills it helps. There one stops or resumes learning it, and uses the
few that are used by asking. The keyboard does all of it: up and down choose, Enter opens a chapter
or shuts it, left and right go from page to page. The chat says when practice wakes a skill or raises it, as the
client's option for skill messages has it.

`--no-skills` after `--` (or `DSS_SKILLS=0`) goes back to the classic scroll with its 58 skills; so
does a touch screen, for now. The agent's `skills` and `useskill` follow what is in use.

## What the character sees

On a shard with a field of view (dss RFC-0066, on by default there) the ground your character
does not see is dark: what is behind its back, past the few tiles it notices all around, and what
a wall, a closed door or a hill hides. The shard tells the client how wide one sees and sends
nobody whom the character does not see. The client only darkens the ground (`Dss/Sight/`) and
keeps the walls one sees light up to their top. Whoever goes out of sight stays a moment where
they were last seen and then fades; no key acts on them meanwhile. A ghost sees everything. The
darkness does not know yet of walls that stand as live structures.

## The keyboard

The chat line is shut until you press Y or Enter, so every letter does something: WASD walks (Shift
runs, or walks if the options have you always run), E acts on what is in focus, F lists everything
you can do with it, Tab goes on to the next thing around, Q attacks, and one letter opens each window
(I the backpack, C the character, K the skills, J the journal, M the map). H shows them all, and
there you change them: choose one, press the key you want. Your choices are in `teclas.json` beside
the client's settings.

A window you open by key takes the arrows. The first of them shows a thin gold ring around a thing in it and
the next ones move it; Enter clicks what the ring is on, PgUp and PgDn scroll. The ring goes away when you
turn to the mouse, and Enter brings it back before it clicks anything. Space goes from one window to the next and back to the world, and Esc shuts
the window. A key with Ctrl or Alt, and one you have a macro on, stays the game's, but for the
panel's own (Ctrl+Tab, Ctrl+F).

`--no-keys` after `--` (or `DSS_KEYS=0`) leaves the keyboard as ClassicUO has it. On a touch
screen it is off until you ask with `--keys`.

## The thing in focus

Something is always in focus: what the mouse is over, else what you picked with Tab or a click, else
the nearest thing within two tiles. Its tile is marked and a card over it has its name, what the
shard says of it and what E would do. F, or a click, lists every deed; choose with a click, its number
or the arrows. When the thing is too far for the deed, your character walks up to it first. With
nothing around, F lists what you can do with yourself.

The deeds and their names come from the shard: its context menus in words
([RFC-0010](https://github.com/ds-shard/dss/blob/main/docs/rfcs/0010-server-driven-ui-and-client-fork.md)
of `ds-shard/dss`, §3). On a shard that offers none, F lists three of the client's own (use, attack
and look) and a click does what it does in ClassicUO. `--no-focus-card` after `--` (or `DSS_FOCUS=0`) goes without all of it.

## Map data

`closest`, `findpoi` and `goto <place>` need landmark data for your shard's map: where the banks,
healers, moongates and dungeon entrances are. None ships here, because every shard's map is
different. Without it, everything else works; only lookups by name or category do not.

### What the client loads

A directory of `.json` files, named by `DSS_POI_DIR` (or the client's `--poi-dir=` option). Every `.json` in it is
loaded and merged. Each file is one object whose `cells` map holds arrays of points:

```json
{
  "gridSize": 100,
  "cells": {
    "13,16": [
      {
        "x": 1336,
        "y": 1997,
        "z": 0,
        "map": 1,
        "name": "Britain Moongate",
        "category": "moongate",
        "major": true
      },
      {
        "x": 1332,
        "y": 1690,
        "z": 0,
        "map": 1,
        "name": "Britain Bank",
        "category": "bank"
      }
    ]
  }
}
```

The cell keys are bookkeeping from the converters and the client ignores them, so a hand-written
file with one cell holding every point is valid. Per point:

| field      | required | meaning                                                                                                                                                   |
| ---------- | -------- | --------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `x`, `y`   | yes      | world tile                                                                                                                                                |
| `z`        | no       | floor, for stacked buildings. Defaults to 0.                                                                                                              |
| `name`     | no       | what `findpoi` searches and `goto <name>` accepts                                                                                                         |
| `category` | no       | what `closest <category>` groups by. One lower-case word.                                                                                                 |
| `map`      | no       | facet: 0 Felucca, 1 Trammel, 2 Ilshenar, 3 Malas, 4 Tokuno, 5 Ter Mur. Leave it out only on a single-facet shard; a point without it matches every facet. |
| `major`    | no       | `true` for notable entries. Cosmetic.                                                                                                                     |

The agent's guides look up these categories by name, so use them exactly: `bank`, `healer`,
`moongate`, `stables`, `down` (a dungeon entrance, at the tile you walk into) and `teleporter`.
Any other category is yours to choose, but keep it consistent: `blacksmith` and `blacksmiths` are
two different categories to `closest`.

### Converting a marker pack

Most shards publish map markers in the UOAM `.map` format that the classic world-map tools and
the classic world map tools read. One file per theme, one landmark per line:

```
+INN: 5165 30 1 Seeker's Inn
^type   x    y  facet name
```

A leading `+` marks a notable entry, `-` the rest. Convert the whole pack:

```bash
python3 .claude/skills/uo-poi-data/map_to_poi.py --src <dir of .map files> --out <poi dir>
```

It writes one `.json` per `.map`, turns the marker type into the category (lower-cased, with the
few renames the guides need such as `STAIRSDOWN` to `down` and `STABLE` to `stables`), keeps the
facet from each line, and prints the counts plus any line it could not parse.

### Converting a CSV you wrote

For a shard with no marker pack, or to add the handful of places you actually use, write rows of
`x,y,z,name,category,color[,major]` with no header:

```
1332,1690,0,Britain Bank,bank,yellow
1336,1997,0,Britain Moongate,moongate,yellow,true
```

and convert:

```bash
python3 .claude/skills/uo-poi-data/csv_to_json.py places.csv     # writes places.json next to it
```

This converter has no facet column. On a multi-facet shard, add `"map": <n>` to each point in
the output, or write the JSON by hand.

### Pointing the client at it

Put the `.json` files in a directory of their own and set `DSS_POI_DIR` to its absolute
path. The data loads on the first lookup, so after changing it restart the client.
Then check it:

```
dss> poi                 # categories and counts that loaded, or why nothing did
dss> closest bank
dss> findpoi moongate    # searches every facet and says when a match is on another one
```

To add a place you found on foot, read your position from `/tmp/cuostate.json` while standing on
it, add a row to your CSV, reconvert, and restart.

## Under the hood

For the curious. None of this is needed to use it.

- The command engine runs inside the client process, under `godot/GUO/src/Dss/Agent/`. The
  rest of GUO is touched in only a handful of places (`docs/UPSTREAM_TOUCHES.md`).
- Commands arrive by appending a line to `/tmp/cuocmd`. Replies and game narration go to
  `/tmp/cuolog`. The character's state is published continuously to `/tmp/cuostate.json` and the
  nearby world to `/tmp/cuoworld.json`. `dss` is a thin front end over those files.
- Route planning is the fork's own, so it can open doors, but each step is taken exactly the way
  the game window takes it, so the shard sees normal movement.
- `cli/uo` is a small Python library for scripts: read state, send actions, wait for outcomes.
  The combat and navigation scripts under `.claude/skills/` are built on it.
- [`playing.md`](playing.md) is the agent's operating manual and carries the details this guide leaves out.

# Upstream

This client is a fork of [Godot Ultima Online](https://github.com/DatMoshu/Godot-Ultima-Online),
which brings [ClassicUO](https://github.com/ClassicUO/ClassicUO) onto Godot. GUO's own README,
wiki and contribution notes live there. Licenses are in `NOTICE` at the repo root.

This project does not distribute any copyrighted game assets. In order to run this client you'll
need to legally obtain a copy of the Ultima Online Classic Client. Using a custom client to connect
to official UO servers is strictly forbidden.

Ultima Online(R) © Electronic Arts Inc. All Rights Reserved.
