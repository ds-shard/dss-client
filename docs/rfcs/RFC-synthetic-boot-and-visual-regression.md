<!-- SPDX-License-Identifier: AGPL-3.0-or-later -->

# RFC: Zero-UO-Data Synthetic Boot Mode & GPU Visual Regression Harness

- **Status:** Draft
- **Target:** `ds-shard/dss-client` (Godot 4 / .NET 10)
- **Companion:** `ds-shard/dss` (`0xBF 0x4E5B` BIM-lite wire protocol)

## 1. Motivation

Two friction points currently slow down iteration and external contributions on `dss-client`:

1. **Proprietary asset gate:** Booting `dss-client` requires a local Ultima Online Classic installation (`MUL`/`UOP` files). External contributors, grant reviewers, and GitHub Actions CI cannot launch the client or verify rendering without proprietary game data.
2. **Unverified GPU render pass:** Pure-C# logic in `BimStructureStore`, `BimProjectionTable`, `BimRenderPlanner`, and `DssMapModel` is covered by `DssTests`, but Godot-side presentation—`GameScene.BimStructures.cs`, authoritative 3D `RoofCutaway`/`RoomPeeling`, per-tile `DepthZ` sorting, `StairsSync` sprites, smoke/heat overlays, and `DssMapControl`—is only checked manually during live playtests.

This RFC specifies a **clean-room `--synthetic` boot mode** and an **automated GPU screenshot regression harness** that run locally and in headless Linux CI with zero proprietary UO files.

## 2. Non-Goals

- Recreating Britannia or replacing the existing UO `MUL`/`UOP` loader for live shards.
- Shipping any UO-derived textures, palettes, or golden captures in Git.
- Replacing `DssTests` unit tests (this harness complements them at the Godot render layer).

## 3. Part A — Synthetic Boot Mode (`--synthetic`)

### Activation
Passing `--synthetic` on the command line (or setting `DSS_SYNTHETIC_ASSETS=1`) bypasses `MUL`/`UOP` file discovery and initializes `SyntheticAssetProvider` instead of the legacy `FileManager` art/map loaders.

### Procedural In-Memory Assets
`SyntheticAssetProvider` synthesizes deterministic, in-memory `Godot.ImageTexture` assets at startup (nothing written to disk, zero copyrightable UO data):

| Asset Class | Synthetic Representation | Purpose |
| :--- | :--- | :--- |
| **Terrain tiles** | `44×44` / `88×88` isometric diamond grid, tint-banded by Z level | Verifies elevation, camera pan, and tile alignment |
| **BIM assemblies** | Distinct flat-shaded `88×88` sprites registered via `BimProjectionTable.RegisterSpriteOverride(assemblyId, junctionKind, path)` | Verifies wall junctions, breaches, open/closed/locked portals, and stairs |
| **Atmosphere** | Procedural radial alpha mask | Verifies `TryGetAtmosphereAt` smoke/heat tint and alpha blending |
| **Mobiles** | High-contrast silhouette + facing indicator | Verifies `CalculateTileDepthZ` front-to-back occlusion against BIM walls |
| **Radar / Map** | Muted Dungeon & Stone biome palette fed into `DssMapControl` | Enables corner minimap and fullscreen map without `radarcol.mul` |

### Operating Modes
1. **Offline Fixture Mode (`--synthetic --fixture <path.json>`):** Skips networking and replays a recorded sequence of `0xBF 0x4E5B` BIM packets and mobile states directly into `BimStructureStore` and `GameScene`. Used by CI and deterministic visual tests.
2. **Live Shard Mode (`--synthetic --host 127.0.0.1:2593`):** Connects normally to a running `dss` server (for example `rafdonia_bim_structures` or `uo-bench` worlds) so developers can test server changes with zero UO client files.

## 4. Part B — GPU Screenshot Regression Harness

### Canonical BIM Visual Fixtures
Four deterministic JSON fixtures under `tests/visual/fixtures/` cover the Cycle 9–15 client stack:

1. **`bim_cutaway_2floor.json`**: 2-storey building with the player inside Floor 0. Verifies `RoofCutaway.cs` / `RoomPeeling.cs` hides Floor 1 and the roof while preserving exterior walls.
2. **`bim_stairs_depth.json`**: Active stairwell (`StairsSync`) with mobiles positioned both behind (NW) and in front (SE) of walls. Verifies `CalculateTileDepthZ` (`(x + y) + (127 + z) * 0.01f + 0.5f`) and stair rendering.
3. **`bim_portal_breach.json`**: Closed, open, and breached `WallPortal` segments on the same wall. Verifies `ResolvePortalGraphic` and breach overlays.
4. **`bim_atmosphere_and_map.json`**: Multi-cell fire/smoke gradient (`CellAtmosphere` `0x06`) with `DssMapControl` visible. Verifies smoke/heat alpha compositing and live BIM minimap overlays.

### Capture Runner (`scripts/check-visual.sh`)
For each fixture, the runner launches Godot with fixed parameters:

```bash
xvfb-run -a godot --rendering-driver opengl3 \
  --resolution 1280x720 \
  -- --synthetic \
     --fixture tests/visual/fixtures/bim_cutaway_2floor.json \
     --capture-out /tmp/dss-visual/bim_cutaway_2floor.png \
     --settle-frames 5 \
     --quit-after-capture
```

- **Fixed state:** Viewport locked to `1280×720` (`scale = 1.0`), fixed camera offset, fixed tick/clock, and 5 settled frames before `GetViewport().GetTexture().GetImage().SavePng(path)`.
- **Headless Linux CI:** Runs under `LIBGL_ALWAYS_SOFTWARE=1` (Mesa `llvmpipe` provided via `flake.nix`) so runners without a physical GPU produce reproducible frames.

### Diffing & Golden Management
- **Golden images:** Stored in `tests/visual/golden/*.png`. Because every pixel originates from `--synthetic`, committing golden PNGs carries zero UO IP risk.
- **Comparison:** A comparator checks each capture against its golden PNG using per-pixel delta and SSIM (default tolerance: `<= 0.25%` pixels with channel diff `> 4/255`).
- **Failure artifacts:** On mismatch, the runner writes a 3-panel `golden | actual | amplified-diff` PNG to `tests/visual/out/` and exits non-zero. Updating baselines is explicit (`./scripts/check-visual.sh --update-golden`).

## 5. NixOS & CI Integration

- Add `xorg.xvfb`, `mesa`, and `python3Packages.pillow` to `flake.nix`'s `devShell`.
- Gate PRs in `dss-client` on:
  1. `dotnet run --project tools/dss_tests/DssTests.csproj`
  2. `dotnet build godot/GUO/GUO.csproj`
  3. `./scripts/check-visual.sh` (uploading `tests/visual/out/` on failure)
- **IP guard:** `--capture-out` refuses to execute unless `--synthetic` is active, preventing accidental commits of UO-derived imagery.

## 6. Rollout Plan

1. **Phase 1 — Synthetic Boot:** Implement `SyntheticAssetProvider`, `--synthetic` CLI flag, and procedural `RegisterSpriteOverride` population; verify live connection to `dss` without UO files.
2. **Phase 2 — Fixture Player & Captures:** Add `--fixture` / `--capture-out` hooks in `GameScene`, author the 4 canonical BIM fixtures, and record initial golden PNGs.
3. **Phase 3 — CI & Art Review Reuse:** Wire `./scripts/check-visual.sh` into GitHub Actions, then reuse the same fixture runner as the foundation for an 88×88 vs. 44×44 visual review gallery.
