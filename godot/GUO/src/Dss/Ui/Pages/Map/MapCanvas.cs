// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using Godot;
using GUO.Dss.Ui.Kit;
using GUO.Input.Touch;

namespace GUO.Dss.Ui
{
    /// <summary>
    /// Draws the world map inside the panel: terrain texture, grid, markers, nearby mobiles, party
    /// companions, player pin, compass and coordinate bar. Answers to drag-panning, mouse wheel zoom,
    /// picking markers/companions, double-click centering and right-click marking.
    /// </summary>
    internal sealed partial class MapCanvas : Control, IReadOut
    {
        private const int LabelSize = 14, HudHeight = 24;
        private const float DragThreshold = 4f, PickRadius = 11f;

        private static readonly Color SeaBg = new("101820"),
            GridLine = new(1f, 1f, 1f, 0.22f),
            PillBg = new("14100b", 0.84f),
            PillBorder = new("8a6a2c", 0.85f),
            HudBg = new("14100b", 0.86f),
            PlayerColor = new("ffffff"),
            PartyColor = new("f2c14e"),
            GuildColor = new("64d86b"),
            OtherFacetColor = new("9e9a92"),
            MobileHostile = new("e05246"),
            MobileInnocent = new("64a6f2"),
            MobileNeutral = new("d4c49c"),
            Outline = new("0c0a08");

        private readonly MapModel _model;
        private readonly Action _changed;
        private readonly Action<int, int> _markAt;

        private Texture2D _texture;
        private bool _loading;
        private bool _dragging;
        private bool _moved;
        private Vector2 _dragStart;
        private Vector2 _lastPointer;
        private Vector2? _hoverPos;
        private MapMarker? _hoveredMarker;

        public MapCanvas(MapModel model, Action changed, Action<int, int> markAt)
        {
            _model = model;
            _changed = changed;
            _markAt = markAt;
            ClipContents = true;
            MouseFilter = MouseFilterEnum.Stop;
            SizeFlagsHorizontal = SizeFlags.ExpandFill;
            SizeFlagsVertical = SizeFlags.ExpandFill;
            CustomMinimumSize = new Vector2(260, 220);
            TextureFilter = TextureFilterEnum.Nearest;
        }

        public string ReadOut => $"{MapModel.FacetName(_model.ViewMap)} · {MapModel.CoordinatesText((int) _model.CenterX, (int) _model.CenterY)} · {MapModel.ZoomText(_model.Zoom)}";

        /// <summary>World tile currently under the pointer, or null when the pointer is outside.</summary>
        public (int X, int Y)? CursorWorld =>
            _hoverPos is Vector2 pos && Size.X > 0 && Size.Y > 0
                ? _model.CanvasToWorld(pos.X, pos.Y, Size.X, Size.Y)
                : null;

        public void Present(Texture2D texture, bool loading)
        {
            _texture = texture;
            _loading = loading;
            QueueRedraw();
        }

        public override void _Notification(int what)
        {
            if (what == NotificationMouseExit)
            {
                _hoverPos = null;
                _hoveredMarker = null;
                QueueRedraw();
            }
        }

