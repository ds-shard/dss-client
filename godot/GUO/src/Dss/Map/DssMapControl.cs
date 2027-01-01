// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using Godot;
using GUO.Dss.Bim;
using GUO.Dss.LiveMap;
using GUO.Dss.Ui;
using GUO.Game;

namespace GUO.Dss.Map
{
    /// <summary>
    /// Native Godot 4 <see cref="Control"/> rendering the dss corner radar minimap and
    /// M-key fullscreen pan/zoom map with live <see cref="BimStructureStore"/> floor,
    /// wall, portal, stair, and smoke/heat overlays, over the same land as the map page shows.
    /// </summary>
    internal partial class DssMapControl : Control
    {
        private const float MinimapSize = 224f;
        private const float MinimapMargin = 14f;
        private const float HeaderHeight = 22f;

        /// <summary>Milliseconds between two looks at whether the land changed.</summary>
        private const ulong LandEvery = 250;

        private readonly DssMapOverlayFrame _overlay = new();
        private readonly MapSurface _land = new();
        private ulong _landAt;
        private BimStructureStore _store = BimStructureStore.Shared;
        private bool _dragging;
        private int _lastStoreRevision = -1;
        private int _lastPlayerX = int.MinValue;
        private int _lastPlayerY = int.MinValue;
        private int _lastPlayerZ = int.MinValue;
        private byte _lastDir = byte.MaxValue;
        private Vector2 _lastViewportSize;

        public DssMapModel Model { get; } = new();

        /// <summary>Optional callback returning true when a chat/text input owns keyboard focus.</summary>
        public Func<bool> ShouldSuppressHotkeys { get; set; }

        public override void _Ready()
        {
            Name = "DssMapControl";
            MouseFilter = MouseFilterEnum.Stop;
            ClipContents = true;
            TextureFilter = TextureFilterEnum.Nearest;
            SetProcessUnhandledInput(true);
            UpdateLayoutForMode();
        }

        public void SyncFromGame(World world, byte facet, int playerX, int playerY, int playerZ, byte direction, BimStructureStore store)
        {
            _store = store ?? BimStructureStore.Shared;
            Vector2 vpSize = GetViewportRect().Size;
            bool layoutDirty = vpSize != _lastViewportSize;
            bool stateDirty =
                playerX != _lastPlayerX
                || playerY != _lastPlayerY
                || playerZ != _lastPlayerZ
                || direction != _lastDir
                || _store.Revision != _lastStoreRevision;

            if (layoutDirty)
            {
                _lastViewportSize = vpSize;
                UpdateLayoutForMode();
            }

            if (stateDirty || layoutDirty)
            {
                _lastPlayerX = playerX;
                _lastPlayerY = playerY;
                _lastPlayerZ = playerZ;
                _lastDir = direction;
                _lastStoreRevision = _store.Revision;
                Model.UpdatePlayer(facet, playerX, playerY, playerZ, direction, _store);
                QueueRedraw();
            }

            ulong now = Godot.Time.GetTicksMsec();
            if (now - _landAt >= LandEvery)
            {
                _landAt = now;
                float reach = Size.Length() * 0.5f / Model.PixelsPerTile + 1f;
                if (_land.Look(world, facet, Model.CenterX, Model.CenterY, reach))
                {
                    QueueRedraw();
                }
            }
        }

        public void ToggleFullscreen()
        {
            Model.ToggleFullscreen();
            _dragging = false;
            UpdateLayoutForMode();
            QueueRedraw();
        }

        private void UpdateLayoutForMode()
        {
            Vector2 vp = GetViewportRect().Size;
            if (vp.X <= 0f || vp.Y <= 0f)
            {
                return;
            }

            if (Model.Mode == DssMapMode.Minimap)
            {
                Position = new Vector2(Math.Max(0f, vp.X - MinimapSize - MinimapMargin), MinimapMargin);
                Size = new Vector2(MinimapSize, MinimapSize);
            }
            else
            {
                float w = vp.X * 0.86f;
                float h = vp.Y * 0.86f;
                Position = new Vector2((vp.X - w) * 0.5f, (vp.Y - h) * 0.5f);
                Size = new Vector2(w, h);
            }
        }

