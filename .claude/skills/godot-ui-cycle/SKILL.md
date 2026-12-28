---
name: godot-ui-cycle
description: "Godot-specific development and audit cycle for dss-client's Godot Control UI: layout, scale, focus, text, event-driven state, rendered pictures and evidence-backed findings. Use when building or auditing GUO cards and menus, Dss panel pages/windows, HUD/hotbar or editor screens."
---

# Godot UI development and audit cycle

The engine-level loop for UI built from Godot `Control` nodes. The project is pinned to
Godot 4.7.2 .NET; check the pinned API over the older
[Godot UI quick reference](../../../docs/engine-reference/godot/modules/ui.md).

The owners are elsewhere and stay there:

| What | Where |
|---|---|
| GUO's own Godot UI look, palette, frames, controls, type and pixel scale | [uo_godot_style.md](../../../docs/ui/uo_godot_style.md) |
| A Dss panel page or window: model, kit, `Sample()`, `Controls`, keyboard, `Back()` | [docs/dss/ui/README.md](../../../docs/dss/ui/README.md) |
| Drawing and playing a Dss page | [tools/dss_ui/README.md](../../../tools/dss_ui/README.md) |
| Evidence types, P0-P3 findings and verdicts | [review contract](../../../docs/review/contract.md) |
| Captures and verdicts for player-visible surfaces | [content visual review](../../../docs/review/content_visual_review.md) |

Use [dss-ui-cycle](../dss-ui-cycle/SKILL.md) first when taking one Dss interface issue from the
board to a PR; use this skill inside it and for every other Godot UI change. For editor
workspace review use [guo-ui-review](../guo-ui-review/SKILL.md); ported classic gumps already are
the client and go through [content_review](../../../tools/content_review/README.md) instead.

## Scope

Applies to any Godot `Control` tree in the repo: GUO cards/menus/first-run screens, Dss
`PanelPage`, `ShardPane`, HUD and hotbar, quick search, and editor tabs/docks. It does not apply
to ported classic gumps or to the web `site/`. Web anti-slop detectors and live-reload design
tools do not inspect `.tscn`, C#, themes or `UoTheme`; do not use them as acceptance.

## Before editing

1. Read the owning doc(s) above and the issue/ADR that names the screen. Find the actual node
   class/scene and who owns the theme, focus, input and state.
2. Look for the existing piece first: `UoTheme`, `GameFont`, the Dss kit (`Parts`, `ListRow`,
   `ItemCell`, `Meter`, `ShardPane`), or the existing editor helper. Extend it; do not start a
   parallel theme, font, frame or control.
3. Write down the contract in the issue/PR: which target sizes and devices (desktop, Steam Deck
   1280x800, small 1024x600, mobile/second screen if supported), which inputs (mouse, keyboard,
   gamepad, touch), which states (empty, full, long text, error, disabled, closed/reopened).

## Development loop

### Layout and look

- Build the UI from `Control` nodes; keep HUDs under a `CanvasLayer`. Anchor top-level panels
  and let `Container`s place children. With anchors, use
  `set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)` when both anchors and offsets must
  move; never manually position a `Container`'s children.
