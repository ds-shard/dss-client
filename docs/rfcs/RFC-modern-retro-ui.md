<!-- SPDX-License-Identifier: AGPL-3.0-or-later -->

# RFC: Modern Retro UI Architecture & Feel Contract (`GUO.Dss`)

- **Status:** Proposed, unnumbered draft (same convention as `RFC-synthetic-boot-and-visual-regression.md`)
- **Scope:** `ds-shard/dss-client`, player-facing Godot UI under `godot/GUO/src/Dss/`
- **Related:** [RFC-0001](0001-one-panel.md), RFC-0005 (GUO base and the earlier client's feature map), `dss` RFC-0017 §3 (capability gating), [dss UI guide](../dss/ui/README.md), [UO Godot style guide](../ui/uo_godot_style.md), [Modern Options ADR-0024](../ui/modern/options.md), [UPSTREAM_TOUCHES.md](../UPSTREAM_TOUCHES.md)
- **Baseline:** generated against `dss-client` `main` at `4a4d1d2f` (2026-12-28)

## 1. Purpose

The client already has a coherent native UI stack and a working issue queue. What was missing was a
single statement of the **modern-retro contract** — which owners rule the look, input and evidence,
what is already settled, and where the remaining player-feel work lives — so a new slice extends the
existing UI instead of rebuilding it or introducing a parallel kit.

This RFC is rationale, not a second rulebook. Where a fact has an owner, use the owner:

| Fact | Owner |
| :--- | :--- |
| Repository constitution, paths, work queue, PR rules | [AGENTS.md](../../AGENTS.md) |
| The panel, pages, models, `Sample()`, `Back()`, words and ownership rules | [docs/dss/ui/README.md](../dss/ui/README.md) |
| GUO's Godot look, palette, frames, type and art-pixel scale | [docs/ui/uo_godot_style.md](../ui/uo_godot_style.md) and `godot/GUO/src/Input/Touch/UoTheme.cs` |
| Modern Options screen tokens (ADR-0024, gump 1) | [docs/ui/modern/options.md](../ui/modern/options.md) |
| Every GUO file modified in this fork | [docs/UPSTREAM_TOUCHES.md](../UPSTREAM_TOUCHES.md) |
| Evidence, findings and verdicts | [docs/review/contract.md](../review/contract.md) |
| Player-visible capture standard | [docs/review/content_visual_review.md](../review/content_visual_review.md) |
| How to draw and play a page | [tools/dss_ui/README.md](../../tools/dss_ui/README.md) |

## 2. Ownership and guardrails

1. **Code ownership.** Shard UI lives in `godot/GUO/src/Dss/` under namespace `GUO.Dss.*`:
   `Dss/Ui/` (pages, kit, shell, palette, windows), `Dss/Hud/` (orbs, hotbar, HUD), `Dss/Focus/`
   (focus card, verbs, item tips), `Dss/ShardUi/` (`ShardPane`, `ShardWindow`, `UiTree`),
   `Dss/Keys/` (keyboard, key ring, options rebinding) and `Dss/Skills/`. There is no
   `Notatree/` source tree; leftover gitignored `*.uid` files there are rename debris, not a home
   for new code.
2. **Upstream hooks stay minimal.** Extend `Dss/` and use the existing hooks in
   `GameController.cs`, `Main.cs`, `PacketHandlers.cs` and `UIManager.cs` before editing GUO logic.
   Every changed GUO file must already be, or be added and explained, in
   [UPSTREAM_TOUCHES.md](../UPSTREAM_TOUCHES.md). `./scripts/check.sh guards` is the ratchet.
3. **No parallel theme, kit, tool or task list.** Use `UoTheme`, `GameFont`, `Dss/Ui/Kit/`
   (`Parts`, `ListRow`, `ItemCell`, `Meter`, `TipView`, `Hand`, `AmountPane`), `tools/dss_ui`,
   `tools/dss_tests/Ui/` and Project #1. A new primitive belongs in `Dss/Ui/Kit/` only when no
   existing piece can carry it; a new list of work belongs in GitHub Project #1
   (`scripts/board new --repo dss-client`), never in a second `docs/tasks/` queue.
4. **Portuguese words.** Dss strings are Brazilian Portuguese in the source beside the thing they
   describe, with accents and clilocs where the client has them; English is for code comments, docs
   and commit/PR text unless the owner says otherwise.
5. **Capability gating.** Any behaviour that changes what the client sends or expects is off until
   the shard announces the matching bit (`godot/GUO/src/Dss/Capabilities/Capability.cs`,
   `dss` RFC-0017 §3). Local ergonomics (focus ring, local tooltips, layout presets, palette search
   over known state) may work locally while classic fallbacks stay intact. `--no-panel`,
   `--shard-windows`, `--agent` and touch defaults stay honoured.

## 3. Visual contract

- **One visual owner.** Build cards from `UoTheme` and the client's own art as
  [docs/ui/uo_godot_style.md](../ui/uo_godot_style.md) describes: resizepic frames tiled, not
  stretched; whole-pixel art scale (`UoTheme.PixelScale`, `GUO_UI_SCALE` for desktop override);
  client font 1 / `GameFont` roles; colour carries state only, never decoration or state alone;
  no rounded rectangles, soft shadows or gradients.
- **Options-specific tokens are not a global second theme.** The `#0c0c0c` @ 95% panel,
  `#6c6c6c` 1-art-px rules, `#eeeade` cream text, `#9c9c9c` headings, `#3a3a3a` selected page,
  `#e0b050` lit and 26-art-px row height in
  [docs/ui/modern/options.md](../ui/modern/options.md) are the accepted look for the Modern
  Options screen (ADR-0024). If a new screen needs a value not in `UoTheme`, add it to the owner
  (`UoTheme` and the style doc) rather than copying a second palette.
- **Readability first.** Text must survive its longest real Portuguese value and translation;
  truncation uses an explicit ellipsis; tables/numbers must not jitter as they tick; focus and
  selection stay visible by shape plus colour. A target the player must hit is at least the kit's
  minimum touch size, and whole controls are targets where the pattern allows (as in Options rows).
- **Sizes.** Design at scale 1 and 2 first; inspect desktop (1280x720 / 1920x1080 logical and
  3840x2160 where layout is affected) plus Steam Deck 1280x800 and small 1024x600 for player-open
  surfaces, per [content_visual_review.md](../review/content_visual_review.md). Whole-pixel scale
  must stay crisp at 4K.
- **Motion is a polish layer, owned by #99.** No motion may delay input from the first frame, change
  meaning, or survive the reduced-motion option; captures for visual review must be deterministic.
  Until #99 lands, do not invent per-window animation libraries.

## 4. Layer and input contract

### Layers on `main`

| Layer | Owner |
| :--- | :--- |
| World and diegetic overlays | GUO world, nameplates, overhead text |
| Classic gumps | GUO legacy gump layer |
| `60` | `Dss/Hud/OrbHud.cs` (orbs) |
| `61` | `Dss/Focus/FocusView.cs` (focus card, tile mark) |
| `65` | `Dss/ShardUi/ShardPane.cs` and everything built on it: `GamePanel`, `ShardWindow`, `HotbarView`, container/shop/trade windows, `PalettePane` |
| `66` | `Dss/Keys/WindowKeys.cs` keyboard ring |
| `67` / `68` | `Dss/Ui/Shell/UiNode.cs` (`TipView` / `HandView`) |
| `90+` | GUO system cards/modals |

Keep new elements inside the existing band unless the owning file says otherwise; HUD elements must
not cover the orbs, the focus card or the hotbar at 1x/2x and must not take clicks meant for the
world.

### Input and focus

1. **One input path.** `GameController` forwards input to `ShardPane` and `GameKeys`; a pane is a
   `SubViewport` handed events by `ShardPane.HandleInput`, as described in
   [docs/dss/ui/README.md](../dss/ui/README.md). Do not add a second global input grabber or an
   invisible full-rect `Control` with `MouseFilter = Stop` over the game.
2. **One keyboard ring, mouse and gamepad parity.** Every action is reachable by mouse and by
   keyboard/gamepad: focused control on open, arrows/`Toward` where geometry guesses wrong, `Enter`
   activates, `Tab`/`Shift+Tab` traverses, modals trap focus and restore the screen below on close.
   Native Godot 4.6+ keeps mouse and controller focus separate; test both rather than assuming hover
   is focus.
3. **Escape unwinds one step at a time.** Existing `ShardPane` order: cancel a target cursor, leave
   a text field, put back a held item, close the front non-sticky pane; page `Back()` unwinds one
   in-page step before the panel closes. Ctrl+K toggles `PaletteWindow` and restores the previous
   field; do not change that ordering casually, and do not toggle war mode while a pane is open.
4. **Existing shortcuts are settled.** Ctrl+K (`Dss/Ui/Palette/`), Space window ring,
   `Dss/Hud/Hotbar/` keys 1–0, `F` deeds, `Y`/Enter chat and page keys live in `Dss/Keys/KeyMap.cs`
   and per-page `Hints`. New defaults need owner approval; no button or palette entry may speak for
   the player (the bar explicitly refuses speaking macros).
5. **Classic and touch fallbacks.** `--no-panel` restores the client's windows; `--agent` and touch
   screens keep the behaviours the owning files describe. A modern feature that cannot keep its
   fallback fails review.

## 5. Verification contract

Every player-facing UI PR satisfies both evidence and guardrails:

1. **Gates:** `python3 tools/dss_ui/run.py check` (which runs `./scripts/check.sh`: guards, client and
   CLI Release builds, Python tests, `testers` checks, `tools/dss_tests`). For doc/skill/script
   changes also run `python3 tools/docs_lint/run.py`, `python3 tools/privacy_scan/run.py` and
   `python3 tools/agent_skills/run.py --check` as applicable.
2. **Model tests:** pure logic lives in `godot/GUO/src/Dss/**/<Name>Model.cs` and is checked by
   `tools/dss_tests/Ui/<Name>Tests.cs` (`DssTests.Ui`, `static Run(Action<bool, string> check)`),
   discovered automatically — no csproj edit for a model/page. `Sample()` owns the bad cases: empty,
   full/overcrowded, long Portuguese names, big values, error/disabled, and reused entries.
3. **Captures:** `python3 tools/dss_ui/run.py cards --page <name> --scale 1,2` for offline sample
   pictures and `play --page <name> --scale 1,2` for in-world mouse/keyboard scenes, plus
   `--classic` for the fallback. Use `--size 3840x2160`, `--size 1280x800` and `--size 1024x600`
   where layout is affected. `scripts/ui_capture.sh` is only a thin convenience wrapper around these
   existing commands — it is not a second harness, and it must fail non-zero if Godot or client data
   is missing.
4. **Eyes, not just logs:** inspect the PNGs against the content visual standard and the review
   contract; a green build/headless pass never proves layout or feel. Record commit, viewport,
   scale, client data version/profile, mouse-only walk, keyboard/gamepad walk, and what was not
   tested. Player-visible surfaces use `tools/content_review` when its scope applies.
5. **Automated layout/focus checks:** **#94** adds cut-text, overlap, out-of-window, target-size and
   keyboard-reachability failures to `tools/dss_ui/run.py`; until it lands, inspect these manually
   and do not add a competing checker.

## 6. What is already on `main` (do not rebuild)

- The unified panel and pages (RFC-0001): `GamePanel`, `PanelPage`, `PanelBook`, pages for Bag,
  Character, Skills, Journal, Party, Map, Labyrinth and Options; model/view split, `Sample()`,
  `Remembered`, `--no-panel`/classic fallback.
- Ctrl+K quick search (`Dss/Ui/Palette/`), the 10-slot hotbar (`Dss/Hud/Hotbar/`), orb HUD
  (`Dss/Hud/OrbHud.cs`), focus card/verbs (`Dss/Focus/`), item tips (`Dss/Ui/Kit/TipView.cs`),
  dual-pane bag/container/shop/trade windows, `ShardPane` Escape/focus handling, `ShardWindow`
  and `UiTreeView` with Labyrinth embedding, and the `guo_ui`/`ui_snapshot` inspection surfaces.
- `tools/dss_ui/run.py` cards/play/check, `tools/dss_tests/Ui/` tests, `docs/dss/ui/` page docs and
  the `dss-ui-cycle` / `godot-ui-cycle` skills.

Do not re-create equivalents (`UiSandbox`, `NotatreeTests`, a new `CommandPalette`, `TabbedJournal`,
`RetroThemeBuilder`, etc.). If a baseline piece has a gap, extend its owning file and issue.

## 7. Open player-feel slices in Project #1

These issues already exist in the unified `ds-shard` Project #1; this RFC does not file a second
queue. Check status with `scripts/board status --repo dss-client` and claim with
`scripts/board claim <N>`; respect `blocked` labels per AGENTS.md §6. Target paths are starting
owners, not permission to fork a second module; final paths follow the owning docs.

| Slice | Issue | State on 2026-12-28 | Primary target paths | Upstream touches |
| :--- | :--- | :--- | :--- | :--- |
| Feel harness | [#94](https://github.com/ds-shard/dss-client/issues/94) | `agent-ready` P1 — do first | `tools/dss_ui/run.py`, `tools/dss_ui/ui.py`, `Dss/Ui/Shell/Rehearsal.cs`, `Dss/Ui/**/` `Sample()`/`Back()`, `tools/dss_tests/Ui/` | 0 new GUO files |
| Refused-action feedback | [#96](https://github.com/ds-shard/dss-client/issues/96) | `agent-ready` P1 | `Dss/Hud/` or `Dss/Ui/Kit/` notice model/view, existing journal/system-message hooks, `tools/dss_tests/Ui/`, `tools/dss_ui/scenes/` | prefer 0 new; if unavoidable, reuse an already-listed file and update its reason |
| Target HUD frame | [#95](https://github.com/ds-shard/dss-client/issues/95) | `agent-ready` P1 | `Dss/Hud/` model/view built on `Dss/Ui/Kit/Meter.cs`, `Dss/Ui/Shell/UiNode.cs` or `OrbHud` attach point, `tools/dss_tests/Ui/`, `tools/dss_ui/` sample/capture | 0 new GUO files |
| Journal actor actions | [#97](https://github.com/ds-shard/dss-client/issues/97) | `agent-ready` P2 | `Dss/Ui/Pages/Journal/JournalModel.cs`, `JournalPage.cs`, `JournalRow.cs`, `tools/dss_tests/Ui/JournalTests.cs`, `tools/dss_ui/scenes/diario.py` | 1 GUO file (`JournalManager.cs`) + `UPSTREAM_TOUCHES.md` |
| Worn-item comparison | [#100](https://github.com/ds-shard/dss-client/issues/100) | `blocked` P2 | `Dss/Ui/Kit/TipModel.cs`, `TipView.cs`, bag/shop/focus callers, `tools/dss_tests/Ui/`, `tools/dss_ui/scenes/` (`bolsa`, `loja`, `foco`, `recipiente`) | 0 new GUO files |
| Reduced motion | [#99](https://github.com/ds-shard/dss-client/issues/99) | `blocked` P3 | `Dss/Ui/Kit/` motion helper (only if needed), `Dss/Ui/Pages/Options/OptionsModel.cs`/`OptionsPage.cs`, `tools/dss_tests/Ui/OptionsTests.cs`, `tools/dss_ui/scenes/opcoes.py` | 0 new GUO files |
| Named window layouts | [#98](https://github.com/ds-shard/dss-client/issues/98) | `blocked` P3 | `Dss/Ui/Shell/Remembered.cs`, new pure layout model under `Dss/Ui/Shell/`, `tools/dss_tests/Ui/`, `tools/dss_ui/` | 0 new GUO files |

Adjacent queue items for server-driven windows and agent coverage live in Project #1:
[#91](https://github.com/ds-shard/dss-client/issues/91) (inspect/click `ShardUi`), [#93](https://github.com/ds-shard/dss-client/issues/93)
(testers for extensions) and [#22](https://github.com/ds-shard/dss-client/issues/22) (server-side
`ui_tree` screens). They extend `Dss/ShardUi/` and `Dss/Agent/`; no new UI kit is needed.

## 8. Acceptance for any modern-retro UI PR

- One issue, one branch, one PR with `Closes #N`; scope belongs to the issue and the owning docs.
- No new parallel theme/kit/harness/task list; `UoTheme` + `UoTheme.PixelScale` continue to own look.
- Model tests and `Sample()` bad cases cover the changed logic; `tools/dss_ui` cards and play scenes
  pass at scales 1 and 2, including classic fallback; inspected captures are linked/described with
  viewport/scale/commit and untested paths named.
- Mouse-only and keyboard/gamepad-only walks both work; Escape/`Back()` order and focus restore are
  verified; capability gating and `--no-panel`/`--agent`/touch fallbacks are preserved.
- `scripts/check.sh` passes; any new GUO touch is in `UPSTREAM_TOUCHES.md` in the same commit;
  docs/skills/scripts pass docs_lint, privacy_scan and agent_skills checks when touched.