        public override void _UnhandledInput(InputEvent @event)
        {
            if (@event is InputEventKey key && key.Pressed && !key.Echo && !key.CtrlPressed && !key.AltPressed && !key.MetaPressed)
            {
                if (IsTyping())
                {
                    return;
                }

                if (key.Keycode == Key.M)
                {
                    ToggleFullscreen();
                    GetViewport()?.SetInputAsHandled();
                    return;
                }

                if (Model.Mode == DssMapMode.Fullscreen)
                {
                    switch (key.Keycode)
                    {
                        case Key.Escape:
                            ToggleFullscreen();
                            GetViewport()?.SetInputAsHandled();
                            return;
                        case Key.Bracketleft:
                            Model.StepFloor(-1);
                            QueueRedraw();
                            GetViewport()?.SetInputAsHandled();
                            return;
                        case Key.Bracketright:
                            Model.StepFloor(1);
                            QueueRedraw();
                            GetViewport()?.SetInputAsHandled();
                            return;
                        case Key.R:
                            Model.RotateClockwise();
                            QueueRedraw();
                            GetViewport()?.SetInputAsHandled();
                            return;
                        case Key.C:
                            Model.RecenterOnPlayer();
                            Model.ResetFloorFollow();
                            QueueRedraw();
                            GetViewport()?.SetInputAsHandled();
                            return;
                        case Key.Equal:
                        case Key.KpAdd:
                            Model.ZoomIn();
                            QueueRedraw();
                            GetViewport()?.SetInputAsHandled();
                            return;
                        case Key.Minus:
                        case Key.KpSubtract:
                            Model.ZoomOut();
                            QueueRedraw();
                            GetViewport()?.SetInputAsHandled();
                            return;
                    }
                }
            }
        }

        public override void _GuiInput(InputEvent @event)
        {
            if (@event is InputEventMouseButton mb)
            {
                if (mb.ButtonIndex == MouseButton.WheelUp && mb.Pressed)
                {
                    Model.ZoomIn();
                    QueueRedraw();
                    AcceptEvent();
                    return;
                }
                if (mb.ButtonIndex == MouseButton.WheelDown && mb.Pressed)
                {
                    Model.ZoomOut();
                    QueueRedraw();
                    AcceptEvent();
                    return;
                }

                if (mb.ButtonIndex == MouseButton.Left)
                {
                    if (Model.Mode == DssMapMode.Minimap && mb.Pressed && mb.DoubleClick)
                    {
                        ToggleFullscreen();
                        AcceptEvent();
                        return;
                    }
                    if (Model.Mode == DssMapMode.Fullscreen)
                    {
                        _dragging = mb.Pressed;
                        AcceptEvent();
                        return;
                    }
                }

                if (mb.ButtonIndex == MouseButton.Right && mb.Pressed)
                {
                    if (Model.Mode == DssMapMode.Minimap)
                    {
                        Model.RotateClockwise();
                    }
                    else
                    {
                        Model.ScreenToWorld(mb.Position.X, mb.Position.Y, Size.X, Size.Y, out float wx, out float wy);
                        int tx = (int) MathF.Round(wx);
                        int ty = (int) MathF.Round(wy);
                        if (!Model.RemoveNearestPin(tx, ty, maxRadiusTiles: 4))
                        {
                            Model.AddPin(new DssMapPin(tx, ty, Model.ActiveFloor, $"Pin ({tx},{ty})", DssMapPinKind.Waypoint));
                        }
                    }
                    QueueRedraw();
                    AcceptEvent();
                    return;
                }
            }
            else if (@event is InputEventMouseMotion mm && _dragging && Model.Mode == DssMapMode.Fullscreen)
            {
                Model.PanByPixels(mm.Relative.X, mm.Relative.Y);
                QueueRedraw();
                AcceptEvent();
            }
        }