        public override void _GuiInput(InputEvent e)
        {
            switch (e)
            {
                case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp }:
                    if (_model.StepZoom(1))
                        _changed();
                    AcceptEvent();
                    break;
                case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelDown }:
                    if (_model.StepZoom(-1))
                        _changed();
                    AcceptEvent();
                    break;
                case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } press:
                    if (press.DoubleClick)
                    {
                        (int wx, int wy) = _model.CanvasToWorld(press.Position.X, press.Position.Y, Size.X, Size.Y);
                        _model.FocusPoint(wx, wy);
                        _changed();
                    }
                    else
                    {
                        _dragging = true;
                        _moved = false;
                        _dragStart = _lastPointer = press.Position;
                    }
                    AcceptEvent();
                    break;
                case InputEventMouseButton { Pressed: false, ButtonIndex: MouseButton.Left } release:
                    if (_dragging)
                    {
                        bool wasClick = !_moved;
                        _dragging = false;
                        if (wasClick)
                            PickAt(release.Position);
                    }
                    AcceptEvent();
                    break;
                case InputEventMouseMotion motion:
                    _hoverPos = motion.Position;
                    if (_dragging)
                    {
                        Vector2 delta = motion.Position - _lastPointer;
                        _lastPointer = motion.Position;
                        if (!_moved && motion.Position.DistanceTo(_dragStart) >= DragThreshold)
                            _moved = true;
                        if (_moved)
                        {
                            _model.PanByCanvasDelta(delta.X, delta.Y);
                            _changed();
                        }
                    }
                    else
                    {
                        UpdateHover(motion.Position);
                    }
                    QueueRedraw();
                    break;
            }
        }

        /// <summary>Opens the add-marker prompt at the tile under the pointer (called by right-click).</summary>
        public bool TryRightClick()
        {
            (int wx, int wy) = CursorWorld ?? ((int) MathF.Round(_model.CenterX), (int) MathF.Round(_model.CenterY));
            _markAt(wx, wy);
            return true;
        }

        private void PickAt(Vector2 at)
        {
            if (_model.ShowParty)
            {
                foreach (MapCompanion companion in _model.Companions)
                {
                    if (!companion.HasPosition || companion.MapId != _model.ViewMap)
                        continue;
                    (float x, float y) = _model.WorldToCanvas(companion.X, companion.Y, Size.X, Size.Y);
                    (float cx, float cy, _) = MapModel.ClampToEdge(x, y, Size.X, Size.Y, 16f);
                    if (cy > Size.Y - HudHeight - 14f)
                        cy = Size.Y - HudHeight - 14f;
                    if (at.DistanceTo(new Vector2(cx, cy)) <= PickRadius)
                    {
                        _model.SelectedCompanion = companion.Serial;
                        _model.SelectedMarker = null;
                        _model.FocusPoint(companion.X, companion.Y);
                        _changed();
                        return;
                    }
                }
            }
            if (_model.ShowMarkers && NearestMarker(at) is MapMarker hit)
            {
                _model.SelectedMarker = hit;
                _model.SelectedCompanion = null;
                _changed();
            }
        }

        private void UpdateHover(Vector2 at)
        {
            MapMarker? hit = _model.ShowMarkers ? NearestMarker(at) : null;
            if (hit != _hoveredMarker)
                _hoveredMarker = hit;
        }

        private MapMarker? NearestMarker(Vector2 at)
        {
            MapMarker? best = null;
            float bestDist = PickRadius;
            foreach (MapMarker marker in _model.VisibleMapMarkers())
            {
                (float mx, float my) = _model.WorldToCanvas(marker.X, marker.Y, Size.X, Size.Y);
                float dist = at.DistanceTo(new Vector2(mx, my));
                if (dist <= bestDist)
                {
                    bestDist = dist;
                    best = marker;
                }
            }
            return best;
        }

        // --- drawing ------------------------------------------------------------------------------------

        public override void _Draw()
        {
            DrawRect(new Rect2(Vector2.Zero, Size), SeaBg);
            if (Size.X <= 4 || Size.Y <= 4)
                return;

            var placedPills = new List<Rect2>();
            DrawTerrain();
            if (_model.ShouldDrawGrid)
                DrawGrid();
            if (_model.ShowMobiles && _model.ViewMap == _model.PlayerMap)
                DrawMobiles();

            // Draw dots/pins first, then reserve high-priority pill areas so labels never overlap.
            var pillQueue = new List<(int Priority, Vector2 Center, string Text, Color Ink, bool Border)>();
            if (_model.ShowMarkers)
                DrawMarkers(pillQueue);
            if (_model.ShowParty)
                DrawCompanions(pillQueue);
            if (_model.ViewMap == _model.PlayerMap)
                DrawPlayer(placedPills);

            // Place highest-priority labels first (selected/hovered, then companions, then personal and pack markers).
            pillQueue.Sort((a, b) => a.Priority.CompareTo(b.Priority));
            var drawn = new List<(Rect2 Rect, Vector2 Center, string Shown, Color Ink, bool Border)>();
            foreach ((int priority, Vector2 center, string text, Color ink, bool border) in pillQueue)
            {
                if (!TryPlacePill(center, text, placedPills, priority <= 1, out Rect2 rect, out string shown))
                    continue;
                placedPills.Add(rect.Grow(2f));
                drawn.Add((rect, center, shown, ink, border));
            }
            // Paint lower-priority pills first so highlighted pills stay cleanly on top.
            for (int i = drawn.Count - 1; i >= 0; i--)
                PaintPill(drawn[i].Rect, drawn[i].Shown, drawn[i].Ink, drawn[i].Border);

            DrawCompass();
            DrawHud();

            if (_loading && _texture == null)
                DrawBanner("Gerando o mapa...");
        }

        private void DrawTerrain()
        {
            if (_texture == null || !GodotObject.IsInstanceValid(_texture))
                return;

            Vector2 texSize = _texture.GetSize();
            float halfW = Size.X * 0.5f;
            float halfH = Size.Y * 0.5f;
            float radius = MathF.Sqrt(halfW * halfW + halfH * halfH) / _model.Zoom + 4f;
            float cx = _model.CenterX + MapSurface.PixelOffset;
            float cy = _model.CenterY + MapSurface.PixelOffset;

            float minX = MathF.Max(0f, MathF.Floor(cx - radius));
            float minY = MathF.Max(0f, MathF.Floor(cy - radius));
            float maxX = MathF.Min(texSize.X, MathF.Ceiling(cx + radius));
            float maxY = MathF.Min(texSize.Y, MathF.Ceiling(cy + radius));
            if (maxX <= minX || maxY <= minY)
                return;

            DrawSetTransform(new Vector2(halfW, halfH), _model.FlipMap ? MathF.PI * 0.25f : 0f, new Vector2(_model.Zoom, _model.Zoom));
            var src = new Rect2(minX, minY, maxX - minX, maxY - minY);
            var dst = new Rect2(minX - cx, minY - cy, src.Size.X, src.Size.Y);
            DrawTextureRectRegion(_texture, dst, src);
            DrawSetTransform(Vector2.Zero);
        }

        private void DrawGrid()
        {
            const int Step = 8;
            float halfW = Size.X * 0.5f;
            float halfH = Size.Y * 0.5f;
            float radius = MathF.Sqrt(halfW * halfW + halfH * halfH) / _model.Zoom + Step;
            int minX = ((int) MathF.Floor(_model.CenterX - radius) / Step) * Step;
            int maxX = (int) MathF.Ceiling(_model.CenterX + radius);
            int minY = ((int) MathF.Floor(_model.CenterY - radius) / Step) * Step;
            int maxY = (int) MathF.Ceiling(_model.CenterY + radius);

            for (int wx = minX; wx <= maxX; wx += Step)
            {
                (float x1, float y1) = _model.WorldToCanvas(wx, minY, Size.X, Size.Y);
                (float x2, float y2) = _model.WorldToCanvas(wx, maxY, Size.X, Size.Y);
                DrawLine(new Vector2(x1, y1), new Vector2(x2, y2), GridLine, 1f);
            }
            for (int wy = minY; wy <= maxY; wy += Step)
            {
                (float x1, float y1) = _model.WorldToCanvas(minX, wy, Size.X, Size.Y);
                (float x2, float y2) = _model.WorldToCanvas(maxX, wy, Size.X, Size.Y);
                DrawLine(new Vector2(x1, y1), new Vector2(x2, y2), GridLine, 1f);
            }
        }

        private void DrawMobiles()
        {
            foreach (MapDot dot in _model.Mobiles)
            {
                (float x, float y) = _model.WorldToCanvas(dot.X, dot.Y, Size.X, Size.Y);
                if (x < -4 || x > Size.X + 4 || y < -4 || y > Size.Y - HudHeight + 4)
                    continue;
                Color color = dot.Notoriety switch
                {
                    1 => MobileInnocent,
                    2 => GuildColor,
                    5 or 6 => MobileHostile,
                    _ => MobileNeutral,
                };
                Vector2 at = new Vector2(x, y).Round();
                DrawRect(new Rect2(at - new Vector2(2, 2), new Vector2(5, 5)), Outline);
                DrawRect(new Rect2(at - new Vector2(1, 1), new Vector2(3, 3)), color);
            }
        }

        private void DrawMarkers(List<(int Priority, Vector2 Center, string Text, Color Ink, bool Border)> pills)
        {
            foreach (MapMarker marker in _model.VisibleMapMarkers())
            {
                (float x, float y) = _model.WorldToCanvas(marker.X, marker.Y, Size.X, Size.Y);
                if (x < -12 || x > Size.X + 12 || y < -12 || y > Size.Y - HudHeight + 8)
                    continue;
                bool picked = _model.SelectedMarker == marker;
                bool hovered = _hoveredMarker == marker;
                Vector2 at = new Vector2(x, y).Round();
                Color fill = new(MapModel.ColorHex(marker.ColorName));

                DrawPin(at, fill, picked || hovered ? 5f : 3.5f, picked ? UoTheme.Gold : Outline);

                if (picked || hovered)
                    pills.Add((0, at + new Vector2(0, -16), marker.Name, UoTheme.Gold, true));
                else if (_model.ShowMarkerNames && _model.Zoom >= 1.5f)
                    pills.Add((marker.Editable ? 2 : 3, at + new Vector2(0, -14), marker.Name, UoTheme.Cream, false));
            }
        }

        private void DrawCompanions(List<(int Priority, Vector2 Center, string Text, Color Ink, bool Border)> pills)
        {
            float bottomLimit = Size.Y - HudHeight - 14f;
            foreach (MapCompanion companion in _model.Companions)
            {
                // Off-facet coordinates belong to a different world; show them in the Aliados tab instead.
                if (!companion.HasPosition || companion.MapId != _model.ViewMap)
                    continue;
                (float rawX, float rawY) = _model.WorldToCanvas(companion.X, companion.Y, Size.X, Size.Y);
                (float x, float y, bool clamped) = MapModel.ClampToEdge(rawX, rawY, Size.X, Size.Y, 16f);
                if (y > bottomLimit)
                {
                    y = bottomLimit;
                    clamped = true;
                }
                Vector2 at = new Vector2(x, y).Round();
                bool picked = _model.SelectedCompanion == companion.Serial;
                Color fill = companion.IsGuild ? GuildColor : PartyColor;

                DrawPin(at, fill, picked ? 5.5f : 4.5f, picked ? PlayerColor : Outline);

                string caption = clamped
                    ? $"{companion.Name} ({MapModel.DistanceTiles(companion.X, companion.Y, _model.PlayerX, _model.PlayerY)})"
                    : companion.Name;
                pills.Add((picked ? 0 : 1, at + new Vector2(0, -15), caption, fill, picked));

                DrawHpBar(at + new Vector2(0, 8), companion.HealthPercent);
            }
        }

        private void DrawPlayer(List<Rect2> placedPills)
        {
            float bottomLimit = Size.Y - HudHeight - 12f;
            (float rawX, float rawY) = _model.WorldToCanvas(_model.PlayerX, _model.PlayerY, Size.X, Size.Y);
            (float x, float y, _) = MapModel.ClampToEdge(rawX, rawY, Size.X, Size.Y, 12f);
            y = MathF.Min(y, bottomLimit);
            Vector2 at = new Vector2(x, y).Round();

            // Reserve a tiny box around the player crosshair so background labels keep it readable.
            placedPills.Add(new Rect2(at - new Vector2(10, 10), new Vector2(20, 20)));

            // Crisp crosshair + white diamond so the player always stands out over any biome.
            DrawLine(at + new Vector2(-8, 0), at + new Vector2(8, 0), Outline, 3f);
            DrawLine(at + new Vector2(0, -8), at + new Vector2(0, 8), Outline, 3f);
            DrawLine(at + new Vector2(-7, 0), at + new Vector2(7, 0), UoTheme.Gold, 1f);
            DrawLine(at + new Vector2(0, -7), at + new Vector2(0, 7), UoTheme.Gold, 1f);
            DrawPin(at, PlayerColor, 4f, Outline);
        }

        private void DrawPin(Vector2 at, Color fill, float radius, Color ring)
        {
            Vector2[] outer =
            {
                at + new Vector2(0, -(radius + 1.5f)),
                at + new Vector2(radius + 1.5f, 0),
                at + new Vector2(0, radius + 1.5f),
                at + new Vector2(-(radius + 1.5f), 0),
            };
            Vector2[] inner =
            {
                at + new Vector2(0, -radius),
                at + new Vector2(radius, 0),
                at + new Vector2(0, radius),
                at + new Vector2(-radius, 0),
            };
            DrawColoredPolygon(outer, ring);
            DrawColoredPolygon(inner, fill);
        }

        private void DrawHpBar(Vector2 at, int percent)
        {
            const float Width = 28f, Height = 4f;
            float left = MathF.Round(at.X - Width * 0.5f);
            float top = MathF.Round(at.Y);
            DrawRect(new Rect2(left - 1, top - 1, Width + 2, Height + 2), Outline);
            DrawRect(new Rect2(left, top, Width, Height), new Color("7a1c16"));
            float filled = MathF.Round(Width * Math.Clamp(percent, 0, 100) / 100f);
            Color barColor = percent > 50 ? new Color("58c46a") : percent > 25 ? PartyColor : MobileHostile;
            if (filled > 0)
                DrawRect(new Rect2(left, top, filled, Height), barColor);
        }

        private bool TryPlacePill(Vector2 center, string text, List<Rect2> placed, bool allowOverlap, out Rect2 rect, out string shown)
        {
            rect = default;
            shown = "";
            if (string.IsNullOrWhiteSpace(text))
                return false;
            Font font = UoTheme.Font;
            shown = ListRow.Cut(font, text, MathF.Min(200f, Size.X - 24f), LabelSize);
            if (shown.Length == 0)
                return false;
            Vector2 textSize = font.GetStringSize(shown, HorizontalAlignment.Left, -1, LabelSize);
            float w = MathF.Ceiling(textSize.X) + 10f;
            float h = MathF.Ceiling(font.GetHeight(LabelSize)) + 2f;
            float left = Math.Clamp(MathF.Round(center.X - w * 0.5f), 4f, MathF.Max(4f, Size.X - w - 4f));
            float top = Math.Clamp(MathF.Round(center.Y - h * 0.5f), 4f, MathF.Max(4f, Size.Y - HudHeight - h - 4f));
            rect = new Rect2(left, top, w, h);

            if (!allowOverlap)
            {
                // Avoid the compass corner in the top right.
                var compass = new Rect2(Size.X - 46f, 0f, 46f, 46f);
                if (rect.Intersects(compass))
                    return false;
                foreach (Rect2 other in placed)
                    if (rect.Intersects(other))
                        return false;
            }
            return true;
        }

        private void PaintPill(Rect2 rect, string shown, Color ink, bool border)
        {
            Font font = UoTheme.Font;
            DrawRect(rect, PillBg);
            if (border)
                DrawRect(rect, PillBorder, filled: false, width: 1f);
            float baseline = MathF.Round(rect.Position.Y + (rect.Size.Y - font.GetHeight(LabelSize)) * 0.5f + font.GetAscent(LabelSize));
            DrawString(font, new Vector2(rect.Position.X + 5f, baseline), shown, HorizontalAlignment.Left, -1, LabelSize, ink);
        }

        private void DrawCompass()
        {
            Vector2 center = new Vector2(Size.X - 24f, 24f).Round();
            DrawCircle(center, 16f, PillBg);
            DrawArc(center, 16f, 0f, MathF.Tau, 28, PillBorder, 1f);

            // In UO, north is (-1, -1): straight up when rotated 45 deg, top-left when unrotated.
            Vector2 north = _model.FlipMap ? new Vector2(0f, -1f) : new Vector2(-0.707f, -0.707f);
            Vector2 east = new Vector2(-north.Y, north.X);
            // Small gold arrowhead pointing north, keeping the center clear for the letter.
            DrawColoredPolygon(new[]
            {
                center + north * 13f,
                center + north * 7f + east * 3.5f,
                center + north * 7f - east * 3.5f,
            }, UoTheme.Gold);
            Font font = UoTheme.Font;
            const int CompassSize = 12;
            Vector2 letterSize = font.GetStringSize("N", HorizontalAlignment.Left, -1, CompassSize);
            Vector2 letterPos = center - north * 4f;
            float baseline = MathF.Round(letterPos.Y - font.GetHeight(CompassSize) * 0.5f + font.GetAscent(CompassSize));
            DrawString(font, new Vector2(MathF.Round(letterPos.X - letterSize.X * 0.5f), baseline), "N", HorizontalAlignment.Left, -1, CompassSize, UoTheme.Cream);
        }

        private void DrawHud()
        {
            if (!_model.ShowCoordinates)
                return;
            var bar = new Rect2(0, Size.Y - HudHeight, Size.X, HudHeight);
            DrawRect(bar, HudBg);
            DrawLine(new Vector2(0, bar.Position.Y), new Vector2(Size.X, bar.Position.Y), PillBorder, 1f);

            Font font = UoTheme.Font;
            float baseline = MathF.Round(bar.Position.Y + (HudHeight - font.GetHeight(LabelSize)) * 0.5f + font.GetAscent(LabelSize));

            string left;
            if (CursorWorld is var (mx, my))
            {
                left = $"{MapModel.FacetName(_model.ViewMap)} · Cursor {MapModel.CoordinatesText(mx, my)}";
            }
            else
            {
                string pos = MapModel.CoordinatesText(_model.PlayerX, _model.PlayerY);
                left = string.IsNullOrEmpty(_model.SextantText)
                    ? $"{MapModel.FacetName(_model.ViewMap)} · {pos} (Z {_model.PlayerZ})"
                    : $"{MapModel.FacetName(_model.ViewMap)} · {pos} · {_model.SextantText}";
            }

            string right = _model.Following ? "Seguindo" : "Visão livre";
            float rightWidth = font.GetStringSize(right, HorizontalAlignment.Left, -1, LabelSize).X;
            string leftCut = ListRow.Cut(font, left, MathF.Max(40f, Size.X - rightWidth - 26f), LabelSize);

            DrawString(font, new Vector2(8f, baseline), leftCut, HorizontalAlignment.Left, -1, LabelSize, UoTheme.Cream);
            DrawString(font, new Vector2(Size.X - rightWidth - 8f, baseline), right, HorizontalAlignment.Left, -1, LabelSize,
                _model.Following ? UoTheme.Gold : new Color(UoTheme.Cream, 0.78f));
        }

        private void DrawBanner(string message)
        {
            Font font = UoTheme.Font;
            Vector2 textSize = font.GetStringSize(message, HorizontalAlignment.Left, -1, UoTheme.FontSize);
            float w = textSize.X + 24f;
            float h = font.GetHeight(UoTheme.FontSize) + 14f;
            var rect = new Rect2(MathF.Round((Size.X - w) * 0.5f), MathF.Round((Size.Y - h) * 0.5f), w, h);
            DrawRect(rect, PillBg);
            DrawRect(rect, PillBorder, filled: false, width: 1f);
            float baseline = MathF.Round(rect.Position.Y + (h - font.GetHeight(UoTheme.FontSize)) * 0.5f + font.GetAscent(UoTheme.FontSize));
            DrawString(font, new Vector2(rect.Position.X + 12f, baseline), message, HorizontalAlignment.Left, -1, UoTheme.FontSize, UoTheme.Cream);
        }
    }
}
