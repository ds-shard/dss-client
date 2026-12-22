# Upstream touches

Every file that exists in GUO at `GUO_BASE` and differs in this tree, with the reason.
`scripts/check.sh guards` keeps this list exact: a missing line fails, and so does a line for a
file that no longer differs. Keep each change as small as a hook into our own code.

| File | Why it differs |
| :--- | :--- |
| `AGENTS.md` | Our constitution. GUO's guide moved to `docs/upstream/GUO-AGENTS.md` |
| `CLAUDE.md` | The one-line pointer to `AGENTS.md`. GUO's moved to `docs/upstream/GUO-CLAUDE.md` |
| `godot/GUO/src/Game/Scenes/LoginScene.cs` | One hook after `0x91` that announces the shard capability bits (`Notatree/Capabilities/`, #2) |
| `godot/GUO/src/Network/PacketHandlers.cs` | One `0xBF` case that hands the capability answer to `Notatree/Capabilities/` (#2); `Get(id)` so the agent's narrator can wrap a handler at run time (#4) |
| `godot/GUO/src/Bootstrap/Main.cs` | One line in `_Ready` that attaches the agent node (`Notatree/Agent/AgentNode`, #4) |
| `godot/GUO/src/Game/UI/Gumps/TradingGump.cs` | Exposes the other trader's name to the agent (#4) |
| `godot/GUO/src/Network/OutgoingPackets.cs` | Gump replies with no switches or text entries send zero counts instead of crashing (#4) |
| `godot/GUO/src/Automation/McpHost.cs` | Lists and dispatches the `notatree_command` MCP tool (`Notatree/Mcp/AgentCommandTool`, #6) |
| `.gitignore` | Ignores GUO's publishing workflows, which are removed from the fork (#9) |
| `.github/workflows/pages.yml` | Removed and ignored: it publishes GUO's site (#9) |
| `.github/workflows/release.yml` | Removed and ignored: it publishes GUO's releases (#9) |
| `.github/workflows/wiki.yml` | Removed and ignored: it publishes GUO's wiki (#9) |
| `docs/wiki/Install-and-Update.md` | Point release workflow link at upstream GUO after removing `.github/workflows/release.yml` (#23) |
