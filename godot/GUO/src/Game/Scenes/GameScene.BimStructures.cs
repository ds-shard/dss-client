// SPDX-License-Identifier: AGPL-3.0-or-later
// GUO-owned RFC-0065 BIM-lite render pass: walls, portals, breaches, and smoke/heat overlays.

using System.Collections.Generic;
using GUO.Dss.Bim;
using GUO.Dss.Map;

namespace GUO.Game.Scenes;

internal partial class GameScene
{
    private readonly List<BimDrawCommand> _bimDrawCommands = new();
    private readonly List<BimAtmosphereOverlay> _bimAtmosphereOverlays = new();
    private readonly List<BimPiece> _bimPieces = new();
    private int _bimCutRevision;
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

    /// <summary>
    /// Before the walk: when the player goes to another storey of a server building, what the last
    /// frames kept of the walk no longer holds, as when the roofs over them change.
    /// </summary>
    private void SyncBimCut()
    {
        int revision = BimStructureStore.Shared.CutRevision(
            (byte) _world.MapIndex, _world.Player.X, _world.Player.Y, _world.Player.Z);
        if (revision != _bimCutRevision)
        {
            _bimCutRevision = revision;
            _world.RoofPeeling.CutElsewhere();
        }
    }

    /// <summary>
    /// After the walk: the walls, portals and stairs of the server's buildings and the smoke and heat in
    /// them join the world's own list, which draws each at its depth among everything else.
    /// </summary>
    private void QueueBimStructures()
    {
        BimStructureStore store = BimStructureStore.Shared;
        if (store.Count == 0)
        {
            return;
        }

        store.ClearStaleAir(Time.Ticks);
        int px = _world.Player.X;
        int py = _world.Player.Y;
        BimRenderPlanner.BuildFrame(
            store,
            (byte) _world.MapIndex,
            px,
            py,
            _world.Player.Z,
            px - 36,
            py - 36,
            px + 36,
            py + 36,
            _bimDrawCommands,
            _bimAtmosphereOverlays,
            Time.Ticks);

        int used = 0;
        foreach (BimAtmosphereOverlay air in _bimAtmosphereOverlays)
        {
            if (air.HeatGlowAlpha > 0)
            {
                BimPiece heat = NextBimPiece(ref used);
                heat.BecomeHeat(air);
                QueueBimPiece(heat, isTransparent: true);
            }
        }
        foreach (BimDrawCommand cmd in _bimDrawCommands)
        {
            BimPiece piece = NextBimPiece(ref used);
            if (piece.Become(cmd))
            {
                QueueBimPiece(piece, isTransparent: false);
            }
        }
        foreach (BimAtmosphereOverlay air in _bimAtmosphereOverlays)
        {
            if (air.SmokeAlpha > 0)
            {
                BimPiece smoke = NextBimPiece(ref used);
                smoke.BecomeSmoke(air);
                QueueBimPiece(smoke, isTransparent: true);
            }
        }
    }

    // The pieces are kept from frame to frame, and each stands somewhere else in the next one.
    private BimPiece NextBimPiece(ref int used)
    {
        if (used == _bimPieces.Count)
        {
            _bimPieces.Add(new BimPiece(_world));
        }
        return _bimPieces[used++];
    }

    private void QueueBimPiece(BimPiece piece, bool isTransparent)
    {
        piece.UpdateRealScreenPosition(_offset.X, _offset.Y);
        _renderLists.Add(piece, isTransparent);
    }
}
