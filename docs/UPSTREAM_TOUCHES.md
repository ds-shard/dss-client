# Upstream touches

Every file that exists in GUO at `GUO_BASE` and differs in this tree, with the reason.
`scripts/check.sh guards` keeps this list exact: a missing line fails, and so does a line for a
file that no longer differs. Keep each change as small as a hook into our own code.

| File | Why it differs |
| :--- | :--- |
| `AGENTS.md` | Our constitution. GUO's guide moved to `docs/upstream/GUO-AGENTS.md` |
| `CLAUDE.md` | The one-line pointer to `AGENTS.md`. GUO's moved to `docs/upstream/GUO-CLAUDE.md` |
| `launchers/dev/build.sh` | Compiles with `dotnet build` and then imports on Linux too, as GUO does on macOS: Godot 4.7.2 crashed there when `--build-solutions` also did the first import |
| `godot/GUO/src/Game/Scenes/LoginScene.cs` | One hook after `0x91` that announces the shard capability bits (`Dss/Capabilities/`, #2) |
| `godot/GUO/src/Network/PacketHandlers.cs` | One `0xBF` case that hands the capability answer to `Dss/Capabilities/` (#2), one that hands a body scale to `Dss/Body/` (#20), one for the miasma's grey in `Dss/Miasma/` (#21), one for the shard's windows in `Dss/ShardUi/` (#40), one for what can be done with a thing in `Dss/Focus/`, and one for the shard's skills in `Dss/Skills/` (#52); `Get(id)` so the agent's narrator can wrap a handler at run time (#4); one line in `CreateGump` and one in the `0xBF` close-gump case that let `Dss/Gumps/` draw and close shard gumps as Godot controls (#33); in `MegaCliloc`, the words the shard wrote itself are not put in capitals (`Dss/Focus/WorldFocus`, #80); one `0xBF` case for the field of view, one line in `DeleteObject` that lets whoever goes out of sight fade and one in `UpdateObject` that ends it (`Dss/Sight/`, dss RFC-0066); `UsesUohdProtocol` gate on `0xBF 0x0084` (`WorldClockWire`) and `0xBF 0x0087` (`ShipSnapshot`) (#113); one `0xBF` case for the land the shard's maps start from, in `Dss/LiveMap/` (#39); one line in `DenyMoveItem` (`0x27`) that shows lift/drop refusals near the character (`Dss/Hud/RefusalView`, #96); one line in `EnterWorld` that leaves a shard with no land of its own when the install has no maps (`Dss/LiveMap/NoMaps`, #183) |
| `godot/GUO/src/Game/Movement/ClientColumnSource.cs` | Whoever is out of sight and still fading stands in nobody's way (`Dss/Sight/SightFades`, dss RFC-0066) |
| `godot/GUO/src/Network/Mods/PacketMods.cs` | The `0xBF` subcommands of `Dss/` are on the list of what the client handles itself, so a mod must declare an override to take one |
| `godot/GUO/src/Client/GameController.cs` | One hook before the game's own input that hands our windows and the keyboard layer the events meant for them (`Dss/Keys/GameKeys`, `Dss/ShardUi/ShardPane`, #33, #40) |
| `godot/GUO/src/Bootstrap/Main.cs` | One line in `_Ready` that puts the interface in Portuguese (`Dss/Text/Portuguese`), one that attaches the agent node (`Dss/Agent/AgentNode`, #4), one that attaches the life and spirit orbs (`Dss/Hud/OrbHud`, #35), and three for the thing in focus (`Dss/Focus/WorldFocus`), the keyboard (`Dss/Keys/GameKeys`) and the shard's skills (`Dss/Skills/SkillSheet`, #52), and one for what our own windows share (`Dss/Ui/Shell/UiNode`, #69) |
| `godot/GUO/src/Bootstrap/UohdShot.cs` | Uses `Constants.ITEM_VIEW_RANGE` and `Constants.LIGHT_RANGE_MARGIN` in `CheckItemRange` instead of hardcoded 32/38 |
| `godot/GUO/src/Game/Constants.cs` | Provisory 2x vision range: `MAX_VIEW_RANGE` 24→48, `ITEM_VIEW_RANGE` 32→64, `LIGHT_RANGE_MARGIN` 6→12 |
| `godot/GUO/GUO.csproj` | Embeds the interface's Portuguese texts (`Dss/Text/pt-BR.json`), and the fonts of `Dss/Text/fonts/` with their license |
| `godot/GUO/src/Assets/ClilocLoader.cs` | Our Portuguese goes over the client's numbered texts, under the player's own `Clilocs.txt` (`Dss/Text/Portuguese`) |
| `godot/GUO/src/Assets/FontsLoader.cs` | `partial`; draws the accented letters that a classic font lacks (`Dss/Text/AccentedLetters`), and at the end of `Load` writes our letters into the client's font slots; the width of a space moved to `Dss/Text/FontsLoader.Letters.cs`, as ours is narrower |
| `godot/GUO/src/Client/Client.cs` | One line before the client data loads that asks for those letters, so the editor and the probes still see the data as it is, and the atlas they are drawn from begins again when the interface's scale changes (`Dss/Text/ClassicLetters`) |
| `godot/GUO/src/Render/FontGlyphAtlas.cs` | One hook that paints our letters into the atlas, smooth and at the resolution of the screen (`Dss/Text/ClassicLetters`) |
| `godot/GUO/src/Render/RenderTarget2D.cs` | A target can hold more pixels than what is drawn to it measures: a letter of ours is sharp at a scale of 2, and art looks as it did |
| `godot/GUO/src/Render/RenderTargets.cs` | Makes the interface's target so, at the density `Dss/Text/ClassicLetters` picks for the scale |
| `godot/GUO/src/Game/GameObjects/RenderedText.cs` | Our letters are painted in their hue, which the shader would give to their soft edges too strongly |
| `godot/GUO/src/Game/UI/Gumps/WorldMapGump.cs` | The world map's picture is named by .NET's MD5 and shown before it is written, so it comes in a quarter of the time (`Dss/LiveMap/MapPicture`) |
| `godot/GUO/src/Game/Managers/WorldMapEntityManager.cs` | Keeps party and guild map positions active while the panel's Map page is shown (`Dss/Ui/Pages/Map/`, #76) |
| `godot/GUO/src/Game/Managers/JournalManager.cs` | Preserves the speaker's `Serial` on `JournalEntry` and resets it to `0` on entry reuse (`Dss/Ui/Pages/Journal/`, #97) |
| `godot/GUO/src/Game/UltimaLive.cs` | A block the shard sends reloads also when it lost its last static or its chunk is not loaded, and `Dss/LiveMap/` gives each running client a copy of the maps of its own; the agent's path planner forgets the block (#42); `Dss/LiveMap/ExploredLand` is told which blocks the shard asks about and which it sends, for the map (#188); `ULMapLoader.Load` checks `ReferenceEquals(..., this)` so a second live shard opens its maps (#45); `CheckForShardMapFile` asks `Dss/LiveMap/OwnBase` first, which makes a map of the land the shard named and leaves the install's alone (#39) |
| `godot/GUO/src/Input/Touch/UoTheme.cs` | One hook in `Font` that puts our font of running text, or the player's own, before the client's (`Dss/Text/PlayerFont`, #49); the letters of Portuguese in the client's font; calmed button plate interior, readable disabled captions, darker `Danger`, and tiled scrollbar thumb (#136) |
| `godot/GUO/src/Input/Touch/TouchInput.cs` | Hands touch events to open `ShardPane` windows (`Dss/ShardUi/ShardPane`, #62) |
| `docs/ui/uo_godot_style.md` | Documents the plate, disabled caption, title, scrollbar thumb, and stamina meter readability adjustments (#136) |
| `godot/GUO/src/Input/Touch/JournalReader.cs` | Knows the lines of the system by their name in Portuguese too (`Dss/Text/Portuguese`) |
| `godot/GUO/src/Input/GodotInput.cs` | `ToKeycode` is internal: the keyboard layer asks whether the player has a macro on a key (`Dss/Keys/GameKeys`) |
| `godot/GUO/src/Input/Gamepad/GamepadInput.cs` | A pad's click reaches the shard's windows before the game (`Dss/ShardUi/ShardPane`); in both presets `Dss/Keys/PadKeys` is asked first about each button, for our windows (#201) |
| `godot/GUO/src/Input/Gamepad/PadWizard.cs` | The offer of "Set controls" says that Escape puts it away (`Dss/Keys/PadWizardExit`) |
| `godot/GUO/src/Game/Scenes/GameScene.Camera.cs` | A step by key runs while Shift is down (`Dss/Keys/GameKeys`) |
| `godot/GUO/src/Game/GameCursor.cs` | No classic tooltip over the thing in focus: its card says it (`Dss/Focus/FocusView`) |
| `godot/GUO/src/Game/GameActions.cs` | A click that asks for a thing's context menu lists what can be done with it (`Dss/Focus/WorldFocus`), and what opens the skills opens the shard's own (`Dss/Skills/SkillsWindow`, #52) |
| `godot/GUO/src/Game/Managers/MacroManager.cs` | `Close` and `Minimize` macros for `MacroSubType.Skills` also close the shard's `SkillsWindow` or the panel when showing `PageId.Skills` (`Dss/Skills/SkillsWindow`, `Dss/Ui/Pages/Skills/`, #90) |
| `godot/GUO/src/Game/Managers/UIManager.cs` | One hook in `Add` that opens a window of ours in the place of the client's (`Dss/Ui/Shell/ClassicWindows`, #69) |
| `godot/GUO/src/Game/UI/Gumps/TopBarGump.cs` | A button "Painel" that opens our panel (`Dss/Ui/Shell/GamePanel`, #69); Portuguese labels for the UOHD-only buttons ("Câmera", "Gestos", "Barco", #116) |
| `godot/GUO/src/Game/UI/Gumps/TradingGump.cs` | Exposes the other trader's name to the agent (#4) |
| `godot/GUO/src/Game/UI/Gumps/ShopGump.cs` | Exposes the wares it was given to our shop window (`Dss/Ui/Windows/Shop/`, #78) |
| `godot/GUO/src/Game/UI/Gumps/SystemChatControl.cs` | `/loot` tells the shard, as the party window does (#41); messages start to the right of the life orb (`Dss/Hud/OrbHud`, #35); its lines have a font and a size of their own (`Dss/Text/WorldText`) |
| `godot/GUO/src/UI/Authoring/AuthoredGumpView.cs` | A `resizepic`'s nine pieces in the order the client data has them; GUO tiled the bottom right corner over the middle (#33) |
| `godot/GUO/src/Game/World.cs` | A logout switches the party's loot choice off, as the shard does (#41); one line in `Update` that takes away who has faded out of sight (`Dss/Sight/SightFades`, dss RFC-0066) |
| `godot/GUO/src/Network/OutgoingPackets.cs` | Gump replies with no switches or text entries send zero counts instead of crashing (#4) |
| `godot/GUO/src/Automation/McpHost.cs` | Lists and dispatches the `dss_command` MCP tool (`Dss/Mcp/AgentCommandTool`, #6); `guo_ui` tells the words of a control that draws them itself (`Dss/Ui/Kit/IReadOut`, #69) |
| `godot/GUO/src/Game/GameObjects/Views/MobileView.cs` | Draws, bounds and picks a mobile at its body scale, around the feet, through the helpers in `Dss/Body/Mobile.BodyScale.cs` (#20); who is faint, going out of sight or coming into it, casts no shadow (`Dss/Sight/SightFades`, dss RFC-0066) |
| `godot/GUO/src/Game/Managers/MessageManager.cs` | Text over the world has a font and a size of its own (`Dss/Text/WorldText`) |
| `godot/GUO/src/Game/GameObjects/EntityTextContainer.cs` | Shifts overhead damage above a mobile's scaled head through `Dss/Body/Mobile.BodyScale.cs` (#27); its numbers are written by `Dss/Text/WorldText` |
| `godot/GUO/src/Game/GameObjects/Mobile.cs` | Shifts overhead speech above a mobile's scaled head through `Dss/Body/Mobile.BodyScale.cs` (#27) |
| `godot/GUO/src/Game/Managers/HealthLinesManager.cs` | Scales overhead health percentage and target brackets around a mobile's feet through `Dss/Body/Mobile.BodyScale.cs` (#27) |
| `godot/GUO/src/Game/UI/Gumps/NameOverheadGump.cs` | Shifts overhead name plates above a mobile's scaled head through `Dss/Body/Mobile.BodyScale.cs` (#27); their font is that of `Dss/Text/WorldText` |
| `godot/GUO/src/Render/PostFx/PostFxStack.cs` | Runs the shard's grey pass from `Dss/Miasma/` after the player's look, when the server asks (#21) |
| `godot/GUO/src/Render/UltimaBatcher2D.cs` | An optional `scale` on `DrawShadow` and `DrawCharacterSitted`, as `Draw` has (#20) |
| `godot/GUO/src/Render/shaders/uo_hue_core.gdshaderinc` | Includes `Dss/Body/sharp_bilinear.gdshaderinc` and skips hueing a sprite it already hued (#20) |
| `godot/GUO/src/Render/shaders/uo_hue.gdshader` | One `NT_SHARP_BODY` line after the art is sampled (#20) |
| `godot/GUO/src/Render/shaders/uo_hue_cover.gdshader` | One `NT_SHARP_BODY` line after the art is sampled (#20) |
| `godot/GUO/src/Render/shaders/uo_hue_multimesh.gdshader` | One `NT_SHARP_BODY` line after the art is sampled (#20) |
| `godot/GUO/src/Render/shaders/world_sprite.gdshaderinc` | One `NT_SHARP_BODY` line after the art is sampled (#20) |
| `godot/GUO/src/Render/DepthWorld/ordered_world_fragment.glsl.txt` | The same sharp bilinear sampling in the Depth World program (#20) |
| `godot/GUO/src/Render/SpeedMode/surface_fragment.glsl.txt` | The same coverage in the lighting surface pass (#20) |
| `godot/GUO/src/Render/DepthWorld/OrderedWorldCapture.cs` | Admits the sharp bilinear mode bit, so a scaled body does not reject the frame (#20) |
| `godot/GUO/src/Render/DepthWorld/UltimaBatcher2D.OrderedWorld.cs` | Carries the page's texel size in a scaled body's unused normal (#20) |
| `.gitignore` | Ignores GUO's publishing workflows, which are removed from the fork (#9) |
| `.github/workflows/pages.yml` | Removed and ignored: it publishes GUO's site (#9) |
| `.github/workflows/release.yml` | Removed and ignored: it publishes GUO's releases (#9) |
| `.github/workflows/wiki.yml` | Removed and ignored: it publishes GUO's wiki (#9) |
| `docs/wiki/Install-and-Update.md` | Point release workflow link at upstream GUO after removing `.github/workflows/release.yml` (#23) |
| `tools/android/README.md` | "In GitHub Actions" describes our `android-apk.yml` and how to set the signing secrets, in place of GUO's removed `release.yml` |
| `tools/android/run.py` | Marks the unpacked `gradlew` executable, so the export runs on Linux and macOS |
| `tools/android/test_source_template.py` | A test for that |
| `launchers/_shared/config.local.sh.example` | The sample `UO_CLIENT_DATA` points at `~/dev/UO-Data/`, the client data folder name that dss's `uo-server.example.toml` uses too |
| `LICENSE` | PR #214’s UltimateProtocol BSD-2-Clause notice (`a17fdf92`), not yet on `ultimate-dream/main` `f8c61c3c` |
| `docs/upstream/UOHD_WORLD.md` | PR #214’s code/asset provenance section (`a17fdf92`), not yet on `ultimate-dream/main` `f8c61c3c` |
| `godot/GUO/addons/guo_editor/EditorSmokeAiToggle.cs` | PR #214’s platform-specific stage read-lease test (`03cdfc4e`), not yet on `ultimate-dream/main` `f8c61c3c` |
| `godot/GUO/addons/guo_editor/EditorSmokePathfinder.cs` | PR #214’s pathfinder workspace ownership test (`03cdfc4e`), not yet on `ultimate-dream/main` `f8c61c3c` |
| `godot/GUO/src/Assets/MapLoader.cs` | An install with no map files loads, with a warning in the log, where it stopped the client (#183) |
| `godot/GUO/src/Bootstrap/DataSources.cs` | `HasMaps` says whether a folder has the first map, which is no longer required (#183) |
| `godot/GUO/src/Bootstrap/DataRequirements.g.cs` | Generated: `map0` and `statics0` are in a table of their own, `Maps` (#183) |
| `godot/GUO/src/Bootstrap/FirstRunScreen.cs` | Says of a folder with no maps that only some shards can be played on it (#183) |
| `godot/GUO/src/Bootstrap/SafFolder.cs` | Still looks for the first map in a folder that cannot be listed (#183) |
| `tools/guo/formats.py` | The first map is not required; `map_files()` names it (#183) |
| `tools/datasources/run.py` | Writes the table `Maps` too (#183) |
| `tools/guo/test_config.py` | A test that an install with no maps is valid (#183) |
| `docs/data_formats.md` | No facet is required to boot (#183) |
| `tools/network_tests/ModTests.cs` | Reads the wire constants of the `Dss/` cases in `ExtendedCommand`, so the check of that list covers them |
| `tools/editor_smoke/README.md` | PR #214’s stage read-lease test wording (`03cdfc4e`), not yet on `ultimate-dream/main` `f8c61c3c` |
| `godot/GUO/src/Game/Constants.cs` | PR #214’s port-deviation comment on UOHD publication radii (`aa03c502`), not yet on `ultimate-dream/main` `f8c61c3c` |
| `godot/GUO/src/Game/Data/ChairTable.cs` | PR #214’s port-deviation comment on UOHD seat facing (`aa03c502`), not yet on `ultimate-dream/main` `f8c61c3c` |
| `godot/GUO/src/Game/Data/Mounts.cs` | PR #214’s port-deviation comment on UOHD mount clips (`aa03c502`), not yet on `ultimate-dream/main` `f8c61c3c` |
| `godot/GUO/src/Game/Data/MovementSpeed.cs` | PR #214’s port-deviation comment on shared movement timing (`aa03c502`), not yet on `ultimate-dream/main` `f8c61c3c` |
| `godot/GUO/src/Game/GameObjects/MobileAnimation.cs` | PR #214’s port-deviation comment on UOHD stride animation (`aa03c502`), not yet on `ultimate-dream/main` `f8c61c3c` |
| `godot/GUO/src/Game/GameObjects/PlayerMobile.cs` | PR #214’s port-deviation comment on negotiated UOHD movement (`aa03c502`), not yet on `ultimate-dream/main` `f8c61c3c` |
| `godot/GUO/src/Game/Occlusion/RoofCutaway.cs` | Asks `BimStructureStore.ShouldCutObject` for authoritative 3D BIM cutaway before classic roof heuristics (`Dss/Bim/BimRenderPlanner`, #127 cycle 13) |
| `godot/GUO/src/Game/Occlusion/RoomPeeling.cs` | Asks `BimStructureStore.ShouldCutObject` for authoritative 3D BIM room cutaway before classic heuristics (`Dss/Bim/BimRenderPlanner`, #127 cycle 13) |
| `godot/GUO/src/Game/Scenes/GameScene.cs` | Initializes and renders the BIM-lite pass via `GameScene.BimStructures.cs` (`Dss/Bim/BimRenderPlanner`, #127 cycle 13); one line that darkens what the player does not see over the drawn world (`Dss/Sight/FieldOfView`, dss RFC-0066) |
| `godot/GUO/src/Game/Scenes/GameSceneDrawingSorting.cs` | One line that draws who goes out of sight as faint as it has become (`Dss/Sight/SightFades`, dss RFC-0066) |
| `tools/privacy_scan/allow.txt` | The address in the copyright notice of a font of ours, which its license asks to keep |
| `.github/workflows/ci.yml` | Runs pooled pytest and engine-free C# tests on Linux in parallel with the Windows build, folds `Debug -warnaserror:NU1605` into `build`, gates `server-adapters` on `tools/server_adapters/**`, skips heavy jobs on docs-only changes and redundant `push: main` runs (warming Windows caches when project files or the ClassicUO pin change), checks web export tool presence in `guard`, and shares one NuGet cache key per OS (#195, #198) |
| `.github/workflows/build.yml` | Adds PR concurrency cancellation, drops `push` triggers, moves `android-arm64` publish to Ubuntu, folds `desktop` into `ci.yml` and `web` into `guard`, drops the duplicate `ExportRelease` build, and shares the per-OS NuGet cache key (#195, #198) |