- Use one inherited theme (`UoTheme` / the screen's theme) instead of per-node
  `add_theme_*_override` exceptions, and keep whole-pixel scale and nearest-neighbour sampling.
  The UO look is the client's own frames, fonts and palette; no rounded rectangles, soft shadows
  or decorative gradients.
- Colour carries state only; provide an icon, shape or label as well. Text must survive its
  longest real translation and value (Dss words are Brazilian Portuguese in the source), and
  stay readable against its ground. Never hard-code English widths.
- Put the bad cases in `Sample()` (empty, full, long names, big numbers, error/disabled) rather
  than only a happy path. Controls are made once and filled in place so the one under the
  pointer or focus does not vanish on refresh.

### Input and flow

- Make every action reachable by mouse and by keyboard/gamepad. Give a screen one focused
  control when it opens, and again when a screen above it closes. Anything a gamepad must reach
  needs a focusable `Control`; set focus neighbours (or Dss `Toward`) where the automatic
  geometry guess is wrong.
- `Back()` / Escape undoes one step and closes the panel when it says false. A modal traps focus
  and restores the screen below on close; disable focus and mouse on the screen below
  (`focus_behavior_recursive` / `mouse_behavior_recursive` on Godot 4.5+ or the project's
  equivalent) rather than only moving focus.
- Godot 4.6+ keeps mouse and keyboard/gamepad focus separate: hover does not prove the
  controller focus. Test both. Do not leave an invisible full-rect `Control` with
  `MouseFilter = Stop` over the game or other controls.
- Paused overlays need `ProcessMode = Always`; use unscaled time for their motion. Exercise each
  interaction once mouse-only and once keyboard/gamepad-only, back to walking.

### State, authority and lifetime

- UI reacts to signals/events and updates only when the value changes; do not poll game state
  every frame. On connect, set the initial value once because signals do not replay.
- Dss pages follow the ownership rules in `docs/dss/ui/README.md`: no button speaks to the
  shard for the player, nothing is drawn as done before the shard says it, and a new send needs
  the announced capability bit.
- On close/destroy and hot reload, unsubscribe signals, release textures/owned objects and
  cancel pending work. Reopen the screen to prove nothing leaked or duplicated.

## Audit loop

Evidence is what you ran or saw, not what the source looks like. Use the review contract's
evidence table and finding format (P0-P3), and say what was not tested.

1. **Checks.** Run the narrow check first, then `scripts/check.sh` (for Dss pages
   `python3 tools/dss_ui/run.py check` covers it). For a Dss page run the model cases in
   `tools/dss_tests/Ui/`, `python3 tools/dss_ui/run.py cards --page <name> --scale 1,2`, and
   inspect the pictures; `play --page <name>` exercises it in the world by mouse/keyboard.
2. **Rendered pictures.** Never accept from a headless pass alone; it draws nothing. Cover
   desktop, Steam Deck 1280x800 and small 1024x600 for player surfaces, plus ultrawide/4:3,
   mobile or second screen if the surface supports them. Dss cards cover scale 1 and 2 and
   3840x2160 where relevant. Record viewport, scale, client data version and profile. For
   player-visible gumps/overlays use `tools/content_review` (`check --changed origin/main`, then
   `case`/`batch`, `approve` tied to the source hash) under the content visual standard; editor
   surfaces are counted apart.
3. **Layout audit.** At each state and size, check anchors/containers, cut or overlapping text,
   text size and contrast, controls outside their frame/screen, safe areas on touch devices,
   target sizes, consistent spacing and whole-pixel sampling.
4. **Input audit.** Open each screen and record initial focus; walk every control and
   direction; try Escape/Back; open/close a modal and check the focus trap and restore; reopen;
   verify mouse-only and keyboard/gamepad-only, touch where supported, and a paused overlay.
   Synthetic input is not a physical gamepad/device check; report which was used.
5. **State and lifetime audit.** Empty/full/error/disabled states, long translations, rapid
   repeats, resize/orientation, close/reopen, hot reload/plugin disable, no stray timers or
   owned objects.
6. **Findings.** For each issue give file/line or symbol, trigger, observed evidence, user
   impact, smallest fix and acceptance check. Rank P0-P3. A green build, fixture or headless
   run never proves visual or interaction acceptance.

## Done when

- the UI uses the existing kit/theme and matches the owning style doc;
- mouse and keyboard/gamepad reach every action, with focus opening, moving, trapping and
  restoring correctly;
- rendered pictures at the supported sizes show no cut/overlap/off-frame text or controls and
  the layout survives the `Sample()` bad cases;
- `scripts/check.sh` passes, and content review/verdict is updated when a player-visible
  surface changed;
- the PR evidence names commands, captures at stated size/scale, and what was not tested.