        public override void _Draw()
        {
            float w = Size.X;
            float h = Size.Y;
            if (w <= 4f || h <= 4f)
            {
                return;
            }

            // 1. Dark stone backdrop & border.
            DrawRect(new Rect2(0f, 0f, w, h), new Color(0.08f, 0.09f, 0.11f, Model.Mode == DssMapMode.Fullscreen ? 0.94f : 0.86f));
            if (!DrawLand(w, h))
            {
                DrawExploredGrid(w, h);
            }

            // 2. Live BIM floor footprints, atmosphere, walls, portals, stairs, and pins.
            Model.BuildOverlay(_store, Model.Facet, w, h, _overlay);
            DrawBimCells(w, h);
            DrawBimWalls(w, h);
            DrawBimPortals(w, h);
            DrawBimStairs(w, h);
            DrawPins(w, h);

            // 3. Player directional arrow.
            DrawPlayerArrow(w, h);

            // 4. Header bar & border frame.
            DrawRect(new Rect2(0f, 0f, w, HeaderHeight), new Color(0.04f, 0.05f, 0.07f, 0.92f));
            Font font = ThemeDB.FallbackFont;
            if (font != null)
            {
                int deg = Model.RotationSteps * 90;
                string header = $"({Model.PlayerX}, {Model.PlayerY})  F{Model.ActiveFloor}  {deg}°  {Model.Zoom:0.0}x";
                DrawString(font, new Vector2(8f, 15f), header, HorizontalAlignment.Left, w - 16f, 12, new Color(0.88f, 0.86f, 0.78f));

                if (Model.Mode == DssMapMode.Fullscreen)
                {
                    DrawRect(new Rect2(0f, h - 22f, w, 22f), new Color(0.04f, 0.05f, 0.07f, 0.92f));
                    const string hint = "M/Esc: Close   Drag: Pan   Wheel/+/-: Zoom   [/]: Floor   R: Rotate 90°   C: Center   Right-Click: Pin";
                    DrawString(font, new Vector2(10f, h - 7f), hint, HorizontalAlignment.Left, w - 20f, 11, new Color(0.68f, 0.72f, 0.76f));
                }
            }

            DrawRect(new Rect2(0.5f, 0.5f, w - 1f, h - 1f), new Color(0.42f, 0.38f, 0.30f, 0.95f), filled: false, width: 1.5f);
        }

        /// <summary>The land as the map page shows it. False while there is none to show.</summary>
        private bool DrawLand(float w, float h)
        {
            if (_land.Map != Model.Facet || !ExploredLand.Here.Any(_land.Map))
            {
                return false;
            }
            Vector2 Seen(float x, float y)
            {
                Model.WorldToScreen(x, y, w, h, out float sx, out float sy);
                return new Vector2(sx, sy);
            }
            Vector2 from = Seen(0f, 0f);
            DrawSetTransformMatrix(new Transform2D(Seen(1f, 0f) - from, Seen(0f, 1f) - from, from));
            var sight = new Rect2(Vector2.Zero, Size);
            bool any = false;
            foreach ((Vector2 at, Texture2D piece) in _land.Pieces)
            {
                Vector2 end = at + piece.GetSize();
                if (sight.Intersects(new Rect2(Seen(at.X, at.Y), Vector2.Zero).Expand(Seen(end.X, end.Y))))
                {
                    DrawTexture(piece, at);
                    any = true;
                }
            }
            DrawSetTransform(Vector2.Zero);
            return any;
        }

