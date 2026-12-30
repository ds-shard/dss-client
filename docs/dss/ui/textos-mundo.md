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

## Letters and sizes

`Dss/Text/WorldText` gives speech, name plates, damage and the lines of the chat a font slot each, past
those of the client data, so each has its own letters and its own size (`Dss/Text/TextSize`):

| Text | Letters | Capitals, in pixels of the art |
| :--- | :--- | :--- |
| Speech, and the names a click shows | `GameFont.Speech` | 9.3, 10.6 or 13.3, as the player asks |
| Name plates | `GameFont.Speech` | 9.3, for the plate is 18 tall |
| Damage | `GameFont.Bold` | 12 |
| Chat | `GameFont.Text` | 9, 10.3 or 12.2, as the player asks |

Every line of these slots is equally tall, with room over the capitals for their accents and under the
line for a cedilla. Runes stay runes, and with `--font=classic` nothing of this applies.
