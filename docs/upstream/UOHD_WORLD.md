# UOHD visual pack sources

## Code and asset provenance

Both ClassicUO revisions cited below are commits by Alex Yankov in the
private [Ultimate Dream fork](https://github.com/ultimate-dream/ClassicUO).
They are not revisions of the public upstream ClassicUO repository. The
Ultimate Dream team used AI coding agents to develop the UOHD extensions
and the GUO port. The existing ClassicUO code retains its original notices.

The shared implementation comes from
[UltimateProtocol](https://github.com/ultimate-dream/UltimateProtocol)
under the [BSD 2-Clause license](LICENSE-UltimateProtocol-BSD-2).
It was developed independently of ModernUO and ServUO. Both servers consume
the shared implementation. No code from either server was used as its source.

[UltimateAssets](https://github.com/ultimate-dream/UltimateAssets) contains
the pipeline and source models. The team used generative AI for the original
building, prop, character and clothing models and textures. GUO may ship
or offer the team's original assets for download under BSD-2-Clause, subject
to the notices and third-party exclusions in that repository. The bake uses
original UO art and data. The grant does not authorize redistribution of
UO material embedded in a recipe or baked pack. Build locally from the
player's own UO installation unless separate distribution rights are in place.

## World and mobile rendering

The workspace ClassicUO checkout at 8240469817d4cd84e643ddfb52e4704ee4b1aec8
supplied the BSD-2-Clause sources under
`src/ClassicUO.Client/Game/WorldModels/`. The [ClassicUO licence](LICENSE-ClassicUO-BSD-2)
applies. The UOHD world pass in `godot/GUO/src/Render/Uohd/` uses the following files.

- `WorldModelPack.cs` uses a local namespace and internal visibility. It skips
  reserved vertex bytes by seeking in the validated stream.
- `PropCategories.cs` retains the category and digest validation.
- `WorldModel.cs`, `WorldModelDebugCamera.cs` and `WorldModelTerrainSurface.cs`
  supply the conventions for rotation, scale, camera projection and terrain.

The shared pack validators in Game/WorldModels/Shared remain managed by
UltimateProtocol. The client copies of `Game/GameObjects/HangingArt.cs` and
`Game/WorldModels/ArtPlacement.cs` come from `UltimateProtocol/shared/worldmodels/art`.
They share ClassicUO's hanging art classifier and the floor and tabletop
rules from `WorldModelPerspectiveGeometry.cs`. The face and support tests in
`WorldView.Geometry.cs` follow `WorldModelDebugCamera.cs`.
No game data or baked pack is included.

The player controls use the same ClassicUO revision. The sources under
`src/ClassicUO.Client/Game/UI/Gumps/` are `CameraPadGump.cs`, `CameraDial.cs`,
the key drawing and art loader from `WorldCameraGump.cs`, `EmoteGump.cs`,
`ShipHelmGump.cs` and `TopBarGump.cs`. The standard helm interception is
adapted from `Network/PacketHandlers.cs`. The Godot project embeds the two
camera PNGs and two ship PNGs from the sibling client's Resources directory
when present. Without them, the controls use native gump art.

The same revision supplies the glTF loader, CPU mesh and animation routines,
outfit validation, equipment motion, body paint, mount seats, jump clips and
coverage contracts in `src/ClassicUO.Client/Game/Skeletal3D/`. The port under
`Render/Uohd/Skeletal/` uses SharpGLTF.Core 1.0.7, Godot image decoding and
Godot world geometry. `EquipmentCoverage.cs` adapts the idle skin and mask
calculations from `PoseBuilder.cs`. The draw integration follows
`SkeletalImpostorRenderer.cs`, the horse mapping in `Game/Data/Mounts.cs`
and the timing in `Game/GameObjects/Mobile.Dance.cs` and `Mobile.Jump.cs`.
Jump packets, motion sampling and clip IDs use UltimateProtocol's
`shared/physics/CharacterJump.cs` and its physics dependencies through
the workspace shared-source sync.
The port reads installed GLBs and sidecars at runtime. No models are bundled.

The same checkout supplies the seat and fabric solvers in `Game/Skeletal3D`,
including ChairPose, LimbPose, the seated and mounted cloth routines,
FlowingGarmentFit, ClothLayerFit, CloakBillow and CloakMotion. Pilot contacts
follow PoseBuilder and ShipLayout. Travel timing follows Mobile.Dance and
PlayerMobile. Terrain sampling follows WorldModelSlopeAtlas and the debug
camera's LandAtlas. Source clearance and the glass and flame colour key
come from WorldLighting3D and the renderer's IsometricWorld.fx.

Mobile projection and lighting follow ImpostorView, CpuSkinnedMesh,
WorldModelMobileSprites and MobileMesh.fx. The fold normals use the
closed-shell test and 60-degree cloak crease from PoseBuilder. GarmentCoverage,
GarmentOverlap, PosedInsetSurface, TrouserCuffs and MountedFootwearFit
come from the sibling client's Skeletal3D directory. WorldModelRenderer
and IsometricWorld.fx supply the atlas selection, hue and cutout rules.

WorldView.MobilePixels adapts the sample kernels from PoseBuilder, the
canvas sizes from ImpostorCanvas and the layer depth and coverage passes
from MobileMeshRenderer and MobileMesh.fx. The Godot port resolves samples
in managed code and applies the coverage curve in world.gdshader.
WorldModels.SeatTop follows FurnitureSittingBounds.BroadTop.

## Sitting and lying down

ClassicUO revision `97f3978c3ff5998ca963efa7edc73714f781d9cd` supplied
the BSD-2-Clause bed and chair behavior. The adaptations use
`Mobile.BedPose.cs`, `Mobile.SeatSnap.cs`, `FurnitureSittingBounds.cs`,
`WorldModelBedPlacement.cs` and `WorldModelFurnitureJoins.cs` for placement.
The skeletal renderer uses the same revision's `RestPoseMath.cs`,
`LyingDownPoses.cs`, `ChairPose.cs`, `ChairClothDrape.cs`, `SeatedLegFit.cs`
and the leg coverage test from `RidingSkirt.cs`.
`Game/BedPose/BedDefinition.cs` and `Game/BedPose/BedWire.cs` are verbatim
copies from `UltimateProtocol/shared/bedpose/`. The pose data comes from
the installed model pack.

## Flight and extended 3D views

The flight port follows the workspace ClassicUO client at
`8dee7c2d18df710f2c60cc11b2d2ff3d7167b076` plus its local December 26
flight and rendering changes. The [ClassicUO licence](LICENSE-ClassicUO-BSD-2)
covers the ported C# and shader sources. The flight controls, pilot panel,
attitude indicator and chase camera come from Game/Scenes, Game/UI/Gumps
and Game/WorldModels. The creature motion, ground contacts, wing geometry,
gift and coal meshes, and body simulation follow Game/Skeletal3D, Game/Geometry
and Game/Physics. The Godot sky implements the cloud layers in PerspectiveSky.fx.
`godot/art/uohd` contains the matching UOHD pilot control chart and cloud
height field from Resources/Ships and ClassicUO.Renderer/textures.
Both are project artwork. Players supply their own UO installation and model packs.

Keep FlightWire.cs and BodyWire.cs identical to UltimateProtocol/shared/physics
and FixtureWire.cs identical to UltimateProtocol/shared/movement. The client
accepts flight snapshots only after the server enables the flight policy.

## Derived geometry and topology data policy

Per owner decision (`ds-shard/dss-client#115`):

- Original Electronic Arts client files (`*.mul`, `*.uop`, `*.idx`, `*.def`)
  and baked asset packs remain strictly forbidden in git. Players supply
  their own UO installation.
- Derived geometric and topological metadata that does not bundle original
  EA art, audio, or binary client assets may remain committed in git solely
  in these scoped directories (enforced by `scripts/check.sh guards`):
  - `godot/GUO/src/Game/Shapes/shapes.jsonl` and `shapes.overrides.jsonl`
    (wall/tile shape classifications used by the shape solver)
  - `godot/GUO/src/Game/Enclosures/data/{0..5}/topology.uoma`
    (derived enclosure topology archives for facets 0–5)
- Code provenance and license attribution for UltimateProtocol are listed in
  `NOTICE` and `docs/upstream/LICENSE-UltimateProtocol-BSD-2`. Any update to
  these derived files must be regenerated from a player-owned UO install
  using the repository's shape/enclosure tools rather than hand-patching
  original client bytes.