        private void DrawExploredGrid(float w, float h)
        {
            if (!Model.ShowFogOfWar)
            {
                return;
            }
            float halfSpan = Math.Max(w, h) / (2.0f * Model.PixelsPerTile) + 8f;
            int minCx = ((int) MathF.Floor(Model.CenterX - halfSpan)) >> DssMapModel.FogChunkShift;
            int maxCx = ((int) MathF.Ceiling(Model.CenterX + halfSpan)) >> DssMapModel.FogChunkShift;
            int minCy = ((int) MathF.Floor(Model.CenterY - halfSpan)) >> DssMapModel.FogChunkShift;
            int maxCy = ((int) MathF.Ceiling(Model.CenterY + halfSpan)) >> DssMapModel.FogChunkShift;
            Color exploredTint = new Color(0.16f, 0.19f, 0.22f, 0.72f);

            for (int cy = minCy; cy <= maxCy; cy++)
            {
                for (int cx = minCx; cx <= maxCx; cx++)
                {
                    int tx = cx << DssMapModel.FogChunkShift;
                    int ty = cy << DssMapModel.FogChunkShift;
                    if (!Model.IsExplored(Model.Facet, tx, ty))
                    {
                        continue;
                    }
                    DrawWorldQuad(tx, ty, tx + 8, ty + 8, w, h, exploredTint);
                }
            }
        }

        private void DrawBimCells(float w, float h)
        {
            for (int i = 0; i < _overlay.Cells.Count; i++)
            {
                DssMapCellOverlay cell = _overlay.Cells[i];
                Color fill = cell.Enclosure == BimEnclosure.Indoor
                    ? new Color(0.24f, 0.23f, 0.20f, 0.92f)
                    : new Color(0.20f, 0.24f, 0.21f, 0.70f);
                DrawWorldQuad(cell.MinTileX, cell.MinTileY, cell.MaxTileX, cell.MaxTileY, w, h, fill);

                if (cell.SmokeAlpha > 0)
                {
                    float a = (cell.SmokeAlpha / 255f) * 0.60f;
                    DrawWorldQuad(cell.MinTileX, cell.MinTileY, cell.MaxTileX, cell.MaxTileY, w, h, new Color(0.55f, 0.58f, 0.62f, a));
                }
                if (cell.HeatGlowAlpha > 0)
                {
                    float a = (cell.HeatGlowAlpha / 255f) * 0.55f;
                    DrawWorldQuad(cell.MinTileX, cell.MinTileY, cell.MaxTileX, cell.MaxTileY, w, h, new Color(0.95f, 0.34f, 0.10f, a));
                }
            }
        }

        private void DrawBimWalls(float w, float h)
        {
            Color intact = new Color(0.84f, 0.80f, 0.72f, 0.96f);
            Color damaged = new Color(0.95f, 0.58f, 0.20f, 0.96f);
            float lineW = Math.Clamp(Model.Zoom * 1.4f, 1.5f, 4.0f);
            for (int i = 0; i < _overlay.Walls.Count; i++)
            {
                DssMapWallOverlay wall = _overlay.Walls[i];
                Model.WorldToScreen(wall.X0, wall.Y0, w, h, out float x0, out float y0);
                Model.WorldToScreen(wall.X1, wall.Y1, w, h, out float x1, out float y1);
                DrawLine(new Vector2(x0, y0), new Vector2(x1, y1), wall.IsDamaged ? damaged : intact, lineW, antialiased: true);
            }
        }

        private void DrawBimPortals(float w, float h)
        {
            float radius = Math.Clamp(Model.Zoom * 2.2f, 2.5f, 6.0f);
            for (int i = 0; i < _overlay.Portals.Count; i++)
            {
                DssMapPortalOverlay portal = _overlay.Portals[i];
                Model.WorldToScreen(portal.TileX, portal.TileY, w, h, out float sx, out float sy);
                Color color = portal.Kind == BimPortalKind.Breach
                    ? new Color(0.92f, 0.22f, 0.22f)
                    : portal.State switch
                    {
                        BimPortalState.Open => new Color(0.32f, 0.85f, 0.45f),
                        BimPortalState.Locked => new Color(0.95f, 0.80f, 0.24f),
                        BimPortalState.Barricaded => new Color(0.85f, 0.36f, 0.18f),
                        _ => new Color(0.66f, 0.48f, 0.30f)
                    };
                DrawCircle(new Vector2(sx, sy), radius, color);
            }
        }

