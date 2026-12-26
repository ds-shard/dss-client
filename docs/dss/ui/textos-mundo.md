# World text and body scale

In the world, a mobile carries four kinds of overhead text and indicators:

- **Overhead speech** spoken by the mobile (`Mobile.cs`).
- **Overhead damage** numbers floating up from hits (`EntityTextContainer.cs`).
- **Name plates** shown while holding `Ctrl+Shift` or toggling them on (`NameOverheadGump.cs`), including their embedded health bar.
- **Health indicators** when mobile health display is enabled (`HealthLinesManager.cs`): the percentage above the head, the health bar under the feet, and target brackets.

When the shard negotiates the `body_scale` capability (RFC-0041) and sends a scale other than 100% (`0xBF 0x4E55`), the mobile's body scales around its feet. Every overhead indicator scales its height above the feet by the same percentage through the helpers in `godot/GUO/src/Dss/Body/BodyScale.cs` and `Mobile.BodyScale.cs`:

- At **50%**, speech, name plates, health percentages, and damage sit cleanly above the smaller head instead of floating high above it.
- At **250%**, they rise above the larger head instead of covering the chest.
- The classic health bar under the feet stays anchored under the feet, which do not move.
- At **100%**, or on a server that did not accept `body_scale`, nothing moves.
