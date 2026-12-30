// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace GUO.Dss.Ui
{
    /// <summary>Snapshot of our own windows and HUD visibility stored inside a named layout preset.</summary>
    internal sealed record PanelPlacement(
        int X,
        int Y,
        bool Open,
        PageId Page = PageId.Character,
        bool Compact = false,
        bool RailHidden = false,
        bool ShowOpponent = true,
        bool ShowEffects = true,
        int DockX = 12,
        int DockY = 40,
        IReadOnlyList<WindowPlacement> Windows = null);

    /// <summary>A page in a window of its own: where, how large, and whether it was open. A place below zero is none yet.</summary>
    internal sealed record WindowPlacement(PageId Page, bool Open, int X, int Y, int Wide, int High);

    /// <summary>A named window layout along with the screen size it was saved at.</summary>
    internal sealed record LayoutPreset(string Name, int ScreenWidth, int ScreenHeight, PanelPlacement Panel);

    /// <summary>
    /// Pure store for per-character named window layouts (e.g. "Cidade", "Labirinto", "Oficina"):
    /// save, rename, delete, restore default, proportional 4K-to-1080p clamping, and resilient JSON loading.
    /// </summary>
    internal sealed class LayoutPresetStore
    {
        public const string DefaultName = "Padrão";

        public static readonly LayoutPreset Default = new(
            DefaultName,
            1280,
            720,
            new PanelPlacement(160, 80, Open: true, Page: PageId.Character, Compact: false, RailHidden: false, ShowOpponent: true, ShowEffects: true, DockX: 12, DockY: 40));

        private readonly List<LayoutPreset> _presets = new();

        public IReadOnlyList<LayoutPreset> Presets => _presets;

        public LayoutPreset Find(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return null;
            string trimmed = name.Trim();
            return _presets.FirstOrDefault(p => string.Equals(p.Name, trimmed, StringComparison.OrdinalIgnoreCase));
        }

        public bool Save(string name, int screenWidth, int screenHeight, PanelPlacement panel)
        {
            if (string.IsNullOrWhiteSpace(name) || panel == null)
                return false;
            string trimmed = name.Trim();
            var entry = new LayoutPreset(trimmed, Math.Max(1, screenWidth), Math.Max(1, screenHeight), panel);
            int idx = _presets.FindIndex(p => string.Equals(p.Name, trimmed, StringComparison.OrdinalIgnoreCase));
            if (idx >= 0)
                _presets[idx] = entry;
            else
                _presets.Add(entry);
            return true;
        }

        public bool Rename(string oldName, string newName)
        {
            if (string.IsNullOrWhiteSpace(oldName) || string.IsNullOrWhiteSpace(newName))
                return false;
            string src = oldName.Trim();
            string dst = newName.Trim();
            int idx = _presets.FindIndex(p => string.Equals(p.Name, src, StringComparison.OrdinalIgnoreCase));
            if (idx < 0)
                return false;
            int conflict = _presets.FindIndex(p => string.Equals(p.Name, dst, StringComparison.OrdinalIgnoreCase));
            if (conflict >= 0 && conflict != idx)
                return false;
            _presets[idx] = _presets[idx] with { Name = dst };
            return true;
        }

        public bool Delete(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return false;
            string trimmed = name.Trim();
            int idx = _presets.FindIndex(p => string.Equals(p.Name, trimmed, StringComparison.OrdinalIgnoreCase));
            if (idx < 0)
                return false;
            _presets.RemoveAt(idx);
            return true;
        }

        public void Clear() => _presets.Clear();

        public string ToJson() => JsonSerializer.Serialize(_presets);

        /// <summary>
        /// Loads saved presets from JSON. On missing/empty input keeps an empty list without warning.
        /// On damaged JSON clears to default and returns <c>false</c> with a loggable warning.
        /// </summary>
        public bool TryLoad(string json, out string warning)
        {
            warning = null;
            _presets.Clear();
            if (string.IsNullOrWhiteSpace(json))
                return true;
            try
            {
                List<LayoutPreset> parsed = JsonSerializer.Deserialize<List<LayoutPreset>>(json);
                if (parsed == null)
                {
                    warning = "layouts: saved data was null; falling back to default";
                    return false;
                }
                foreach (LayoutPreset item in parsed)
                {
                    if (item == null || string.IsNullOrWhiteSpace(item.Name) || item.Panel == null)
                    {
                        _presets.Clear();
                        warning = "layouts: saved data was damaged; falling back to default";
                        return false;
                    }
                    _presets.Add(item with { Name = item.Name.Trim() });
                }
                return true;
            }
            catch (Exception e) when (e is JsonException or NotSupportedException)
            {
                _presets.Clear();
                warning = $"layouts: could not parse saved layouts ({e.Message}); falling back to default";
                return false;
            }
        }

        /// <summary>
        /// Scales a saved window corner from <paramref name="srcW"/>x<paramref name="srcH"/> to
        /// <paramref name="dstW"/>x<paramref name="dstH"/> and clamps so the entire window stays on screen.
        /// </summary>
        public static (int X, int Y) ClampWindow(int x, int y, int winW, int winH, int srcW, int srcH, int dstW, int dstH)
        {
            int scaledX = x;
            int scaledY = y;
            if (srcW > 0 && srcH > 0 && dstW > 0 && dstH > 0 && (srcW != dstW || srcH != dstH))
            {
                scaledX = (int) Math.Round(x * (dstW / (double) srcW));
                scaledY = (int) Math.Round(y * (dstH / (double) srcH));
            }
            int maxX = Math.Max(0, dstW - Math.Min(Math.Max(0, winW), dstW));
            int maxY = Math.Max(0, dstH - Math.Min(Math.Max(0, winH), dstH));
            return (Math.Clamp(scaledX, 0, maxX), Math.Clamp(scaledY, 0, maxY));
        }
    }
}
