// SPDX-License-Identifier: AGPL-3.0-or-later
// GUO-owned RFC-0065 BIM-lite render pass: walls, portals, breaches, and smoke/heat overlays.

using System.Collections.Generic;
using GUO.Dss.Bim;
using GUO.Renderer;
using Microsoft.Xna.Framework;

namespace GUO.Game.Scenes;

internal partial class GameScene
{
    private readonly List<BimDrawCommand> _bimDrawCommands = new();
    private readonly List<BimAtmosphereOverlay> _bimAtmosphereOverlays = new();

    private void DrawBimStructures(UltimaBatcher2D batcher)
    {
        BimStructureStore store = BimStructureStore.Shared;
        if (store.Count == 0 || !_world.InGame || _world.Player == null)
        {
            return;
        }

        int px = _world.Player.X;
        int py = _world.Player.Y;
        int pz = _world.Player.Z;
        BimRenderPlanner.BuildFrame(
            store,
            (byte) _world.MapIndex,
            px,
            py,
            pz,
            px - 36,
            py - 36,
            px + 36,
            py + 36,
            _bimDrawCommands,
            _bimAtmosphereOverlays);

        float wallDepth = MAX_LAYER_DEPTH - 4;
        for (int i = 0; i < _bimDrawCommands.Count; i++)
        {
            BimDrawCommand cmd = _bimDrawCommands[i];
            ref readonly var artInfo = ref Client.Game.UO.Arts.GetArt(cmd.Graphic);
            if (artInfo.Texture == null)
            {
                continue;
            }

            int sx = (cmd.TileX - cmd.TileY) * 22 - _offset.X;
            int sy = (cmd.TileX + cmd.TileY) * 22 - (cmd.TileZ << 2) - _offset.Y;
            Vector2 pos = new Vector2(sx - (artInfo.UV.Width >> 1), sy - artInfo.UV.Height + 22);
            Vector3 hue = ShaderHueTranslator.GetHueVector(cmd.Hue);
            batcher.Draw(artInfo.Texture, pos, artInfo.UV, hue, wallDepth);
        }

        if (_bimAtmosphereOverlays.Count > 0)
        {
            var whiteTex = SolidColorTextureCache.GetTexture(Color.White);
            float atmoDepth = MAX_LAYER_DEPTH - 3;
            for (int i = 0; i < _bimAtmosphereOverlays.Count; i++)
            {
                BimAtmosphereOverlay ov = _bimAtmosphereOverlays[i];
                int sx = (ov.TileX - ov.TileY) * 22 - _offset.X;
                int sy = (ov.TileX + ov.TileY) * 22 - (ov.TileZ << 2) - _offset.Y;
                var rect = new Rectangle(sx - 22, sy - 22, 44, 44);

                if (ov.SmokeAlpha > 0)
                {
                    float alpha = (ov.SmokeAlpha / 255f) * 0.55f;
                    Vector3 smokeHue = ShaderHueTranslator.GetHueVector(0x038A, false, alpha);
                    batcher.Draw(whiteTex, rect, smokeHue, atmoDepth);
                }

                if (ov.HeatGlowAlpha > 0)
                {
                    float alpha = (ov.HeatGlowAlpha / 255f) * 0.45f;
                    Vector3 heatHue = ShaderHueTranslator.GetHueVector(0x002B, false, alpha);
                    batcher.Draw(whiteTex, rect, heatHue, atmoDepth);
                }
            }
        }
    }
}
