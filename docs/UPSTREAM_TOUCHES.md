# Upstream touches

Every file that exists in GUO at `GUO_BASE` and differs in this tree, with the reason.
`scripts/check.sh guards` keeps this list exact: a missing line fails, and so does a line for a
file that no longer differs. Keep each change as small as a hook into our own code.

| File | Why it differs |
| :--- | :--- |
| `AGENTS.md` | Our constitution. GUO's guide moved to `docs/upstream/GUO-AGENTS.md` |
| `CLAUDE.md` | The one-line pointer to `AGENTS.md`. GUO's moved to `docs/upstream/GUO-CLAUDE.md` |
| `godot/GUO/src/Game/Scenes/LoginScene.cs` | One hook after `0x91` that announces the shard capability bits (`Notatree/Capabilities/`, #2) |
| `godot/GUO/src/Network/PacketHandlers.cs` | One `0xBF` case that hands the capability answer to `Notatree/Capabilities/` (#2) |
