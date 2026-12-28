---
name: dss-ui-feel-cycle
description: "Use alongside dss-ui-cycle and godot-ui-cycle for the friction audit, visual self-critique, and feel-review handoff of a modern-retro Dss UI issue. Use when modernizing a player loop or when a player-visible UI PR needs before/after evidence and specific feel questions."
---

# Dss UI feel cycle (`dss-client`)

This skill adds the player-feel layer on top of the repo's two existing UI skills. Do not fork them:

- `.claude/skills/dss-ui-cycle/SKILL.md` owns taking one interface issue from the board to a PR.
- `.claude/skills/godot-ui-cycle/SKILL.md` owns the Godot layout, input, state and audit loop.
- `docs/rfcs/RFC-modern-retro-ui.md` owns the modern-retro contract and points to the owners of
  look, words, evidence and the open Project #1 slices.

Use this skill for Stage 1 friction audits and Stage 3 feel-review handoffs; use the owners above
for everything between.

## Hard constraints

- All new UI code lives under `godot/GUO/src/Dss/` (namespace `GUO.Dss.*`). Never write into
  `godot/GUO/src/Notatree/` — it is rename debris from before #67.
- Use `UoTheme`, `GameFont`, `Dss/Ui/Kit/`, `tools/dss_ui/run.py`, `tools/dss_tests/Ui/` and the
  existing `docs/dss/ui/` patterns. No second theme, `UiSandbox`, test runner, or task list.
- Work comes from the unified `ds-shard` GitHub Project #1:
  `scripts/board ready --repo dss-client`, then `scripts/board claim <N>`. Do not start an issue
  labelled `blocked`; do not create a parallel `docs/tasks/` queue.
- Keep `AGENTS.md` at or under 14336 bytes (currently ~7 KB) and `CLAUDE.md` exactly `@AGENTS.md`.
  Do not edit `GUO_BASE` files without a minimal hook and an entry in `docs/UPSTREAM_TOUCHES.md` in
  the same commit.
- Player-facing words are Brazilian Portuguese beside the thing they name; keep `--no-panel`,
  `--agent`, touch and capability-bit fallbacks intact. No game data or personal paths in Git.

## Stage 1 — Friction audit before writing code

Pick **one** player loop named by the claimed issue (never "modernize everything"). Write the
friction note at the top of the issue/PR draft:

1. **Current loop:** exact click/key/drag count and mouse-to-key travel in today's client, naming
   the existing Dss page/window and files you would extend (check `docs/dss/ui/` and the open
   issues #95–#100 first).
2. **Target loop:** exact target interaction in modern-retro terms (for example one-key transfer,
   hover comparison, Esc/Back order, one focusable control per action). State what the shard
   actually sends; if a new packet/capability is needed, stop and open a `ds-shard/dss` issue.
3. **Fit:** confirm the change uses `UoTheme`/`Ui/Kit`, whole pixels, Portuguese strings, and the
   existing page/window owner. Note the fallback (`--no-panel`/classic) and any `blocked` dependency.
4. **Budget:** target `0` new upstream GUO files; if one hook is unavoidable, name the exact file
   and `UPSTREAM_TOUCHES.md` reason before editing.

## Stage 2 — Build and self-verify with the existing tools

1. **Model/view split:** pure logic in `godot/GUO/src/Dss/**/<Name>Model.cs` (no Godot/`World`);
   `Sample()` includes the bad cases (empty, crowded, long Portuguese strings, large numbers,
   error/disabled, reused entries). View in the owning `PanelPage`, `ShardPane` or `Dss/Hud/`
   class, built from Godot `Control`s in code, created once and filled in place. Read state on the
   existing page cadence/signals; never poll mutable world globals per frame.
2. **Tests:** add `tools/dss_tests/Ui/<Name>Tests.cs` in `DssTests.Ui` with `static void
   Run(Action<bool, string> check)`; model files and `Ui/` tests are discovered automatically by
   `tools/dss_tests/DssTests.csproj`. Run
   `python3 tools/dss_ui/run.py check` (which runs `./scripts/check.sh`, including `dss_tests`).
3. **Pictures and play:**
   - Fast wrapper: `./scripts/ui_capture.sh <page>[,<page>] [--4k] [--play] [--classic]` — a thin
     wrapper over the existing `tools/dss_ui/run.py`; it fails non-zero if Godot/client data is
     missing.
   - Direct commands: `python3 tools/dss_ui/run.py cards --page <page> --scale 1,2` and
     `python3 tools/dss_ui/run.py play --page <page> --scale 1,2` (plus `--classic`). Use
     `--size 3840x2160`, `--size 1280x800` and `--size 1024x600` where layout is affected.
   - **Open the PNGs** (cards and play) and check: no cut/overlapping/off-frame text or controls,
     crisp whole-pixel scaling, readable contrast, visible focus/selection, untouched orbs/focus
     card/hotbar, and `--classic` still works. `cards` fails by itself on the cut, overlapping and
     off-frame ones and on what the keyboard misses; do not build a competing checker.
   - `tools/dss_ui` uses `UO_CLIENT_DATA`, `DSS_GODOT`, `DSS_XVFB_RUN` and `DSS_UI_RUNS`; it finds
     the Godot pinned by the launchers rather than assuming `godot` is on `PATH`.
4. **Audit like a player:** walk the loop mouse-only and keyboard/gamepad-only back to walking;
   verify Escape/`Back()` order, focus trap/restore on modal close, empty/full/error states, rapid
   repeats, resize/orientation, close/reopen, and no leaked controls or timers. Run the owning
   `godot-ui-cycle` audit for findings and priorities. For player-visible surfaces also follow
   `tools/content_review` / `docs/review/content_visual_review.md` when its scope applies.
5. **Guard docs and scripts:** if the PR changes Markdown, skills or scripts, run
   `python3 tools/docs_lint/run.py`, `python3 tools/privacy_scan/run.py` and
   `python3 tools/agent_skills/run.py --check`.

## Stage 3 — Feel-review handoff in the PR

Never report only "tests pass". Put these in the PR body:

- `Closes #N` and the one player loop changed.
- **Before vs. after** click/key/drag counts for that loop.
- **Evidence:** picture paths or attached screenshots with commit, viewport/size, scale, profile
  and client data; name what was inspected. Include `--classic` fallback when applicable.
- **Walk coverage:** what was exercised mouse-only, keyboard/gamepad-only, by touch if relevant, and
  explicitly what was **not tested** (physical gamepad/device, live shard cases, etc.).
- **Upstream touches:** `None`, or the exact file and one-line hook added to
  `docs/UPSTREAM_TOUCHES.md` in this commit.
- **2–3 specific feel questions** for the owner to tune (for example hover delay, target size,
  motion/reduced-motion behaviour, shortcut conflict), grounded in the captures.

Stop and ask the owner before adding a server packet/capability, a new default key, removing a
classic window, changing `UoTheme`/style ownership, or working around an issue labelled `blocked`.
