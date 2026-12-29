# AGENTS.md — Constitution of `dss-client`

This file is the **single root source of truth** for human contributors and AI agents.
`CLAUDE.md` MUST remain a single-line pointer (`@AGENTS.md`).

> **Rules live in `AGENTS.md`. Rationale lives in `docs/rfcs/`.**
> Never duplicate a fact across two files (`one-owner-per-fact`).

`dss-client` ([`ds-shard/dss-client`](https://github.com/ds-shard/dss-client)) is the Godot shard client for [`ds-shard/dss`](https://github.com/ds-shard/dss).
It is [Godot Ultima Online](https://github.com/DatMoshu/Godot-Ultima-Online) (GUO) with
the shard's features added: the agent surface, the capability handshake and the shard's own
extensions. It takes over from the project's earlier
ClassicUO/FNA client, which is no longer developed. It is a hobby, community project under the AGPL.

**How to work in the GUO code** (Godot, `godot-console`, launchers, data pipeline, ClassicUO
parity) is GUO's own guide, [`docs/upstream/GUO-AGENTS.md`](docs/upstream/GUO-AGENTS.md). Follow it
for engine work, except where this file says otherwise.

---

## 1. Settled Decisions (Do Not Re-Litigate in PRs)

| Area | Settled Decision | Reference |
| :--- | :--- | :--- |
| Base | GUO `main`, **merged** (never rebased) into ours; the last merged GUO commit is in `GUO_BASE` | RFC-0005 ([where it is](docs/rfcs/README.md)) |
| ClassicUO | Reached through GUO only. GUO's pin (`docs/upstream/UPSTREAM_PIN.json`) is the ClassicUO commit we build on | RFC-0005 |
| Shard code | Our own code lives in `godot/GUO/src/Dss/`, namespace `GUO.Dss`. GUO files get only small hooks into it | RFC-0005 §2 |
| Earlier client | Features of the earlier ClassicUO client move over in the slices of RFC-0005's feature map, one slice per PR. Moved files keep their header | RFC-0005 |
| Server contract | Anything beyond the classic protocol is gated by the capability bits of dss RFC-0017 §3. With no bits announced, the client behaves as plain GUO | dss `docs/rfcs/0017-shard-client.md` |
| Scope | Client machinery and classic UO assets, in the shard's own style; not an emulation of OSI systems | dss RFC-0017 §9 |
| License | The combined work is **AGPL-3.0-or-later** (`COPYING`). Files from GUO, ClassicUO and Navrey keep their BSD-2-Clause notice (`LICENSE`). New files carry an AGPL header | [`NOTICE`](NOTICE) |
| Automation | Local `scripts/check.sh` === our CI job | RFC-0005 |

---

## 2. Layout (Single Owner)

| Path | Owner of | Origin |
| :--- | :--- | :--- |
| `godot/GUO/`, `tools/`, `launchers/`, `docs/` (except below) | The client, its tools and their docs | GUO (BSD-2) |
| `godot/GUO/src/Dss/` | Shard features: capability handshake, agent surface, body scale, miasma grey, the shard's own windows | ours (AGPL; files moved from the earlier client keep their header) |
| `tools/dss_tests/` | Tests for `Dss/`, run by `scripts/check.sh` | ours (AGPL) |
| `launchers/dss/` | `agent.sh`/`.bat`: start the client for an agent (`--agent`, `.env` account) | ours (AGPL) |
| `cli/`, `.claude/skills/uo-*` | Shell CLI (`cli/dss`), the `uo` Python library, and agent play skills | ours (moved from the earlier client) |
| `docs/dss/` | `playing.md` (the agent play manual), `client.md` (the player guide) and `ui/` (our windows, and how to make one) | ours (moved from the earlier client) |
| `testers/` | Game testers: headless clients on a test shard, their runner and checks (RFC-0002) | ours (AGPL, moved from the earlier client) |
| `docs/rfcs/` | Rationale for rules that are only ours | ours |
| `docs/UPSTREAM_TOUCHES.md` | Every GUO file we changed, and why | ours |
| `docs/upstream/GUO-AGENTS.md`, `GUO-CLAUDE.md` | GUO's own agent guide, moved aside | GUO |
| `sources/ClassicUO/` | Upstream ClassicUO at GUO's pin, fetched locally and gitignored, read only | ClassicUO |

---

## 3. Invariants

1. **Upstream-touch ratchet.** A file that exists in `GUO_BASE` and differs in our tree MUST be
   listed in `docs/UPSTREAM_TOUCHES.md` with a one-line reason. `scripts/check.sh guards` fails
   otherwise. Prefer a hook plus code under `Dss/` over editing GUO logic.
2. **Provenance.** Ported code starts with a header naming its source, commit and license, for
   example `// Moved from the project's earlier ClassicUO client, 9387b92 Capabilities/Capability.cs`.
3. **No unlicensed code.** Code from a repository with no license is never copied, read for
   translation, or paraphrased line by line.
4. **No game data in the repo.** EA client files (`*.mul`, `*.uop`, `*.idx`, `*.def`) are never
   committed. GUO reads your own install in place. Derived geometric/topological metadata
   (`shapes.jsonl`, `shapes.overrides.jsonl`, `topology.uoma`) may remain in git only inside
   `godot/GUO/src/Game/Shapes/` and `godot/GUO/src/Game/Enclosures/data/` (policy and provenance
   in `docs/upstream/UOHD_WORLD.md`, enforced by `scripts/check.sh guards`).
5. **Capability-gated.** A shard feature that changes what the client sends or expects is off
   until the server announces its capability bit.
6. **No secrets or personal paths.** Machine settings stay in gitignored local configuration.

---

## 4. Local Commands

```bash
scripts/check.sh guards   # ratchets only: upstream touches, doc budgets, CLAUDE.md pointer
scripts/check.sh          # guards + build the client and the CLI + tools/dss_tests (what our CI runs)
cli/dss help         # the agent command list (see docs/dss/playing.md)
```

Building needs .NET SDK 10 with the .NET 8 runtime, and ClassicUO at GUO's pin in
`sources/ClassicUO` (`launchers/pipeline/00_bootstrap.sh` fetches it). Running the client needs
Godot 4.7.2 .NET. The dev server is dss on `127.0.0.1:2593`.

---

## 5. Merging GUO

1. `git fetch upstream && git merge upstream/main` on a branch named `upstream/<date>`.
2. Resolve conflicts in favour of GUO, then re-apply our hook.
3. Update `GUO_BASE` to the merged GUO commit and re-run `scripts/check.sh`.
4. One PR per GUO merge; no feature work in it.

---

## 6. Work Queue

The queue is the unified **`ds-shard` GitHub Project #1** (https://github.com/orgs/ds-shard/projects/1), shared with [`ds-shard/dss`](https://github.com/ds-shard/dss) (see server `RFC-0039`). There is no other task list.

- **Statuses:** `Triage` → `Backlog` → `Ready` → `In Progress` → `In Review` → `Done` (plus `Blocked`).
- **Local agents:** check `scripts/board status` / `scripts/board ready --repo dss-client` and claim with `scripts/board claim <N>` (assigns `@me` and moves the card to `In Progress`).
- **Cloud agents (without `project` scope):** start with an open issue labelled `agent-ready` and claim via `gh issue edit <N> --add-assignee @me`. `.github/workflows/project-sync.yml` mirrors labels (`agent-ready`, `blocked`, `P0`–`P3`, `area:client-guo`) and PR state onto the board automatically.
- Do not start issues labelled `blocked` (waiting on another issue or on `ds-shard/dss`).
- Existing client labels stay: `slice` (a step of RFC-0005), `shard` (capability-gated extension), `upstream`, `infra`.
- Claim an issue by opening its PR early, with `Closes #N` in the body. One issue per PR.
- New work you find on the way becomes a new issue (`scripts/board new --repo dss-client ...`), not a side change in your PR.

---

## 7. Pull Requests

One feature or one slice per PR. Normal PRs, not drafts. A slice names the earlier client's commit it
moves from in the PR body.