        private void DrawBimStairs(float w, float h)
        {
            float r = Math.Clamp(Model.Zoom * 2.6f, 3.0f, 7.0f);
            for (int i = 0; i < _overlay.Stairs.Count; i++)
            {
                DssMapStairOverlay stair = _overlay.Stairs[i];
                Model.WorldToScreen(stair.TileX, stair.TileY, w, h, out float sx, out float sy);
                Vector2[] tri = stair.Ascending
                    ? new[] { new Vector2(sx, sy - r), new Vector2(sx + r, sy + r), new Vector2(sx - r, sy + r) }
                    : new[] { new Vector2(sx, sy + r), new Vector2(sx + r, sy - r), new Vector2(sx - r, sy - r) };
                Color color = stair.Ascending ? new Color(0.35f, 0.88f, 0.96f) : new Color(0.24f, 0.64f, 0.78f);
                DrawColoredPolygon(tri, color);
            }
        }

        private void DrawPins(float w, float h)
        {
            Font font = ThemeDB.FallbackFont;
            for (int i = 0; i < _overlay.Pins.Count; i++)
            {
                DssMapPin pin = _overlay.Pins[i];
                Model.WorldToScreen(pin.TileX, pin.TileY, w, h, out float sx, out float sy);
                Color color = pin.Kind switch
                {
                    DssMapPinKind.BluePortal => new Color(0.28f, 0.62f, 1.0f),
                    DssMapPinKind.RedPortal => new Color(0.96f, 0.24f, 0.24f),
                    DssMapPinKind.Party => new Color(0.38f, 0.94f, 0.48f),
                    DssMapPinKind.District => new Color(0.92f, 0.84f, 0.56f),
                    _ => new Color(0.98f, 0.82f, 0.28f)
                };
                DrawCircle(new Vector2(sx, sy), 4.0f, color);
                if (font != null && Model.Mode == DssMapMode.Fullscreen && !string.IsNullOrEmpty(pin.Label))
                {
                    DrawString(font, new Vector2(sx + 6f, sy + 4f), pin.Label, HorizontalAlignment.Left, -1f, 11, color);
                }
            }
        }

        private void DrawPlayerArrow(float w, float h)
        {
            Model.WorldToScreen(Model.PlayerX, Model.PlayerY, w, h, out float sx, out float sy);
            // UO Direction 0=North(up), 2=East(right), 4=South(down), 6=West(left), adjusted by map rotation.
            float angleRad = ((Model.PlayerDirection * 45f) + (Model.RotationSteps * 90f) - 90f) * (MathF.PI / 180f);
            Vector2 fwd = new Vector2(MathF.Cos(angleRad), MathF.Sin(angleRad));
            Vector2 right = new Vector2(-fwd.Y, fwd.X);
            Vector2 center = new Vector2(sx, sy);
            Vector2[] arrow =
            {
                center + fwd * 7.5f,
                center - fwd * 4.5f + right * 4.5f,
                center - fwd * 2.0f,
                center - fwd * 4.5f - right * 4.5f
            };
            DrawColoredPolygon(arrow, new Color(1.0f, 0.96f, 0.82f));
        }

        private void DrawWorldQuad(float x0, float y0, float x1, float y1, float w, float h, Color color)
        {
            Model.WorldToScreen(x0, y0, w, h, out float sx0, out float sy0);
            Model.WorldToScreen(x1, y0, w, h, out float sx1, out float sy1);
            Model.WorldToScreen(x1, y1, w, h, out float sx2, out float sy2);
            Model.WorldToScreen(x0, y1, w, h, out float sx3, out float sy3);
            DrawColoredPolygon(
                new[] { new Vector2(sx0, sy0), new Vector2(sx1, sy1), new Vector2(sx2, sy2), new Vector2(sx3, sy3) },
                color);
        }

        private bool IsTyping()
        {
            if (ShouldSuppressHotkeys != null && ShouldSuppressHotkeys())
            {
                return true;
            }
            Control focus = GetViewport()?.GuiGetFocusOwner();
            return focus is LineEdit or TextEdit;
        }
    }
}
