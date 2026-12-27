---
name: dss-ui-cycle
description: "Take one interface issue of dss-client from the board to a pull request: a panel page, a window or a HUD part under godot/GUO/src/Dss. Use when asked to run the interface cycle, or to work on a UI issue. Not for ported classic gumps (guo-ui-review)."
argument-hint: "[issue number]"
user-invocable: true
---

# One interface issue, from the board to a pull request

How a page is made and what it may not do is in `docs/dss/ui/README.md`. The tool that draws and
plays it is in `tools/dss_ui/README.md`, the queue in `AGENTS.md` §6. This is only the order of the work.

1. **Take it.** `scripts/board ready --repo dss-client`, then claim it. Leave an issue whose "Waits
   on" is not on `main` yet. One issue, one branch, one pull request.
2. **Look before writing.** Read the code the issue names as it is on `main` now. If a page or a
   piece of the kit does part of it, extend that one. If the issue is already done, say so on it and stop.
3. **Find the data.** Name the packet or property that carries each thing you will show. If the
   shard does not send it, open an issue in `dss` and leave that part out.
4. **Test what decides.** The model goes in `tools/dss_tests/Ui/`, with the empty case and the
   refusal. The hard cases to look at go in `Sample()`.
5. **See it.** `run.py cards --scale 1,2`, then `play`, and open the pictures. Go through it once by
   mouse only and once by keyboard only, back to walking.
6. **Close it.** `scripts/check.sh` passes, the page's file in `docs/dss/ui/` is true, and the pull
   request says `Closes #N`, shows the pictures and names what was not tested.

Stop and ask the owner when the issue needs a server change, a new default key, or the removal of a
classic window.
