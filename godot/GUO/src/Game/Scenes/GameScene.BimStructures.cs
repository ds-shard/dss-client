// SPDX-License-Identifier: AGPL-3.0-or-later
// GUO-owned RFC-0065 BIM-lite render pass: walls, portals, breaches, and smoke/heat overlays.

using System.Collections.Generic;
using GUO.Dss.Bim;
using GUO.Dss.Map;
using GUO.Compat;
using GUO.Renderer;

namespace GUO.Game.Scenes;

internal partial class GameScene
{
    private readonly List<BimDrawCommand> _bimDrawCommands = new();
    private readonly List<BimAtmosphereOverlay> _bimAtmosphereOverlays = new();
    private Godot.CanvasLayer _dssMapLayer;
    private DssMapControl _dssMapControl;

    private void EnsureDssMapMounted()
    {
        if (_dssMapControl != null && Godot.GodotObject.IsInstanceValid(_dssMapControl))
        {
            return;
        }
        if (Godot.Engine.GetMainLoop() is not Godot.SceneTree tree || tree.Root == null)
        {
            return;
        }
        _dssMapLayer = new Godot.CanvasLayer
        {
            Name = "DssMapLayer",
            Layer = 20
        };
        _dssMapControl = new DssMapControl();
        _dssMapLayer.AddChild(_dssMapControl);
        tree.Root.AddChild(_dssMapLayer);
    }

    private void UpdateDssMapOverlay()
    {
        if (!_world.InGame || _world.Player == null)
        {
            return;
        }
        EnsureDssMapMounted();
        if (_dssMapControl != null && Godot.GodotObject.IsInstanceValid(_dssMapControl))
        {
            _dssMapControl.SyncFromGame(
                _world,
                (byte) _world.MapIndex,
                _world.Player.X,
                _world.Player.Y,
                _world.Player.Z,
                (byte) ((byte) _world.Player.Direction & 0x07),
                BimStructureStore.Shared);
        }
    }

    private void ToggleDssMap()
    {
        EnsureDssMapMounted();
        if (_dssMapControl != null && Godot.GodotObject.IsInstanceValid(_dssMapControl))
        {
            _dssMapControl.ToggleFullscreen();
        }
    }

    private void DisposeDssMap()
    {
        if (_dssMapLayer != null && Godot.GodotObject.IsInstanceValid(_dssMapLayer))
        {
            _dssMapLayer.QueueFree();
        }
        _dssMapLayer = null;
        _dssMapControl = null;
    }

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

        for (int i = 0; i < _bimDrawCommands.Count; i++)
        {
            BimDrawCommand cmd = _bimDrawCommands[i];
            Godot.Texture2D texture = null;
            Rectangle uv = default;
            if (!cmd.IsPortal && !cmd.IsStair
                && BimProjectionTable.TryGetSpriteOverride(cmd.AssemblyId, cmd.Junction, out string assetPath)
                && Godot.ResourceLoader.Exists(assetPath))
            {
                texture = Godot.ResourceLoader.Load<Godot.Texture2D>(assetPath);
                if (texture != null)
                {
                    uv = new Rectangle(0, 0, texture.GetWidth(), texture.GetHeight());
                }
            }

            if (texture == null)
            {
                ref readonly var artInfo = ref Client.Game.UO.Arts.GetArt(cmd.Graphic);
                if (artInfo.Texture == null)
                {
                    continue;
                }
                texture = artInfo.Texture;
                uv = artInfo.UV;
            }

            int sx = (cmd.TileX - cmd.TileY) * 22 - _offset.X;
            int sy = (cmd.TileX + cmd.TileY) * 22 - (cmd.TileZ << 2) - _offset.Y;
            Vector2 pos = new Vector2(sx - (uv.Width >> 1), sy - uv.Height + 22);
            Vector3 hue = ShaderHueTranslator.GetHueVector(cmd.Hue);
            batcher.Draw(texture, pos, uv, hue, cmd.DepthZ);
        }

        if (_bimAtmosphereOverlays.Count > 0)
        {
            var whiteTex = SolidColorTextureCache.GetTexture(Color.White);
            for (int i = 0; i < _bimAtmosphereOverlays.Count; i++)
            {
                BimAtmosphereOverlay ov = _bimAtmosphereOverlays[i];
                int sx = (ov.TileX - ov.TileY) * 22 - _offset.X;
                int sy = (ov.TileX + ov.TileY) * 22 - (ov.TileZ << 2) - _offset.Y;
                var rect = new Rectangle(sx - 22, sy - 22, 44, 44);
                float atmoDepth = BimRenderPlanner.CalculateTileDepthZ(ov.TileX, ov.TileY, ov.TileZ + 12);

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
